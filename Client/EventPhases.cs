using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class EventMarkers
    {
        readonly Dictionary<string,(int Phase,int Missing)> phases=new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,(string Activity,string Rank)> encounters=new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,(string Definition,string Name)> names=new(StringComparer.OrdinalIgnoreCase);
        long observedAt,phaseStart;
        FrameworkElement? notice;
        string phaseEvent="";
        internal bool Announcing=>notice!=null;
        internal long ObservedAt=>observedAt;
        internal string? Activity(string spawn,long now)=>now-observedAt is >=0 and <=15000&&encounters.TryGetValue(spawn,out var hit)?hit.Activity:null;
        internal CreatureActorInfo? Source(string spawn,long now){
            if(map.FindActor("creature",spawn)?.Creature is {WorldEvent:true} source)return source;
            if(Activity(spawn,now)!=null)return new(false,0,"",false,Rank:encounters[spawn].Rank,WorldEvent:true);
            return map.Actors.FirstOrDefault(a=>a.Creature?.WorldEvent==true&&a.Id.Equals(spawn,StringComparison.OrdinalIgnoreCase))?.Creature;
        }
        internal bool Waking {get;private set;}
        internal void AfterCombat(){nextPoll=0;}
        void ObserveEvents(JsonNode response,long now){
            var all=map.FieldEvents;
            var before=encounters.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool wasWaking=Waking;
            if(all.Length>0){encounters.Clear();observedAt=now;}
            Waking=false;
            foreach(var id in phases.Keys.ToArray()){
                if(all.Any(e=>e.Str("id").Equals(id,StringComparison.OrdinalIgnoreCase)))continue;
                var old=phases[id];
                if(old.Missing>=2)phases.Remove(id);
                else phases[id]=(old.Phase,old.Missing+1);
            }
            foreach(var e in all){
                var id=e.Str("id");var phase=Math.Max(1,e.Int("currentPhase"));
                names[id]=(e.Str("eventDefinitionId"),WorldMap.EventName(e));
                if(e.Str("status").ToLowerInvariant() is not ("active" or "resolution_grace"))continue;
                bool slime=WorldMap.IsSlime(e);
                if(phases.TryGetValue(id,out var prior)&&phase>prior.Phase&&(slime||WorldMap.IsBone(e))&&!host.CombatOwnsInput&&!host.InProcedural)
                    Transition(e,phase,now);
                phases[id]=(Math.Max(phase,prior.Phase),0);
                foreach(var c in e.Rows("creatures")){
                    string spawn=c.Str("creatureSpawnId");
                    if(string.IsNullOrWhiteSpace(spawn)||c.Int("phaseNumber",phase)!=phase||
                        c.Str("status").Equals("defeated",StringComparison.OrdinalIgnoreCase))continue;
                    encounters[spawn]=(slime?"SLIME_BLOOM":WorldMap.IsBone(e)?"BONE_RISING":"WORLD_EVENT",c.Str("rank"));
                    if(!c.Str("disposition").Equals("hostile",StringComparison.OrdinalIgnoreCase))continue;
                    var point=new GeoPoint(c.Num("latitude",double.NaN),c.Num("longitude",double.NaN));
                    double radius=Math.Max(c.Num("aggroRadiusMeters"),c.Num("encounterTriggerRadiusMeters"));
                    if(point.Valid&&double.IsFinite(radius)&&radius>0&&map.Position.Distance(point)<=radius+2)Waking=true;
                }
            }
            if(phaseEvent!=""&&!all.Any(e=>e.Str("id")==phaseEvent))ClearPhase();
            if(!host.preview&&!host.InProcedural&&(Waking&&!wasWaking||all.Length>0&&!before.SetEquals(encounters.Keys))){
                // Wake the ordinary heartbeat and cell read. Never initiate combat by proximity here.
                host.lastActors=host.lastHeartbeat=DateTime.MinValue;
            }
            QueueRewards(response);
        }

        void Transition(JsonNode e,int phase,long now){
            var (center,radius)=map.EventCircle(e);
            if(!double.IsFinite(radius)||radius<=0)return;
            bool boss=phase>=3,bone=WorldMap.IsBone(e);double diameter=Math.Max(54,radius)*2;
            if(center.X+diameter>=0&&center.Y+diameter>=0&&center.X-diameter<=map.ActualWidth&&center.Y-diameter<=map.ActualHeight){
                host.worldFeedback?.Show(bone?(boss?"TIME_CHANNEL":"CASTING_ORBIT"):boss?"ASTRAL_RITUAL":"STAR_SIGIL",center,false,bone?"7E60A4":"67DB6F",
                    expandFrom:boss?.12:.20,expandTo:diameter);
                host.worldFeedback?.Show(boss?"STAR_NOVA":"BUFF_RISING",center,false,bone?"ADB5D2":"94EC7B",delay:120,
                    expandFrom:.16,expandTo:diameter*(boss?1.1:.92));
            }
            if(map.Position.Distance(WorldMap.EventAnchor(e))>e.Num("fogRadiusMeters",45))return;
            ClearPhase();
            const string doc="Notices.editor.json";
            var frame=host.catalog.Node(doc,bone?"animated17":"animated12")!;
            var ui=new SharedUi(host.catalog,doc,"Phone",frame.Str("when"));
            ui.Values["ui.event"]=WorldMap.EventName(e).ToUpperInvariant();
            var name=e.Str("phaseName");
            ui.Values["ui.phase"]=string.IsNullOrWhiteSpace(name)?"New Phase":name;
            ui.Values["ui.number"]="PHASE "+phase;
            var box=ui.Box(frame,host.root.ActualWidth,host.root.ActualHeight)!.Value;
            foreach(var part in frame.Rows("children").Where(n=>n.Str("kind")=="Text")){
                string key=part.Str("binding");
                ui.Factories[key]=(w,h)=>{
                    var line=SharedUi.Text(part,ui.Values[key]);
                    if(key!="ui.number")line.FontFamily=new FontFamily("Times New Roman");
                    if(key=="ui.phase")line.FontStyle=FontStyles.Italic;
                    line.TextWrapping=TextWrapping.NoWrap;
                    for(;line.FontSize>12;line.FontSize--){
                        line.Measure(new Size(double.PositiveInfinity,h));
                        if(line.DesiredSize.Width<=w)break;
                    }
                    return line;
                };
            }
            notice=ui.Build(frame,box.Width,box.Height);
            notice.IsHitTestVisible=false;notice.Opacity=0;notice.RenderTransformOrigin=new Point(.5,.5);
            notice.HorizontalAlignment=HorizontalAlignment.Center;notice.VerticalAlignment=VerticalAlignment.Top;
            notice.Margin=new Thickness(0,box.Top,0,0);
            Panel.SetZIndex(notice,900);host.root.Children.Add(notice);
            phaseStart=now;phaseEvent=e.Str("id");offerAfter=now+3200;
        }
        internal void AnimatePhase(long now){
            if(notice==null)return;
            if(host.CombatOwnsInput||host.InProcedural||now-phaseStart>=3000){ClearPhase();return;}
            // Android ValueAnimator's default accelerate/decelerate curve.
            double p=(1-Math.Cos(Math.PI*Math.Clamp((now-phaseStart)/3000d,0,1)))/2;
            notice.Opacity=Math.Clamp(p<.12?p/.12:p>.8?(1-p)/.20:1,0,1);
            double scale=p<.12?.82+p*2:p<.20?1.06-(p-.12)*.75:1;
            notice.RenderTransform=new ScaleTransform(scale,scale);
        }
        internal void ClearPhase(){
            if(notice!=null)host.root.Children.Remove(notice);
            notice=null;phaseEvent="";
        }
    }
}
