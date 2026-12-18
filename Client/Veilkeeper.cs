using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed record Veilkeeper(double Reach,bool Fallback,string Quest,bool Ready)
{
    internal const string Sprite="enemy.reaper.death";
    internal static bool Ghost(JsonNode? n)=>n.Str("lifeState")=="ghost"||n.Str("worldState")=="ghost"||n.Str("status")=="ghost";
    internal static DateTimeOffset? Date(JsonNode? n,string key)=>DateTimeOffset.TryParse(n.Str(key),out var t)?t:null;
    internal static string Remaining(DateTimeOffset now,DateTimeOffset at){
        long seconds=(long)Math.Ceiling(Math.Max(0,(at-now).TotalSeconds));
        return $"{seconds/60}:{seconds%60:00}";
    }
    internal static bool CanCall(JsonNode? roster,DateTimeOffset now)=>!roster.Rows("veilkeepers").Any(x=>x.Bool("isFallback"))
        &&(roster.Bool("canCallVeilkeeper")||Date(roster,"callAvailableAt")<=now);
    internal static WorldActor[] Parse(JsonNode? roster)=>roster.Rows("veilkeepers")
        .Where(v=>!string.IsNullOrWhiteSpace(v.Str("veilkeeperId"))&&v.At("latitude")!=null&&v.At("longitude")!=null)
        .Select(v=>new WorldActor(v.Str("displayName","Veilkeeper"),new(v.Num("latitude",double.NaN),v.Num("longitude",double.NaN)),"veilkeeper",v.Str("veilkeeperId"),
            VisualAssetKey:Sprite,Keeper:new(Math.Max(1,v.Num("interactionRadiusMeters",18)),v.Bool("isFallback"),v.Str("questIndicator","none"),v.Bool("canReturnToLife"))))
        .Where(a=>a.Point.Valid).ToArray();
    internal IReadOnlyList<MapAction> Actions(WorldActor actor,GeoPoint local){
        bool near=local.Valid&&local.Distance(actor.Point)<=Reach;
        var actions=new List<MapAction>{new("return_to_life",near?"Return to Life":"Move Closer",near)};
        if(Quest is "quest" or "quest_active" or "quest_complete")actions.Add(new("talk","Talk",near));
        actions.Add(new("close","Close",true));
        return actions;
    }
    internal static string Path(string id,string operation)=>"/api/game/veilkeepers/"+Uri.EscapeDataString(id)+"/"+operation;
}

internal sealed partial class CreatureSprites
{
    static readonly RadialGradientBrush VeilAura=new(new GradientStopCollection{
        new(Color.FromArgb(238,49,8,81),0),new(Color.FromArgb(208,74,12,119),.47),
        new(Color.FromArgb(121,58,7,95),.74),new(Color.FromArgb(0,58,7,95),1)});
    BitmapSource[]? veilFrames;
    // Android VeilkeeperIdle uses a padded union of the 16 idle silhouettes.
    // Cache the blurred purple edge separately from the ordinary enemy frames.
    static BitmapSource VeilFrame(BitmapSource frame){
        const int w=102,h=88;
        var pixels=new byte[w*h*4];
        frame.CopyPixels(new Int32Rect(54,50,w,h),pixels,w*4,0);
        var soft=new double[w*h];var kernel=Enumerable.Range(-12,25).Select(i=>Math.Exp(-i*i/32d)).ToArray();
        var norm=kernel.Sum();
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            for(int k=-12;k<=12;k++)if(x+k>=0&&x+k<w)soft[y*w+x]+=pixels[4*(y*w+x+k)+3]*kernel[k+12]/norm;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int i=(y*w+x)*4;double a=pixels[i+3]/255d,blur=0;
            for(int k=-12;k<=12;k++)if(y+k>=0&&y+k<h)blur+=soft[(y+k)*w+x]*kernel[k+12]/norm;
            double edge=blur/255*(1-a);
            pixels[i]=(byte)Math.Min(255,pixels[i]*a+186*edge);
            pixels[i+1]=(byte)Math.Min(255,pixels[i+1]*a+31*edge);
            pixels[i+2]=(byte)Math.Min(255,pixels[i+2]*a+119*edge);
            pixels[i+3]=(byte)Math.Min(255,(a+edge)*255);
        }
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);result.Freeze();return result;
    }
    Task<bool>? preparingVeil;
    internal Task<bool> PrepareVeilAsync(){
        if(veilFrames!=null)return Task.FromResult(true);
        if(preparingVeil==null||preparingVeil.IsCompleted)preparingVeil=LoadVeilAsync();
        return preparingVeil;
    }
    private async Task<bool> LoadVeilAsync(){
        // The world can already be decoding a pet or enemy on ghost entry.
        while(loading!=null&&!disposed)await loading.Task;
        if(!await PrimeAsync(Veilkeeper.Sprite)||disposed)return false;
        var source=frames[Veilkeeper.Sprite+":idle"];
        veilFrames=await Task.Run(()=>source.Select(VeilFrame).ToArray());
        if(!disposed)changed?.Invoke();
        return !disposed;
    }
    internal void DrawKeeper(DrawingContext dc,Point foot,bool selected){
        const double scale=92d/102;
        var center=foot-new Vector(0,30*scale);
        dc.DrawEllipse(VeilAura,null,center,46,46);
        if(veilFrames==null){
            if(!disposed&&!failed.Contains(Veilkeeper.Sprite+":idle"))_=PrepareVeilAsync();
        }else{
            long duration=Math.Max(1,definitions[Veilkeeper.Sprite].At("animations").At("idle").Int("durationMs",1333));
            var frame=veilFrames[Environment.TickCount64%duration*veilFrames.Length/duration];
            dc.DrawImage(frame,new Rect(foot.X-46,foot.Y-74*scale,92,88*scale));
        }
        if(selected)dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromRgb(255,223,124)),2),center,39,39);
    }
}
