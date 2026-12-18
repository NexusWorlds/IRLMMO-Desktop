using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // GhostRecoveryHud.kt places a right-aligned stack 12 dp below the radar.
    private void PositionRecovery(double width,double height){
        if(hud==null||DesktopHudFrame(catalog,"hud_radar",width,height) is not {} box)return;
        var stack=recovery.Stack;
        if(stack.Parent!=hud)return;
        stack.Measure(new Size(Math.Max(1,width-16),double.PositiveInfinity));
        Canvas.SetLeft(stack,Math.Max(0,width-8-stack.DesiredSize.Width));
        Canvas.SetTop(stack,box.Bottom+12);
        foreach(var (frame,id) in hudElements){
            if(id!="hud_tracker"||DesktopHudFrame(catalog,id,width,height) is not {} tracker)continue;
            double top=stack.Children.Count==0?tracker.Y:Math.Max(tracker.Y,box.Bottom+20+stack.DesiredSize.Height);
            top=Math.Max(top,finder?.StageBottom??0);
            Canvas.SetTop(frame,top);
            frame.Visibility=top+frame.Height>height-90&&stack.Children.Count>0?Visibility.Collapsed:Visibility.Visible;
        }
    }
    private void UpdateRecoveryHud(){
        if(map==null||hud==null)return;
        var r=recovery;var now=r.Clock.Now;
        bool ghost=map.Spectral;
        map.Protected=!ghost&&r.Grace>now;
        var stack=r.Stack;
        var revival=r.Revival;
        var incoming=revival.At("incomingOffer");
        var offer=incoming??revival.At("outgoingOffer");
        var pending=offer.Str("status")=="pending";
        var deadline=Veilkeeper.Date(offer,pending?"expiresAt":"channelEndsAt");
        long left=Math.Max(0,(deadline?.ToUnixTimeSeconds()??0)-now.ToUnixTimeSeconds());
        var nearest=map.Keepers.Select(a=>map.Position.Distance(a.Point)).DefaultIfEmpty(double.PositiveInfinity).Min();
        var distance=double.IsFinite(nearest)?(nearest<1000?$" · {(int)nearest} m away":$" · {nearest/1000:0.0} km away"):"";
        var banner=ghost?$"✦ GHOST · SEEK A VEILKEEPER{distance} ✦":map.Protected?$"✦ VEIL GRACE · {r.Grace!.Value.ToUnixTimeSeconds()-now.ToUnixTimeSeconds()}s · COMBAT PROTECTED ✦":"";
        bool canCall=Veilkeeper.CanCall(r.Keepers,now);
        var call=r.Action=="call"?"CALLING THE VEIL…":!canCall&&Veilkeeper.Date(r.Keepers,"callAvailableAt") is {} at?
            "CALL AVAILABLE IN "+Veilkeeper.Remaining(now,at):"CALL THE VEILKEEPER";
        int count=revival.Int("lanternShardQuantity");
        var shard=r.Action=="self"?"LANTERN SHARD…":revival.Bool("canSelfRevive")?$"LANTERN SHARD ×{count} · RETURN NOW":
            revival.Bool("selfRevivalUsedForCurrentGhost")?$"LANTERN SHARD ×{count} · USED THIS GHOST":
            count==0?"NO LANTERN SHARDS · VEILKEEPER IS FREE":$"LANTERN SHARD ×{count}";
        var key=$"{banner}|{call}|{canCall}|{map.Keepers.Any(k=>k.Keeper!.Fallback)}|{shard}|{r.Busy}|{offer}|{left}";
        if(key==r.Layout||stack.IsMouseCaptureWithin)return;
        r.Layout=key;stack.Children.Clear();
        UpdateRevivalNotice(incoming,left);
        void Row(string text,string fill,string stroke,string ink,Action? click=null,bool enabled=true,double dim=.58,bool header=false){
            var style=new JsonObject{["fill"]=fill,["stroke"]=stroke,["ink"]=ink,["radius"]=header?14:12,["line"]=2,["bold"]=true,["font"]=header?14:12};
            var content=SharedUi.Text(style,text);content.ToolTip=null;content.Margin=header?new Thickness(14,8,14,8):new Thickness(12,7,12,7);
            var button=new Button{Content=content,IsEnabled=enabled,IsHitTestVisible=click!=null,Focusable=click!=null,HorizontalAlignment=HorizontalAlignment.Right,Opacity=enabled?1:dim};
            SharedUi.StyleButton(button,style,false);
            System.Windows.Automation.AutomationProperties.SetName(button,text);
            if(click!=null)button.Click+=(_,_)=>click();
            if(stack.Children.Count>0)button.Margin=new Thickness(0,6,0,0);
            stack.Children.Add(button);
        }
        if(banner!="")Row(banner,"#E82F224F","#B39BEF","#EBE4FF",header:true);
        if(ghost){
            if(!map.Keepers.Any(a=>a.Keeper!.Fallback))
                Row(call,"#EB493269","#E8CA77","#FFF0BC",()=>_=RecoveryActionAsync("call"),canCall&&!r.Busy,.62);
            Row(shard,"#EE2A425B","#88DAFF","#E5F4FF",()=>_=RecoveryActionAsync("self"),revival.Bool("canSelfRevive")&&!r.Busy);
        }
        if(offer!=null&&offer.Str("offerId").Length>0&&(incoming==null||!pending)){
            var line=incoming!=null?
                $"{offer.Str("reviverDisplayName")} · REVIVAL CHANNEL · {left}s · STAY NEAR":
                (pending?"WAITING FOR ":"REVIVING ")+offer.Str("targetDisplayName").ToUpperInvariant()+$" · {left}s"+(pending?"":" · STAY NEAR");
            Row(line,"#F2222A44","#97CEFF","#FFFFFF");
            var verb=incoming!=null?"decline":"cancel";
            Row(pending?"CANCEL OFFER":"CANCEL","#F55B303E","#FF9EAE","#FFE0E0",
                ()=>_=RecoveryActionAsync(verb,offer.Str("offerId")),!r.Busy&&offer.Bool(incoming!=null?"canDecline":"canCancel"));
        }
        PositionRecovery(root.ActualWidth,root.ActualHeight);
    }
}
