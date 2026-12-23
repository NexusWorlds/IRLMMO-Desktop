using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed record BossMapMarker(JsonNode Event,GeoPoint Site,DateTimeOffset Clock,double Radius,int? Health,int Max)
{
    internal double Age=>DateTimeOffset.TryParse(Event.Str("ritualStartedAt"),out var start)?(Clock-start).TotalSeconds:double.PositiveInfinity;
    internal bool Frost=>Event.At("boss").Str("key")=="kragthorn";
    internal bool Cinder=>Event.At("boss").Str("key")=="cinderback";
    internal static GeoPoint At(GeoPoint site,Vector offset)=>new(
        Math.Clamp(site.Latitude+offset.Y/111195,-90,90),
        (site.Longitude+offset.X/(111195*Math.Max(.01,Math.Cos(site.Latitude*Math.PI/180)))+540)%360-180);
}

internal sealed partial class CreatureSprites
{
    internal double BossTop(string key)=>bossBounds.TryGetValue(key,out var bounds)?bounds.Top:.29;
}

internal sealed partial class WorldMap
{
    BossMapMarker? bossMarker;
    long lastBossHit;
    internal Task<bool> PrimeBoss(string key)=>creatures.PrimeIdleAsync(key);
    internal void BossMarker(BossMapMarker? value){
        if(value==null&&bossMarker==null)return;
        if(value==null||value.Event.Str("id")!=bossMarker?.Event.Str("id"))lastBossHit=0;
        else if(value.Health<bossMarker?.Health)lastBossHit=Environment.TickCount64;
        bossMarker=value;InvalidateVisual();
    }

    // WorldBossMarkerView draws the boundary, emergence, ward and actor in map space.
    void DrawWorldBoss(DrawingContext dc,Point center,double w,double h){
        if(bossMarker is not {} m)return;
        Point p=Project(m.Site,center);
        static Brush Ink(string color)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        if(m.Radius>0){
            double radius=(Project(BossMapMarker.At(m.Site,new(m.Radius,0)),center)-p).Length;
            dc.DrawEllipse(null,new Pen(Ink("#CABBEDFF"),2),p,radius,radius);
        }
        if(p.X< -140||p.X>w+140||p.Y< -60||p.Y>h+260)return;
        var boss=m.Event.At("boss");
        string key=boss.Str("visualAssetKey");
        double progress=Math.Clamp(m.Age/4,0,1);
        double seconds=DateTimeOffset.TryParse(m.Event.Str("closesAt"),out var end)?Math.Ceiling((end-m.Clock).TotalSeconds):0;
        if(seconds>0){
            if(progress<1){
                var glow=Ink(m.Frost?"#DE7EEAFF":m.Cinder?"#D7FF8B3D":"#8293CACE");
                dc.PushOpacity(1-progress);
                for(int i=0;i<18;i++){
                    double a=i*Math.Tau/18,spread=18+72*progress,size=m.Cinder?2+i%3:6+i%4;
                    var particle=p+new Vector(Math.Cos(a)*spread,Math.Sin(a)*spread*.35-(12+i%5*8)*progress);
                    dc.DrawEllipse(glow,null,particle,size,size);
                }
                dc.Pop();
            }
            dc.PushOpacity(Math.Clamp((progress-.4)/.45,0,1));
            dc.DrawEllipse(Ink("#2674CBFF"),new Pen(Ink("#BC97DEFC"),2),new(p.X,p.Y-65),118,94);
            dc.Pop();
        }
        double emergence=Math.Clamp((progress-.2)/.65,0,1),top=p.Y-196+(1-emergence)*(m.Cinder?44:24);
        long elapsed=Environment.TickCount64-lastBossHit;
        dc.PushOpacity(emergence);
        creatures.DrawBattle(dc,key,new Rect(p.X-140,top,280,252),false,elapsed<350?"hit":"idle",elapsed);
        dc.Pop();
        string status=seconds>0?$"Shield drops in {(int)seconds/60}:{(int)seconds%60:00}":m.Health!=null?$"{m.Health} / {m.Max} HP":"";
        double height=status==""?26:44;
        var box=new Rect(Math.Clamp(p.X-119,0,Math.Max(0,w-238)),top+252*creatures.BossTop(key)-6-height,238,height);
        dc.DrawRoundedRectangle(Ink("#DC191714"),new Pen(Ink("#B18440"),1.5),box,9,9);
        void Line(string line,double y,int size,string color){
            var text=new FormattedText(line,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Roboto, Arial"),size,
                Ink(color),VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=222,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Center};
            dc.DrawText(text,new Point(box.Left+8,box.Top+y));
        }
        Line(boss.Str("name"),4,13,"#F6ECCF");
        if(status!="")Line(status,21,14,"#FFCF68");
    }
}

