using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Visuals;

internal sealed record MaterialSwap([property:JsonPropertyName("from")]string From,[property:JsonPropertyName("to")]string To,
    [property:JsonPropertyName("tolerance")]int Tolerance)
{
    static bool Hex(string? v)=>v!=null && Regex.IsMatch(v,"^#[a-fA-F0-9]{6}$");
    internal static MaterialSwap[] Parse(JsonNode? data){
        var list=data?.Deserialize<MaterialSwap[]>()??[];
        if(list.Length>8 || list.Any(r=>r==null || !Hex(r.From) || !Hex(r.To) || r.Tolerance is <0 or >100))
            throw new JsonException("Invalid colour rules.");
        return list;
    }
    // The same max-channel metric and channel offsets as Android MaterialSwap. Original alpha is immutable.
    internal static void Apply(byte[] pixels,IEnumerable<MaterialSwap> rules){
        var map=rules.Select(r=>(a:(Color)ColorConverter.ConvertFromString(r.From),b:(Color)ColorConverter.ConvertFromString(r.To),r.Tolerance)).ToArray();
        if(map.Length==0)return;
        for(int i=0;i<pixels.Length;i+=4){
            int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
            if(pixels[i+3]==0 || Math.Max(r,Math.Max(g,b))<26)continue;
            int best=101;
            foreach(var rule in map){
                var a=rule.a;
                int d=Math.Max(Math.Abs(r-a.R),Math.Max(Math.Abs(g-a.G),Math.Abs(b-a.B)));
                if(d>rule.Tolerance || d>=best)continue;
                best=d;
                pixels[i]=(byte)Math.Clamp(b+rule.b.B-a.B,0,255);
                pixels[i+1]=(byte)Math.Clamp(g+rule.b.G-a.G,0,255);
                pixels[i+2]=(byte)Math.Clamp(r+rule.b.R-a.R,0,255);
            }
        }
    }
    internal static BitmapSource Apply(BitmapSource source,IEnumerable<MaterialSwap> rules){
        if(!rules.Any())return source;
        int w=source.PixelWidth,h=source.PixelHeight;
        var pixels=new byte[checked(w*h*4)];
        new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0).CopyPixels(pixels,w*4,0);
        Apply(pixels,rules);
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
        result.Freeze();return result;
    }
    // Variants reference canonical catalogue entries. Only presentation fields can be overridden.
    internal static JsonObject Expand(JsonObject catalog){
        if(catalog["variants"] is not JsonArray variants || catalog["entries"] is not JsonArray entries)return catalog;
        var originals=entries.OfType<JsonObject>().ToDictionary(e=>e["visualAssetKey"]!.ToString());
        var seen=originals.Keys.ToHashSet();
        foreach(var row in variants.OfType<JsonObject>()){
            string key=row["visualAssetKey"]?.ToString()??"",id=row["variantOf"]?.ToString()??"";
            if(!originals.TryGetValue(id,out var source) || !Regex.IsMatch(key,@"^(pet|enemy)\.custom\.[a-z0-9_]{1,48}$") ||
                id.Split('.')[0]!=key.Split('.')[0] || seen.Contains(key))continue;
            try {
                Parse(row["materials"]);
                if(row["sizePercent"]!=null && row["sizePercent"]!.GetValue<int>() is <50 or >175)continue;
                var copy=source.DeepClone().AsObject();
                foreach(var name in new[]{"visualAssetKey","displayName","variantOf","actorEffect","materials","sizePercent"})
                    copy[name]=row[name]?.DeepClone();
                entries.Add(copy);seen.Add(key);
            }catch(Exception ex)when(ex is JsonException or InvalidOperationException or FormatException){}
        }
        return catalog;
    }
    internal static string Expanded(string text)=>Expand(JsonNode.Parse(text)!.AsObject()).ToJsonString();
}
