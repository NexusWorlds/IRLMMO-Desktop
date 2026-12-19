using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security.Cryptography;
using System.Text;

// Transform only the intermediate compilation. Leave tracked source, UI text,
// public contracts, WPF members, P/Invoke and all serialization names intact.
if (args.Length != 3) throw new ArgumentException("Expected scratch folder, source folder and version.");
string scratch = Path.GetFullPath(args[0]), source = Path.GetFullPath(args[1]), version = args[2];
string[] Lines(string name) => File.ReadAllLines(Path.Combine(scratch, name)).Where(s => s.Length > 0).ToArray();
var options = new CSharpParseOptions(LanguageVersion.CSharp13, preprocessorSymbols: Lines("defines.txt"));
var trees = Lines("sources.txt").Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path)).ToArray();
var refs = Lines("references.txt").Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("IRLMMO.Desktop", trees, refs,
    new CSharpCompilationOptions(OutputKind.WindowsApplication));
var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(5).ToArray();
if (errors.Length != 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));

var files = trees.Where(t => string.Equals(Path.GetDirectoryName(t.FilePath), source, StringComparison.OrdinalIgnoreCase))
    .Select(t => (Root: t.GetRoot(), Model: compilation.GetSemanticModel(t))).ToList();
var mapping = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
var reserved = new HashSet<string>(StringComparer.Ordinal);
var ids = new HashSet<string>(StringComparer.Ordinal);
var names = new HashSet<string>(StringComparer.Ordinal);
foreach (var (root, model) in files)
{
    // A method referenced by name in a string or nameof expression stays readable.
    foreach (var token in root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.StringLiteralToken)))
        reserved.Add(token.ValueText);
    foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>()
        .Where(i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
        foreach (var name in call.DescendantNodes().OfType<SimpleNameSyntax>()) reserved.Add(name.Identifier.ValueText);
}
foreach (var (root, model) in files)
{
    foreach (var declaration in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
    {
        var m = model.GetDeclaredSymbol(declaration);
        if (m == null || m.MethodKind != MethodKind.Ordinary || m.DeclaredAccessibility != Accessibility.Private ||
            m.IsExtern || m.IsPartialDefinition || m.PartialDefinitionPart != null || m.IsOverride ||
            m.GetAttributes().Length > 0 || reserved.Contains(m.Name) || m.Name is "Main" or "InitializeComponent" ||
            m.ContainingType.GetMembers(m.Name).Length != 1) continue;
        var id = "m" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(version + "|" + m.ToDisplayString())))[..14];
        if (!ids.Add(id)) throw new InvalidDataException("Release name collision.");
        mapping.Add(m, id);
        names.Add(m.Name);
    }
}
if (mapping.Count == 0) throw new InvalidDataException("No desktop methods selected for protection.");
var outputs = new List<string>();
foreach (var (root, model) in files)
{
    var edits = new Dictionary<SyntaxToken, string>();
    foreach (var node in root.DescendantNodes())
    {
        if (node is MethodDeclarationSyntax d && model.GetDeclaredSymbol(d) is { } method &&
            mapping.TryGetValue(method, out var replacement)) edits.Add(d.Identifier, replacement);
        if (node is SimpleNameSyntax n && names.Contains(n.Identifier.ValueText) &&
            model.GetSymbolInfo(n).Symbol is IMethodSymbol target &&
            mapping.TryGetValue(target.OriginalDefinition, out var name)) edits.Add(n.Identifier, name);
    }
    var updated = root.ReplaceTokens(edits.Keys, (t, _) => SyntaxFactory.Identifier(t.LeadingTrivia, edits[t], t.TrailingTrivia));
    var output = Path.Combine(scratch, Path.GetFileName(root.SyntaxTree.FilePath));
    File.WriteAllText(output, updated.ToFullString(), Encoding.UTF8);
    outputs.Add(output);
}
File.WriteAllLines(Path.Combine(scratch, "outputs.txt"), outputs);
File.WriteAllLines(Path.Combine(scratch, "private-methods.tsv"),
    mapping.OrderBy(pair => pair.Value, StringComparer.Ordinal).Select(pair => pair.Value + "\t" + pair.Key.ToDisplayString()));
Console.WriteLine($"Protected {mapping.Count} private methods across {files.Count} source files for {version}.");
