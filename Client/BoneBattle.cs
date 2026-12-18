using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    // CombatBattlefieldPropView is decoration. Only the participant in the slot may be targeted.
    readonly Dictionary<string,Grave> graves=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> announcedWaves=new(StringComparer.OrdinalIgnoreCase);
    string activeWave="",warningOwner="",warningText="";
    internal int GraveCount=>graves.Count;
    internal int WarningGraves=>graves.Values.Count(g=>g.Warning);

    sealed class Grave(ImageSource art,string state):FrameworkElement
    {
        internal bool Warning;
        protected override void OnRender(DrawingContext dc){
            if(Warning||state=="active"){
                var glow=new RadialGradientBrush{RadiusX=52d/112,RadiusY=52d/88};
                glow.GradientStops.Add(new(Color.FromArgb(112,137,103,177),0));
                glow.GradientStops.Add(new(Color.FromArgb(54,118,102,153),.5));
                glow.GradientStops.Add(new(Colors.Transparent,1));
                dc.DrawRectangle(glow,null,new Rect(10,14,112,88));
            }
            var scale=Math.Min(132/art.Width,116/art.Height)*(Warning?1.10:state=="active"?1.05:state=="spent"?.96:1);
            var w=art.Width*scale;var h=art.Height*scale;
            dc.PushOpacity(Warning||state=="active"?1:state=="spent"?.55:.84);
            dc.PushTransform(new ScaleTransform(-1,1,66,58));
            dc.DrawImage(art,new Rect(66-w/2,58-h/2,w,h));dc.Pop();dc.Pop();
        }
    }

    void BindGraves(JsonNode[] slots){
        graves.Clear();
        if(slots.Length==0)return;
        var layout=ActorLayout(slots.Length,stage.Height,true);
        for(int i=0;i<slots.Length;i++){
            var p=slots[i].At("prop");
            if(p.Str("visualAssetKey").Trim().ToLowerInvariant()!=WorldMap.GraveKey||
                catalog.Art("world_event_bone_rising_grave") is not {} art)continue;
            var grave=new Grave(art,p.Str("state").ToLowerInvariant()){IsHitTestVisible=false};
            graves[slots[i].Str("slotKey")]=grave;
            SharedUi.Put(stage,grave,new Rect(W-8-layout.Width/2-66,stage.Height-layout.Bottom-layout.Step*i-138,132,116));
        }
    }

    CastInfo? graveCast;
    void UpdateGraves(){
        if(graves.Count==0&&activeWave=="")return;
        JsonNode? selected=null;long deadline=long.MaxValue;
        if(graves.Count>0&&!CombatApi.Terminal(snapshot)&&!snapshot.At("defeatRelease").Bool("isPending"))
        foreach(var wave in snapshot.At("encounterMechanic").Rows("reinforcementWaves")){
            if(wave.Bool("triggered")||wave.Bool("cancelled")||wave.Int("telegraphDelayMilliseconds")<=0||
                !DateTimeOffset.TryParse(wave.Str("telegraphStartedAt"),out var start)||
                !wave.Rows("spawns").Any(s=>graves.ContainsKey(s.Str("slotKey"))))continue;
            long end=start.ToUnixTimeMilliseconds()+wave.Int("telegraphDelayMilliseconds");
            if(end<=castNow||end>=deadline)continue;
            selected=wave;deadline=end;
        }
        var key=selected==null?"":selected.Str("waveKey")+":"+selected.Str("telegraphStartedAt");
        if(key!=activeWave&&activeWave!=""&&!holding)bannerUntil=0;
        activeWave=key;
        warningOwner=selected.Str("triggerParticipantId");
        var presentation=selected.At("presentation");
        var text=selected.Str("telegraphText").Trim();
        if(text==""||text.Equals("Encounter Mechanic",StringComparison.OrdinalIgnoreCase))text="Rise, my minions!";
        warningText=presentation.Str("activeLabel").Trim().ToUpperInvariant();
        if(warningText=="ENCOUNTER MECHANIC"||warningText==text.ToUpperInvariant())warningText="";
        if(warningText!=""&&selected!=null&&presentation.Bool("showCountdown",true))warningText+=$" \u00b7 {Math.Ceiling((deadline-castNow)/1000d)}s";
        bool first=selected!=null&&announcedWaves.Add(key);
        if(selected!=null&&!holding&&ById(warningOwner) is {} caster){
            var profile=Data.At("mechanics").At(presentation.Str("presentationProfileKey"));
            headerCast=graveCast=new(selected,NameOf(caster),text,presentation.Str("instructionText"),
                profile.Str("icon","ability_necromancer_command_undead_violet"),HoldTint,false,
                deadline,selected.Int("telegraphDelayMilliseconds"));
        }
        if(first)AnnounceMechanic(text,Math.Min(castNow+1000,deadline),false);
        foreach(var (slot,prop) in graves){
            bool warning=selected.Rows("spawns").Any(s=>s.Str("slotKey").Equals(slot,StringComparison.OrdinalIgnoreCase));
            if(warning!=prop.Warning){prop.Warning=warning;prop.InvalidateVisual();}
            if(!warning||!first)continue;
            var at=new Point(GetLeft(prop)+66,GetTop(prop)+116*.55);
            feedback.Show("CASTING_ORBIT",at,false,"8C69B8");
            feedback.Show("BUFF_RISING",at,false,"C2ADE1",delay:180);
        }
    }

    internal string Protection(string id){
        string label="";double strongest=-1;
        var slots=snapshot.At("battlefield").Rows("slots");
        foreach(var rule in snapshot.At("encounterMechanic").Rows("protectionRules")){
            if(!rule.Str("protectedParticipantId").Equals(id,StringComparison.OrdinalIgnoreCase)||
                rule.At("protectorSlotKeys") is not JsonArray keys)continue;
            int living=keys.Count(key=>ById(slots.FirstOrDefault(s=>s.Str("slotKey").Equals(key?.ToString(),
                StringComparison.OrdinalIgnoreCase)).Str("participantId")) is {} guard&&CombatApi.Living(guard));
            if(living==0)continue;
            double reduction=Math.Clamp(Math.Min(rule.Num("maximumDamageReduction"),
                rule.Num("damageReductionPerLivingProtector")*living),0,.95);
            if(reduction<=strongest)continue;
            strongest=reduction;
            string name=rule.Str("displayName").Trim();
            if(name=="")name=rule.Str("effectKey").Replace('_',' ');
            label=$"{name.ToUpperInvariant()} \u00b7 {Math.Round(100*reduction,MidpointRounding.AwayFromZero)}% REDUCTION";
        }
        return label;
    }
    // EnemyCombatActorView appends the mechanic line to the runtime card stack.
    void BindProtection(string id,double x,double y,Func<double> cardHeight){
        var line=new TextBlock{Foreground=UiCatalog.Brush(null,"","#DAC1EF"),FontWeight=FontWeights.Bold,FontSize=7.5,
            TextAlignment=TextAlignment.Center,IsHitTestVisible=false,Background=UiCatalog.Brush(null,"","#D91A1627")};
        SharedUi.Put(stage,line,new Rect(x,y,156,11));
        actorChanges.Add(()=>{
            line.Text=warningText!=""&&warningOwner.Equals(id,StringComparison.OrdinalIgnoreCase)?warningText:Protection(id);
            line.Visibility=line.Text==""?Visibility.Collapsed:Visibility.Visible;
            SetTop(line,y+cardHeight());
        });
    }
}
