using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

// The work view captures gestures only. Never grade an interaction or manufacture an outcome here.
internal sealed partial class CraftWork : FrameworkElement
{
    internal const string Anvil="blacksmith_hammer_targets_v1",Forge="blacksmith_forge_heat_hold_v1",
        Alchemy="alchemy_mortar_grinding_v1",Tailor="tailoring_threadwork_v1",Leather="leatherworking_bladework_v1";
    internal static string Kind(string key)=>key.ToLowerInvariant() switch{
        "home.station.blacksmith_anvil.v1"=>Anvil,"home.station.blacksmith_forge.v1"=>Forge,
        "home.station.alchemy.v1"=>Alchemy,"home.station.tailoring_workbench.v1"=>Tailor,
        "home.station.leatherworking_tanning.v1"=>Leather,_=>""};
    readonly string kind,mode,background;
    readonly UiCatalog catalog;
    readonly Action<string> status,sound;
    readonly Action<JsonObject> submit;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(16)};
    readonly JsonNode? profile;
    readonly JsonNode[] paths;
    readonly string[] directions;
    readonly List<(long Time,bool Held)> events=[];
    record Sample(Point P,long Time);
    readonly List<Sample> active=[];
    readonly List<Sample[]> strokes=[];
    readonly HashSet<int> sectors=[];
    long start=-1,finish=-1,impact=-10000,now;
    double lastAngle,capturedAngle,travel;
    bool stopped,held;
    JsonObject? evidence;
    int Count=>strokes.Count;
    static Point XY(JsonNode n)=>new(n.Num("x",-1),n.Num("y",-1));
    static bool Unit(Point p)=>p.X is >=0 and <=1&&p.Y is >=0 and <=1;
    static Point[] Points(JsonNode n)=>n.Rows("controlPoints").Select(XY).ToArray();
    static double ClampUnit(double f)=>Math.Clamp(f,0,1);
    static double Angle(Point p)=>Math.Atan2((p.Y-.445)/.135,(p.X-.5)/.155);
    static double Arc(double a,double b)=>Math.Abs(Math.IEEERemainder(a-b,Math.Tau));
    static readonly Point Origin=new(.5,.31);
    bool HeatingDone=>start>=0&&now-start>=6000;
    internal string Hint=>kind switch{
        Anvil=>"4 hammer strikes • Hit each target • Keep a steady rhythm",
        Forge=>"Hold to raise heat • Release to cool • Keep the marker in the ideal band",
        Alchemy=>"Start on the pestle • Follow the arrow • 4 smooth circular grinds",
        Tailor=>"Start at the glowing circle • Follow the thread path • 4 smooth passes",
        _=>"Start at the glow • Follow the blade lane • Stay near the pace marker • 4 strokes"};
    string Progress(){
        if(kind==Forge)return finish>=0?now>=finish-650?"Batch poured!":"Pouring the batch.":HeatingDone?"Heat ready • Tap POUR":"Press and hold the bellows to begin";
        if(Count==4)return kind switch{Anvil=>"Forging complete!",Alchemy=>"Alchemy complete!",Tailor=>"Threadwork complete!",_=>"Bladework complete!"};
        string action=mode switch{"spin"=>"Wind","weave"=>"Weave","padding"=>"Quilt","seam"=>"Stitch","scrape"=>"Scrape","cut"=>"Cut","shape"=>"Shape",_=>kind==Alchemy?"Grind":"Strike"};
        return $"{action} {Count+1} / 4"+(kind==Alchemy?" • "+(directions[Count]=="ccw"?"Counter-clockwise":"Clockwise"):"");
    }
    internal CraftWork(UiCatalog catalog,string kind,JsonNode session,Action<string> status,Action<string> sound,Action<JsonObject> submit){
        this.catalog=catalog;this.kind=kind;this.status=status;this.sound=sound;this.submit=submit;
        background=kind switch{Anvil=>"blacksmith_anvil_work_surface",Forge=>"forge_work_surface",Alchemy=>"alchemy_work_surface",Tailor=>"tailoring_work_surface",_=>"leatherworking_work_surface"};
        profile=kind==Anvil?null:session.At(kind switch{Forge=>"forgeHeatProfile",Alchemy=>"alchemyGrindProfile",Tailor=>"tailoringThreadworkProfile",_=>"leatherworkingBladeworkProfile"});
        directions=CraftBook.Strings(profile,"directions");
        mode=kind is Tailor or Leather?profile.Str("presentation").Trim().ToLowerInvariant():"";
        paths=(kind==Anvil?session.Rows("targets"):profile.Rows("paths")).OrderBy(n=>n.Int("index")).ToArray();
        bool four=paths.Select(p=>p.Int("index",-1)).SequenceEqual(new[]{0,1,2,3});
        bool valid=kind switch{
            Forge=>profile.Num("startingHeat",-1) is >=0 and <=1&&profile.Num("idealMinimumHeat",-1)>=0&&profile.Num("idealMaximumHeat",2)<=1&&
                profile.Num("idealMinimumHeat")<profile.Num("idealMaximumHeat")&&profile.Num("heatGainPerSecond")>0&&profile.Num("heatLossPerSecond")>0,
            Alchemy=>directions.Length==4&&directions.All(d=>d is "cw" or "ccw"),
            Anvil=>four&&paths.All(p=>Unit(XY(p))),
            Tailor or Leather=>four&&paths.All(p=>Points(p).Length is >=2 and <=8&&Points(p).All(Unit))&&
                (kind==Tailor?mode is "spin" or "weave" or "padding" or "seam":
                mode is "scrape" or "cut" or "shape"&&paths.All(p=>p.Num("laneHalfWidth") is >=.04 and <=.14&&p.Int("targetDurationMilliseconds") is >=450 and <=2500)),
            _=>false};
        if(!valid||session.Str("interactionType").ToLowerInvariant()!=kind||string.IsNullOrWhiteSpace(session.Str("interactionSessionId"))||
           DateTimeOffset.TryParse(session.Str("expiresAt"),out var expiry)&&expiry<=DateTimeOffset.UtcNow)
            throw new InvalidOperationException("This station returned an invalid or expired interaction. Please try again.");
        Height=390;ClipToBounds=true;Cursor=Cursors.Cross;
        status(Progress());
        timer.Tick+=(_,_)=>Advance(Environment.TickCount64);
        Loaded+=(_,_)=>{if(!stopped)timer.Start();};
        Unloaded+=(_,_)=>Stop();
    }
    internal void Stop(){stopped=true;timer.Stop();if(IsMouseCaptured)ReleaseMouseCapture();}
    void Advance(long time){
        if(stopped)return;
        now=time;
        if(kind==Forge){
            if(HeatingDone)held=false;
            status(Progress());
        }
        InvalidateVisual();
        if(evidence!=null&&time>=finish){Stop();submit(evidence);}
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        e.Handled=true;Down(e.GetPosition(this),Environment.TickCount64);
        if(held||active.Count!=0)CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)Move(e.GetPosition(this),Environment.TickCount64,false);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        if(!IsMouseCaptured)return;
        e.Handled=true;Move(e.GetPosition(this),Environment.TickCount64,true);ReleaseMouseCapture();
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){
        active.Clear();if(held&&!stopped)Bellows(false,Environment.TickCount64);
    }
    void Bellows(bool press,long t){
        if(start<0)start=t;
        if(held==press||t-start>=6000)return;
        long ms=Math.Max(t-start,events.Count>0?events[^1].Time+1:0);
        if(ms>6000)return;
        held=press;events.Add((ms,held));
        if(held)sound("forge_bellows");
    }
    void Down(Point pos,long time){
        if(stopped||evidence!=null||active.Count>0)return;
        now=time;var p=Normalize(pos);
        if(kind==Forge){
            if(!HeatingDone){if(new Rect(.665,.285,.335,.265).Contains(p))Bellows(true,time);return;}
            if(!Pour.Contains(pos))return;
            sound("forge_pour");
            evidence=JsonSerializer.SerializeToNode(new{bellowsEvents=events.Select(x=>new{state=x.Held?"pressed":"released",timeMilliseconds=x.Time}),pourTimeMilliseconds=time-start})!.AsObject();
            finish=time+1500;
            return;
        }
        if(kind==Anvil){
            if(start<0)start=time;
            active.Add(new(p,time-start));Accept(time);return;
        }
        if(kind==Alchemy?(pos-Pixel(Origin)).Length>64:(p-Points(paths[Count])[0]).Length>.16)return;
        if(Count==0)start=time;
        travel=0;sectors.Clear();lastAngle=capturedAngle=Angle(p);
        active.Add(new(p,time-start));Sector(lastAngle);
    }
    void Sector(double angle)=>sectors.Add((int)((angle+Math.Tau)%Math.Tau*8/Math.Tau));
    void Move(Point pos,long time,bool up){
        if(stopped||evidence!=null)return;
        now=time;
        if(kind==Forge){if(up)Bellows(false,time);return;}
        if(active.Count==0)return;
        var p=Normalize(pos);long ms=time-start;
        if(kind==Alchemy){
            var angle=Angle(p);Sector(angle);travel+=Arc(lastAngle,angle);lastAngle=angle;
            bool done=travel>=(up?4.55:4.95)&&sectors.Count>=6;
            if(ms>active[^1].Time&&(done||Arc(capturedAngle,angle)>=.20||ms-active[^1].Time>=180)){
                if(active.Count==32)active.RemoveAt(31);
                active.Add(new(p,ms));capturedAngle=angle;
            }
            if(done&&active.Count>=8)Accept(time);
        }else{
            if(ms>active[^1].Time)active.Add(new(p,ms));
            if(up&&active[^1].Time-active[0].Time>=160&&(p-Points(paths[Count])[^1]).Length<=.18)Accept(time);
        }
        if(up)active.Clear();
    }
    // Android interpolates sparse passes and bounds long paths without dropping either endpoint.
    static Sample[] Compact(List<Sample> a){
        int count=Math.Clamp(a.Count,6,32);
        if(count==a.Count)return a.ToArray();
        var result=new Sample[count];
        for(int i=0;i<count;i++){
            double x=(a.Count-1)*i/(count-1d),f=x-(int)x;
            var l=a[(int)x];var r=a[Math.Min((int)x+1,a.Count-1)];
            result[i]=new(l.P+(r.P-l.P)*f,Math.Max(i==0?0:result[i-1].Time+1,l.Time+(long)Math.Round((r.Time-l.Time)*f,MidpointRounding.AwayFromZero)));
        }
        return result;
    }
    void Accept(long time){
        strokes.Add(kind is Tailor or Leather?Compact(active):active.ToArray());active.Clear();impact=time;
        sound(kind switch{Anvil=>"blacksmith_hammer_strike",Alchemy=>Count==4?"alchemy_reaction_pop":"alchemy_grinding",
            Tailor=>"tailoring_cloth",_=>mode=="scrape"?"leatherworking_leather":"leatherworking_cut"});
        status(Progress());
        if(Count!=4)return;
        if(kind==Tailor)sound("tailoring_cut");
        finish=time+(kind switch{Anvil=>650,Alchemy=>1000,Tailor=>800,_=>700});
        if(kind==Anvil)evidence=JsonSerializer.SerializeToNode(new{strikes=strokes.Select((s,i)=>new{targetIndex=i,x=s[0].P.X,y=s[0].P.Y,timeMilliseconds=s[0].Time})})!.AsObject();
        else evidence=new JsonObject{[kind switch{Alchemy=>"alchemyStrokes",Tailor=>"tailoringStrokes",_=>"leatherworkingStrokes"}]=
            JsonSerializer.SerializeToNode(strokes.Select((s,index)=>new{index,samples=s.Select(x=>new{x=x.P.X,y=x.P.Y,timeMilliseconds=x.Time})}))};
    }
}
