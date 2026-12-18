using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    readonly HashSet<string> announcedHolds=new(StringComparer.OrdinalIgnoreCase);
    static readonly Brush HoldTint=new SolidColorBrush(Color.FromRgb(211,153,255));
    string holdTarget="";
    bool holding;
    long bannerUntil;
    bool bannerIsWarning;
    FrameworkElement? banner;
    TextBlock? bannerText;
    internal string HoldTargetId=>holdTarget;
    internal string VisibleMechanic=>banner?.Visibility==Visibility.Visible?bannerText?.Text??"":"";

    void SyncHoldWindow(DateTimeOffset now){
        var (wave,end)=CombatClassPolicy.HoldWindow(snapshot,now);
        holding=wave!=null;
        holdTarget=CombatClassPolicy.HoldTarget(snapshot,wave);
        if(wave==null){
            if(bannerIsWarning)bannerUntil=0;
            return;
        }
        var info=wave.At("presentation");
        var profile=Data.At("mechanics").At(info.Str("presentationProfileKey"));
        var title=info.Str("activeLabel","HOLD YOUR ATTACKS").ToUpperInvariant();
        var hint=info.Str("instructionText","Do not attack the marked target until the window ends.");
        headerCast=new(wave,"",title,hint,profile.Str("icon","ability_necromancer_command_undead_violet"),
            HoldTint,false,end,wave.Int("telegraphDelayMilliseconds"));
        if(announcedHolds.Add(wave.Str("waveKey",wave.Str("telegraphStartedAt"))))
            AnnounceMechanic(wave.Str("telegraphText",title),Math.Min(end,castNow+1000),true);
    }

    internal string HoldTime()=>holding&&headerCast!.Action.At("presentation").Bool("showCountdown",true)
        ?((headerCast.End-castNow)/1000d).ToString("F1",System.Globalization.CultureInfo.InvariantCulture):"";

    void AnnounceMechanic(string text,long until,bool warning){
        if(banner==null){
            var ui=Ui("Boss");var node=Node("mechanic");
            var box=ui.Box(node,stage.Width,stage.Height)!.Value;
            ui.Factories["mechanic"]=(w,h)=>bannerText=SharedUi.Text(node,"");
            banner=ui.Build(node,box.Width,box.Height);
            box.Offset(Canvas.GetLeft(stage),Canvas.GetTop(stage));
            SharedUi.Put(this,banner,box);Panel.SetZIndex(banner,6);banner.IsHitTestVisible=false;
        }
        var label=bannerText!;
        label.Text=text;label.TextWrapping=TextWrapping.Wrap;label.TextAlignment=TextAlignment.Center;
        label.FontSize=Node("mechanic").Num("font",30);
        // Fit server-localized lines inside the authored stage rectangle.
        while(label.FontSize>10){
            label.Measure(new Size(banner.Width-12,double.PositiveInfinity));
            if(label.DesiredSize.Height<=banner.Height-4)break;
            label.FontSize--;
        }
        label.ToolTip=text;
        bannerUntil=until;bannerIsWarning=warning;
    }

    void UpdateMechanicBanner(){
        if(banner==null)return;
        if(CombatApi.Terminal(snapshot)||snapshot.At("defeatRelease").Bool("isPending"))bannerUntil=0;
        banner.Visibility=castNow<bannerUntil?Visibility.Visible:Visibility.Collapsed;
    }

    void ResolveHold(bool violated,JsonNode? actor,JsonNode? target,JsonNode? payload){
        if(violated&&actor.Str("team")=="enemies")
            reactions[actor.Str("participantId")]=("attack",Environment.TickCount64+sprites.BattleDuration(actor.Str("visualAssetKey"),"attack"));
        var text=payload.Str("presentationText").Trim();if(text=="")return;
        var wave=snapshot.At("encounterMechanic").Rows("reinforcementWaves").FirstOrDefault(w=>
            w.Str("waveKey").Equals(payload.Str("waveKey"),StringComparison.OrdinalIgnoreCase));
        var profile=Data.At("mechanics").At(payload.Str("presentationProfileKey",wave.At("presentation").Str("presentationProfileKey")));
        var anchor=actor??target??ById(wave.Str("triggerParticipantId"));
        if(profile.At("trigger") is {} spec&&anchors.TryGetValue(anchor.Str("participantId"),out var at))
            feedback.Show(spec.Str("key"),at,false,spec.Str("tint"));
        feedback.Float(text,violated?"FF7575":"92E891",false,anchor,icon:catalog.AbilityGraphic(profile.Str("icon"),""));
        AnnounceMechanic(text,castNow+1000,false);
    }

    void BindHoldMark(string id,double center,double bottom){
        var mark=new HoldMark{IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        System.Windows.Automation.AutomationProperties.SetName(mark,"Do not attack this target");
        SharedUi.Put(stage,mark,new Rect(center-69,bottom-168,138,138));
        Panel.SetZIndex(mark,3);
        actorChanges.Add(()=>mark.Visibility=holding&&id.Equals(holdTarget,StringComparison.OrdinalIgnoreCase)&&
            ById(id) is {} actor&&CombatApi.Living(actor)?Visibility.Visible:Visibility.Collapsed);
    }

    // EnemyCombatActorView draws the outline, circle and slash in actor space.
    sealed class HoldMark:FrameworkElement
    {
        protected override void OnRender(DrawingContext dc){
            var center=new Point(ActualWidth/2,ActualHeight/2);
            var radius=Math.Min(ActualWidth,ActualHeight)*.43;
            var delta=new Vector(radius*.72,radius*.72);
            void Draw(Color color,double width){
                var pen=new Pen(new SolidColorBrush(color),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                dc.DrawEllipse(null,pen,center,radius,radius);
                dc.DrawLine(pen,center-delta,center+delta);
            }
            Draw(Color.FromArgb(225,20,8,8),8);
            Draw(Color.FromRgb(245,76,76),4);
        }
    }
}