public sealed partial class MainWindow
{
    sealed partial class FinderSession
    {
        FrameworkElement? stageView;
        string stageKey="";
        bool Staging=>stage!=null&&stage.At("fight")==null&&
            Time(stage,"serverTimeUtc").AddMilliseconds(Environment.TickCount64-stageReceived)<Time(stage.At("activeEvent"),"closesAt");

        void RenderStage(){
            if(!Current||host.hud==null)return;
            var fight=stage.At("fight");
            string caption=fight.Str("state") switch{
                "victory"=>stage.At("activeEvent").At("boss").Str("name").Split(',')[0]+" defeated",
                "withdrawn" or "abandoned"=>"Encounter ended",
                "active"=>fight.Str("combatEntryMessage","Entering combat."),
                _=>"World Boss staging"
            };
            bool staging=Staging,staff=staging&&startAllowed==stageId,result=fight!=null&&fight.Str("state")!="active";
            bool credit=fight.Str("state")=="victory"&&fight.Bool("credited");
            string counts=staging&&stage.At("inFinder")!=null&&stage.At("atSite")!=null?$"{stage.Int("inFinder")} queued  /  {stage.Int("atSite")} at boss":"";
            string key=AtBoss&&stage!=null&&!host.CombatOwnsInput?$"{stageId}|{caption}|{counts}|{staff}|{result}|{credit}|{acting}|{stage.Int("atSite")}":"";
            if(key==stageKey)return;
            stageKey=key;
            if(stageView!=null){host.hud.Children.Remove(stageView);stageView=null;}
            if(key!=""){
                var frame=host.catalog.Node(Doc,"bossStage")!;
                var ui=new SharedUi(host.catalog,Doc,"Phone",frame.Str("when"));
                ui.Values["ui.bossCaption"]=caption;
                if(counts!="")ui.Values["ui.bossCounts"]=counts;else ui.Hidden.Add("bossCounts");
                if(!staff)ui.Hidden.Add("bossStart");
                if(!credit)ui.Hidden.Add("bossCredit");
                ui.Hidden.Add(result?"bossLeave":"bossDismiss");
                ui.Actions["ui.bossStart"]=()=>Pending=StartNow(stageId);
                ui.Actions["ui.bossLeave"]=()=>{
                    if(!Active||host.tradePrompt!=null||acting)return;
                    Prompt("ui1272","This releases your place and returns you to your outdoor position.",host.CloseTradePrompt,
                        ()=>{host.CloseTradePrompt();Pending=LeaveStage();});
                };
                ui.Actions["ui.bossDismiss"]=()=>Pending=LeaveStage();
                if(acting||stage.Int("atSite")<1)ui.Disabled.Add("ui.bossStart");
                if(acting)ui.Disabled.UnionWith(["ui.bossLeave","ui.bossDismiss"]);
                double width=frame.Num("w");
                stageView=ui.Build(frame,width,ui.SheetHeight(frame,width,frame.Num("h")));
                Panel.SetZIndex(stageView,2);host.hud.Children.Add(stageView);
            }
            host.LayoutHud();host.RefreshStatus();
        }

        internal double StageBottom=>stageView!=null&&double.IsFinite(Canvas.GetTop(stageView))?Canvas.GetTop(stageView)+stageView.Height+6:0;
        internal void PlaceStage(double w,double h){
            if(stageView==null)return;
            var frame=host.catalog.Node(Doc,"bossStage")!;
            double y=Math.Max(UiCatalog.Frame(frame,w,h,UiCatalog.Band(w,h))?.Y??0,
                (DesktopHudFrame(host.catalog,"hud_radar",w,h)?.Bottom??0)+8);
            Canvas.SetLeft(stageView,w-stageView.Width+frame.Num("x"));Canvas.SetTop(stageView,y);
            var tracker=host.hudElements.FirstOrDefault(pair=>pair.Value=="hud_tracker").Key;
            if(tracker==null)return;
            double top=Math.Max(StageBottom,Canvas.GetTop(tracker));
            Canvas.SetTop(tracker,top);
            tracker.Height=Math.Max(1,Math.Min(tracker.Height,h-90-top));
        }
    }
}
