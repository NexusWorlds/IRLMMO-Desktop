using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

// Normalized samples from the actual pointer. Scoring and yields belong to the server.
internal sealed class GatherStroke(bool mining)
{
    internal sealed record Sample(double x,double y,long timeMilliseconds);
    readonly List<Sample> samples=[];
    readonly JsonArray strokes=[];
    long down;
    internal int Count=>strokes.Count;
    internal bool Active=>samples.Count>0;
    internal JsonObject Evidence=>Count==3?new(){["strokes"]=strokes.DeepClone()}:throw new InvalidOperationException("Incomplete strokes");
    internal void Cancel()=>samples.Clear();
    static Sample At(Point p,long time)=>new(Math.Clamp(p.X,0,1),Math.Clamp(p.Y,0,1),time);
    internal void Begin(Point p,long now){
        if(Count==3)return;
        samples.Clear();down=now;samples.Add(At(p,0));
    }
    internal void Move(Point p,long now){
        if(Active&&now-down-samples[^1].timeMilliseconds>=18)samples.Add(At(p,now-down));
    }
    internal bool End(Point p,long now){
        if(!Active)return false;
        samples.Add(At(p,Math.Max(1,now-down)));
        try{
            int last=samples.Count-1,apex=samples.IndexOf(samples.MinBy(s=>s.y)!);
            bool right=Count%2==0;
            if(mining){
                if(apex==0||apex==last||samples[0].y-samples[apex].y<.15||samples[last].y-samples[apex].y<.20)return false;
            }else if((samples[last].x-samples[0].x)*(right?1:-1)<.20)return false;
            var indices=last<48?Enumerable.Range(0,last+1).ToArray():
                Enumerable.Range(0,48).Select(i=>(int)Math.Round(i*last/47d)).ToArray();
            if(mining&&!indices.Contains(apex)){
                var nearest=Enumerable.Range(1,46).MinBy(i=>Math.Abs(indices[i]-apex));
                indices[nearest]=apex;
            }
            var points=new JsonArray();
            foreach(var i in indices){
                var s=samples[i];
                points.Add(new JsonObject{["x"]=s.x,["y"]=s.y,["timeMilliseconds"]=s.timeMilliseconds});
            }
            strokes.Add(new JsonObject{["direction"]=mining?"raise_then_strike":right?"left_to_right":"right_to_left",["points"]=points});
            return true;
        }finally{samples.Clear();}
    }
}
