using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed class UiCatalog
{
    internal static WindowsPacks.Resource<UiCatalog> ForLogin() => new(_ => new UiCatalog());
    private readonly Dictionary<string, JsonNode> docs = new();
    private readonly Dictionary<string, BitmapSource?> images = new();
    private ImageSource? discardIcon;
    private JsonNode? artIndex;
    internal string CastLabel(string id,string label)=>Skills.At("buttonLabels").Str(id,label);
    private JsonNode Skills=>skillIndex??=JsonNode.Parse(ClientData.Text("skill-presentation.json"))!;
    private JsonNode? skillIndex;
    public ImageSource? AbilityGraphic(string? iconKey,string? abilityId=null)
    {
        const string file="Talents.editor.json";
        var key=(iconKey??"").Trim();var id=(abilityId??"").Trim();
        var exact=Skills.At("stableKeys").Str(key);
        if(exact.Length>0 && (Art(exact)??Image(file,exact)) is {} mapped)return mapped;
        if(key.StartsWith("@drawable/",StringComparison.Ordinal))key=key[10..];
        if(key.Length>0 && (Art(key)??Image(file,key)) is {} raw)return raw;
        var fallback=Skills.At("abilityIds").Str(id);
        if(fallback.Length>0 && (Art(fallback)??Image(file,fallback)) is {} resolved)return resolved;
        // Android deliberately uses this icon for definitions without a mapping.
        return Graphic(file,"ability_consumable");
    }
    public ImageSource? EffectGraphic(string id)=>AbilityGraphic(Skills.At("effectIcons").Str(id));
    public string AbilityButtonLabel(JsonNode? ability)=>ability==null?"Empty":Skills.At("buttonLabels").Str(ability.Str("id"),ability.Str("displayName"));
    public JsonNode Document(string file)
    {
        if (!docs.TryGetValue(file, out var result))
            docs[file] = result = JsonNode.Parse(ClientData.Text("ui/"+file)) ?? throw new InvalidDataException(file);
        return result;
    }
    public JsonNode? Node(string file, string id) => UiAudit.Lookup(file,id,Find(Document(file).Rows("nodes"), id));
    private static JsonNode? Find(IEnumerable<JsonNode> nodes, string id)
    {
        foreach (var n in nodes)
        {
            if (n.Str("id") == id) return n;
            if (Find(n.Rows("children"), id) is { } found) return found;
        }
        return null;
    }
    public string Baseline => JsonNode.Parse(ClientData.Text("baseline.json")).Str("androidVersion", "Unknown");
    public BitmapSource? Image(string file, string key)
    {
        var cache = file + "/" + key;
        if (images.TryGetValue(cache, out var old)) return old;
        var encoded = Document(file).At("images").Str(key);
        if (encoded.Length == 0) return images[cache] = null;
        try
        {
            if (encoded.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) encoded = encoded[(encoded.IndexOf(',') + 1)..];
            using var stream = encoded.StartsWith("@inventory/", StringComparison.Ordinal)
                    ? ActorArchive.Icon(encoded["@inventory/".Length..]) ?? throw new InvalidDataException("Unknown icon")
                    : encoded.StartsWith("@media/", StringComparison.Ordinal) ? MediaArchive.Open(encoded[1..])
                    : new MemoryStream(Convert.FromBase64String(encoded));
            return images[cache] = Decode(stream);
        }
        catch (Exception) { return images[cache] = null; }
    }
    public BitmapSource? Art(string key)
    {
        if(key?.StartsWith("item.home.furniture.",StringComparison.Ordinal)==true){
            // Keep the original full-resolution shop and inventory icons. Only the room needs facings.
            var original=IndoorScene.ServiceArt(key).Str("key");
            if(original.StartsWith("home_furniture_",StringComparison.Ordinal))return Art(original);
            if(FurnitureArt.Image(key) is {} piece)return piece;
        }
        if (string.IsNullOrWhiteSpace(key) || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || key.Contains('/') || key.Contains('\\')) return null;
        if (images.TryGetValue("art/" + key, out var old)) return old;
        artIndex ??= JsonNode.Parse(ClientData.Text("art-index.json"));
        var mapped = artIndex.Str(key, key);
        foreach (var candidate in new[] { mapped, key, key.StartsWith("inv_") ? "icon_inventory_" + key[4..] : key, key.Replace("inventory.", "icon_inventory_").Replace('.', '_'), "icon_" + key.Replace('.', '_') }.Distinct())
        {
            using var packed = ActorArchive.Icon(candidate);
            if (packed != null) return images["art/" + key] = Decode(packed);
            if (MediaArchive.Has("art/" + candidate))
            {
                using var stream = MediaArchive.Open("art/" + candidate);
                return images["art/" + key] = Decode(stream);
            }
        }
        return images["art/" + key] = null;
    }
    public ImageSource? Graphic(string file, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if(key.StartsWith("item.home.furniture.",StringComparison.Ordinal)&&Art(key) is {} piece)return piece;
        if (Image(file,key) is { } embedded) return embedded;
        if (Art(key) is { } art) return art;
        // Some Android builds embed icon aliases in the shared editor document
        // instead of shipping a standalone raster in this source checkout.
        var alias = artIndex.Str(key,key);
        if (alias != key && Image(file,alias) is { } aliased) return aliased;
        if (alias.StartsWith("icon_inventory_") && Image(file,"inv_"+alias[15..]) is { } legacy) return legacy;
        if (key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || key.Contains('/') || key.Contains('\\')) return null;
        if (!MediaArchive.Has("vector/" + key)) return null;
        try
        {
            using var stream = MediaArchive.Open("vector/" + key);
            var xml = System.Xml.Linq.XDocument.Load(stream).Root!;
            System.Xml.Linq.XNamespace a = "http://schemas.android.com/apk/res/android";
            var group = new DrawingGroup();
            foreach (var p in xml.Elements("path"))
            {
                var geometry = Geometry.Parse((string?)p.Attribute(a+"pathData") ?? "");
                Brush? fill = p.Attribute(a+"fillColor") is { } fc ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(fc.Value)) : null;
                Pen? pen = p.Attribute(a+"strokeColor") is { } sc ? new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(sc.Value)), double.TryParse((string?)p.Attribute(a+"strokeWidth"),System.Globalization.CultureInfo.InvariantCulture,out var width) ? width : 1) : null;
                group.Children.Add(new GeometryDrawing(fill,pen,geometry));
            }
            group.Freeze(); return new DrawingImage(group);
        }
        catch { return null; }
    }
    // The shared editor exports these semantic actions/IDs as Text nodes. Its
    // preview and Android both attach the same cropped discard_item artwork.
    // Respect an explicitly assigned art key if a later editor export has one.
    public ImageSource? DiscardGraphic(string file,JsonNode node)
    {
        if(node.Str("kind")!="Text" || !(node.Str("binding") is "item.discard" or "ui.discardGear" || node.Str("id") is "discardPromptButton1" or "permanentPromptButton1"))return null;
        if(node.Str("art") is {Length:>0} art)return Graphic(file,art);
        if(discardIcon!=null)return discardIcon;
        if(Art("discard_item") is not {} bitmap)return null;
        int x=bitmap.PixelWidth*7/32,y=bitmap.PixelHeight*7/32;
        var crop=new CroppedBitmap(bitmap,new Int32Rect(x,y,bitmap.PixelWidth-2*x,bitmap.PixelHeight-2*y));
        crop.Freeze();return discardIcon=crop;
    }
    public static BitmapSource Decode(Stream stream)
    {
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        frame.Freeze(); return frame;
    }
    public static Brush Brush(JsonNode? node, string property, string fallback)
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(node.Str(property, fallback)); }
        catch { color = (Color)ColorConverter.ConvertFromString(fallback); }
        return property switch {
            "fill" => WebsiteTheme.Fill(color),
            "stroke" => WebsiteTheme.Rim(color),
            _ => new SolidColorBrush(color)
        };
    }
    public static Rect Bounds(JsonNode? node, double width, double height, double fallbackW = 200, double fallbackH = 100)
    {
        var w = Math.Max(0, node.Num("w", fallbackW) + width * node.Num("wp") / 100);
        var h = Math.Max(0, node.Num("h", fallbackH) + height * node.Num("hp") / 100);
        if (node.Num("maxW") > 0) w = Math.Min(w, node.Num("maxW"));
        if (node.Num("maxH") > 0) h = Math.Min(h, node.Num("maxH"));
        var ax = node.Num("ax") / 100; var ay = node.Num("ay") / 100;
        return new Rect((width - w) * ax + node.Num("x"), (height - h) * ay + node.Num("y"), w, h);
    }

    public static string Band(double w, double h) => w > h ? "Landscape" : w < 384 ? "Compact" : w < 600 ? "Phone" : "Tablet";
    // Match Android HudFrame: a responsive rule is a complete geometry, not a merge.
    public static Rect? Frame(JsonNode node, double width, double height, string band)
    {
        var n = node.At("rules").At(band) ?? node;
        if (node.Bool("hidden") || n.Bool("hide")) return null;
        var w = Math.Clamp(n.Num("w") + width*n.Num("wp")/100, n.Num("minW",1), n.Num("maxW",4096));
        var h = Math.Clamp(n.Num("h") + height*n.Num("hp")/100, n.Num("minH",1), n.Num("maxH",4096));
        return new Rect(Math.Max(n.Num("minX",-10000), n.Num("x")+(width-w)*n.Num("ax")/100), n.Num("y")+(height-h)*n.Num("ay")/100,w,h);
    }
}

