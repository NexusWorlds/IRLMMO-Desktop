using System.Reflection;
using System.IO.Compression;
using IRLMMO.Desktop;
using System.Security.Cryptography;
using System.Text.Json;

// Android signs a data-only feed independently of the Windows executable release.
if (args.Length == 6 && args[0] == "android-effects")
{
    AndroidEffects.Stage(args[1],args[2],args[3],args[4],args[5]);
    return 0;
}

// Offline operator tool. Never publish this utility or any key file to the release server.
if (args.Length is not (4 or 5))
{
    Console.Error.WriteLine("Usage: ReleaseTool <clean-publish-directory|legacy-dll> <minimum> <signing-key.pem> <new-staging-folder> [combat-vfx.irlpak]");
    Console.Error.WriteLine("Usage: ReleaseTool android-effects <versionCode> <public.pem> <signing-key.pem> <new-staging-folder> <combat-vfx.irlpak|bundled>");
    return 2;
}
var path = Path.GetFullPath(args[0]);
var target = Path.GetFullPath(args[3]);
if (Directory.Exists(target) || File.Exists(target))
    throw new IOException("Select a new staging folder. The tool does not overwrite a feed.");

bool full=Directory.Exists(path);
var data = File.ReadAllBytes(full?Path.Combine(path,"IRLMMO.Desktop.dll"):path);
if (data.Length is 0 or > 1073741824) throw new InvalidDataException("Unexpected assembly size.");
var assembly = Assembly.Load(data);
var identity = assembly.GetName();
if (identity.Name != "IRLMMO.Desktop" || identity.Version == null || identity.Version.Revision != 0)
    throw new InvalidDataException("Expected a Windows desktop assembly with a three-part version.");
var version = identity.Version.ToString(3);
if (!Version.TryParse(args[1], out var minimum) || minimum.Build < 0 || minimum.Revision >= 0
    || minimum.ToString() != args[1] || minimum > Version.Parse(version))
    throw new InvalidDataException("Minimum must be a valid three-part version no newer than this build.");

using var publicKey = RSA.Create();
using var pin = assembly.GetManifestResourceStream("DesktopRelease.pem")
    ?? throw new InvalidDataException("Development build. Rebuild with the release public key.");
string publicPem = new StreamReader(pin).ReadToEnd().Trim();
if (!publicPem.StartsWith("-----BEGIN PUBLIC KEY-----") || publicPem.Contains("PRIVATE KEY"))
    throw new InvalidDataException("Invalid verification key.");
publicKey.ImportFromPem(publicPem);

using var signer = RSA.Create();
signer.ImportFromPem(args[2] == "-" ? Console.In.ReadToEnd() : File.ReadAllText(args[2]));
if (signer.KeySize < 2048 || !signer.ExportSubjectPublicKeyInfo().SequenceEqual(publicKey.ExportSubjectPublicKeyInfo()))
    throw new InvalidDataException("The signing key does not match the key embedded in the client.");

byte[]? effects = null;
if (args.Length == 5)
{
    using var source = File.OpenRead(args[4]);
    if (source.Length is < 12 or > 16777216) throw new InvalidDataException("Invalid effect pack size.");
    effects = new byte[(int)source.Length];
    source.ReadExactly(effects);
    if (!effects.AsSpan(0,12).SequenceEqual(new byte[]{73,82,76,80,0,0,0,1,0,0,0,34}))
        throw new InvalidDataException("Expected an IRLP v1 combat pack.");
}
var pack = effects == null ? null : new { Sha256 = Convert.ToHexString(SHA256.HashData(effects)), Bytes = effects.Length };
string hash;
string? tree=null;
long size=data.Length;
var packages = Directory.CreateDirectory(Path.Combine(target, "releases"));
if(full)
{
    WindowsBundle.ValidatePacks(path,assembly);
    var partial=Path.Combine(packages.FullName,"update.part");
    using (var zip=ZipFile.Open(partial,ZipArchiveMode.Create))
        tree=WindowsBundle.Tree(path,zip,default);
    using(var input=File.OpenRead(partial))
    {
        size=input.Length;
        if(size>WindowsBundle.Limit) throw new InvalidDataException("Release exceeds 1 GiB.");
        hash=Convert.ToHexString(SHA256.HashData(input));
    }
    File.Move(partial,Path.Combine(packages.FullName,hash+".zip"));
}
else
{
    hash=Convert.ToHexString(SHA256.HashData(data));
    File.WriteAllBytes(Path.Combine(packages.FullName,hash+".dll"),data);
}
var payload = JsonSerializer.SerializeToUtf8Bytes(new
{
    Version = version, Minimum = args[1], Platform = "win-x64", Channel = "stable", Sha256 = hash, Bytes = size, Effects = pack,
    Format = full ? WindowsBundle.Format : null, TreeSha256 = tree
});
var signature = signer.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
if (!publicKey.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
    throw new CryptographicException("Signature check failed.");
if (pack != null)
{
    var packs = Directory.CreateDirectory(Path.Combine(target, "packs"));
    File.WriteAllBytes(Path.Combine(packs.FullName, pack.Sha256 + ".irlpak"), effects!);
    Console.WriteLine($"Staged combat effects {pack.Sha256} ({pack.Bytes:N0} bytes).");
}
File.WriteAllBytes(Path.Combine(target, "manifest.json"), JsonSerializer.SerializeToUtf8Bytes(new { payload, signature }));
Console.WriteLine($"Staged Desktop {version}, minimum {minimum}, {size:N0} bytes. No files published.");
return 0;
