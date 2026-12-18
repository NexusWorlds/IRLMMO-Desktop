using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// AvatarAppearance.fromJson and AvatarEditorPanel. Never copy item overrides into the request.
internal sealed class HeroAppearance
{
    static readonly string[] Skin=["#F4D3B5","#E9B58E","#D59468","#B97652","#91563D","#6D3F2E","#43281F"];
    static readonly string[] Hair=["#221B18","#4A3023","#6A432A","#8B5A32","#B06A2B","#D0A45D","#D8D1C3","#8C8B8D","#7B2E2E","#35515C","#5A3F72","#3F5832"];
    internal sealed record Option(string Label,string Key,int Count,int Min=0,string[]? Colors=null);
    static readonly Option[] FaceOptions=[
        new("Skin tone","skinColor",Skin.Length,Colors:Skin),new("Eyes","eyesStyle",20),new("Eyebrows","browStyle",10),
        new("Brow colour","browColor",Hair.Length,Colors:Hair),new("Mouth","mouthStyle",10)];
    static readonly Option[] HairOptions=[
        new("Hair","hairStyle",30),new("Hair colour","hairColor",Hair.Length,Colors:Hair),
        new("Facial hair","beardStyle",11,-1),new("Facial-hair colour","beardColor",Hair.Length,Colors:Hair)];
    internal static Option[] Options(bool hair)=>hair?HairOptions:FaceOptions;
    internal readonly JsonObject Data=new();
    internal HeroAppearance(JsonNode? source){
        Data["schemaVersion"]=2;
        foreach(var key in new[]{"eyewearStyle","helmetStyle","backStyle","gearRightStyle","gearLeftStyle"})Data[key]=-1;
        Data["topStyle"]=Math.Clamp(source.Int("topStyle"),0,59);
        Data["bottomStyle"]=Math.Clamp(source.Int("bottomStyle"),0,59);
        Data["bootsStyle"]=Math.Clamp(source.Int("bootsStyle"),0,29);
        Data["glovesStyle"]=Math.Clamp(source.Int("glovesStyle"),-1,39);
        foreach(var o in FaceOptions.Concat(HairOptions)){
            if(o.Colors is {} palette){
                var color="#"+source.Str(o.Key).Trim().TrimStart('#').ToUpperInvariant();
                Data[o.Key]=palette.Contains(color)?color:palette[1];
            }else Data[o.Key]=Math.Clamp(source.Int(o.Key,o.Min),o.Min,o.Min+o.Count-1);
        }
    }
    internal void Step(Option o,int delta){
        int i=o.Colors==null?Data.Int(o.Key)-o.Min:Array.IndexOf(o.Colors,Data.Str(o.Key));
        int next=(i+delta+o.Count)%o.Count;
        if(o.Colors!=null)Data[o.Key]=o.Colors[next];else Data[o.Key]=o.Min+next;
    }
    internal void Randomize(){
        var random=Random.Shared;
        foreach(var o in FaceOptions.Concat(HairOptions)){
            if(o.Colors!=null)Data[o.Key]=o.Colors[random.Next(o.Count)];
            else Data[o.Key]=o.Min<0?(random.Next(100)<55?-1:random.Next(o.Count-1)):random.Next(o.Count);
        }
        Data["beardColor"]=Data.Str("hairColor");Data["browColor"]=Data.Str("hairColor");
    }
    internal string Caption(Option o)=>o.Label+"   "+(o.Colors!=null?Data.Str(o.Key):Data.Int(o.Key)<0?"None":"Style "+(Data.Int(o.Key)+1));
    internal static string Ink(string hex){
        var rgb=Convert.FromHexString(hex[1..]);
        return rgb[0]*299+rgb[1]*587+rgb[2]*114<145000?"#FFFFFF":"#182419";
    }
}
