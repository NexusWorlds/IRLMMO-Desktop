using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private void CloseRevivalNotice(){
        if(recovery.Notice!=null)root.Children.Remove(recovery.Notice);
        recovery.Notice=null;recovery.Countdown=null;recovery.NoticeKey="";
    }

    // GameplayNotificationPopupHost uses the dual-action REVIVAL sheet until
    // accepted, declined or expired. During the channel only the HUD remains.
    private void UpdateRevivalNotice(JsonNode? incoming,long seconds){
        var r=recovery;
        var id=incoming.Str("offerId");
        var expiry=Veilkeeper.Date(incoming,"expiresAt");
        if(incoming==null||id.Length==0||incoming.Str("status")!="pending"||expiry!=null&&seconds<=0){
            if(r.Notice!=null&&expiry!=null&&seconds<=0)r.NextRead=0;
            CloseRevivalNotice();return;
        }
        var key=$"{id}|{r.Busy}|{incoming.Bool("canAccept")}|{incoming.Bool("canDecline")}";
        if(key!=r.NoticeKey){
            CloseRevivalNotice();
            const string doc="Notices.editor.json";
            var node=catalog.Node(doc,"ui485")!;
            var ui=new SharedUi(catalog,doc,"Phone",node.Str("when"));
            bool magic=incoming.Str("method").Equals("class_ability",StringComparison.OrdinalIgnoreCase);
            ui.Hidden.UnionWith(["ui.icon","ui.dismiss"]);
            ui.Values["ui.eyebrow"]=magic?incoming.Str("classAbilityDisplayName","Class revival").ToUpperInvariant():"LANTERN REVIVAL";
            ui.Values["ui.title"]=incoming.Str("reviverDisplayName");
            ui.Values["ui.message"]=magic?
                $"Offers {incoming.Str("classAbilityDisplayName","revival magic")} as {incoming.Str("classDisplayName",incoming.Str("classId","Class"))} support. Stay nearby while the channel completes.":
                "Offers to return you to life. Stay nearby while the revival completes.";
            var timer=SharedUi.Text(catalog.Node(doc,"ui481Body")!,"");
            timer.ToolTip=null;r.Countdown=timer;ui.Controls["ui.timer"]=timer;
            void ActionButton(string binding,string verb){
                ui.Values[binding]=r.Busy?"WORKING.":verb.ToUpperInvariant();
                ui.Actions[binding]=()=>_ = RecoveryActionAsync(verb,id);
            }
            ActionButton("ui.primary","accept");
            ActionButton("ui.secondary","decline");
            var frame=ui.Build(node,node.Num("maxW",346),node.Num("h",316));
            ui.Elements["ui482Body"].IsEnabled=!r.Busy&&incoming.Bool("canAccept");
            ui.Elements["ui483Body"].IsEnabled=!r.Busy&&incoming.Bool("canDecline");
            frame.VerticalAlignment=VerticalAlignment.Top;frame.HorizontalAlignment=HorizontalAlignment.Center;
            frame.Margin=new Thickness(0,node.Num("y",92),0,0);
            r.NoticeKey=key;r.Notice=frame;root.Children.Add(frame);Panel.SetZIndex(frame,1900);
        }
        r.Countdown!.Text=expiry!=null?$"{seconds}s REMAINING":"";
    }
}
