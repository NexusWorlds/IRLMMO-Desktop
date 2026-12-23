using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class FinderSession
    {
        const string PositionKey="DungeonQueue";
        FrameworkElement? panel,leave;
        TextBlock? summary;
        bool dragging;
        string queueMode="";
        internal static string Summary(JsonNode q,DateTimeOffset now){
            var elapsed=DateTimeOffset.TryParse(q.Str("queuedAt"),out var joined)?Math.Max(0,(long)(now-joined).TotalSeconds):0;
            var clock=elapsed<3600?$"{elapsed/60}:{elapsed%60:00}":$"{elapsed/3600}:{elapsed/60%60:00}:{elapsed%60:00}";
            if(q.At("offer") is {} offer)
                return $"{offer.Str("dungeon")}\nIn progress • {offer.Int("players")}/{offer.Int("maximum")}\n{offer.Str("progress")}"+
                    (offer.Bool("accepted")?"\nWaiting for party":"");
            var reason=q.Str("waitingReason");
            var type=q.Str("dungeonType");
            var check=ReadCheck(q);
            bool start=q.Bool("canStart")&&Complete(check);
            if(string.IsNullOrWhiteSpace(reason)&&!start&&Complete(check)&&q.Int("partySize",1)>=q.Int("maximum",5))
                reason="Waiting for dungeon entry";
            return $"{q.Str("dungeon","Random Dungeon")}\n{(type==""?"":type+"\n")}{q.Int("partySize",1)}/{q.Int("maximum",5)} in your party  ·  {clock}"+
                (check==null?"":"\n"+Progress(check))+(string.IsNullOrWhiteSpace(reason)||reason=="null"?"":"\n"+reason)+(start?"\n"+q.Str("startSummary"):"");
        }
        void EnableLeave(bool enabled){if(leave!=null)leave.IsEnabled=enabled;}
        internal void ClearQueue(){
            if(panel!=null)host.hud!.Children.Remove(panel);
            panel=leave=null;summary=null;dragging=false;
        }
        void ShowQueue(){
            if(queue==null){ClearQueue();return;}
            if(dragging)return;
            var text=Summary(queue,DateTimeOffset.UtcNow)+(stale?"\nReconnecting…":"");
            var offer=queue.At("offer");
            var check=Check;
            bool member=check!=null&&!check.Bool("leader");
            bool canStart=offer==null&&queue.Bool("canStart")&&Complete(check), accept=offer!=null&&!offer.Bool("accepted");
            var mode=$"{canStart}:{accept}:{offer!=null}:{member}:{NeedsReply(check)}:{check!=null}";
            if(summary?.Text==text&&queueMode==mode)return;
            var frame=host.catalog.Node(Doc,"ui440")!.DeepClone();
            var ui=new SharedUi(host.catalog,Doc,"Landscape",frame.Str("when"));
            var box=ui.Box(frame,host.root.ActualWidth,host.root.ActualHeight)!.Value;
            var caption=frame.Rows("children").Single(n=>n.Str("binding")=="ui.summary");
            var action=frame.Rows("children").Single(n=>n.Str("binding")=="ui.leave");
            var area=ui.Box(caption,box.Width,box.Height)!.Value;
            var label=SharedUi.Text(caption,text);
            label.Measure(new Size(area.Width,double.PositiveInfinity));
            double extra=Math.Max(0,Math.Ceiling(label.DesiredSize.Height)-area.Height);
            var shift=extra;
            void Toggle(string key,string title,string command,bool show){
                var node=frame.Rows("children").Single(n=>n.Str("binding")=="ui."+key);
                if(!show){ui.Hidden.Add("ui."+key);shift-=node.Num("h")+6;return;}
                node["y"]=node.Num("y")+shift;
                ui.Values["ui."+key]=title;ui.Actions["ui."+key]=()=>{if(command=="review")Review();else Change(command);};
            }
            Toggle("startRun",canStart?"Start now":"Change role",canStart?"start":"review",canStart||check.Bool("leader"));
            Toggle("acceptRun","Join run","accept",accept);
            Toggle("declineRun","Decline","decline",offer!=null);
            if(summary!=null&&queueMode==mode&&panel?.Height==box.Height+shift){summary.Text=text;summary.ToolTip=null;return;}
            ClearQueue();
            queueMode=mode;summary=label;label.ToolTip=null;
            caption["h"]=area.Height+extra;action["y"]=action.Num("y")+shift;
            ui.Controls["ui.summary"]=label;
            ui.Values["ui.leave"]=member?(NeedsReply(check)?"Choose role":"Change role"):"Leave Queue";
            ui.Actions["ui.leave"]=()=>{if(member)Review();else Change("leave");};
            frame["h"]=box.Height+shift;
            if(frame["rules"]?["Landscape"] is {} sizing)sizing["h"]=box.Height+shift;
            panel=ui.Build(frame,box.Width,box.Height+shift);
            leave=ui.Elements[action.Str("id")];EnableLeave(!changing);
            host.hud!.Children.Add(panel);Panel.SetZIndex(panel,101);
            var handle=ui.Elements[caption.Str("id")];
            handle.Cursor=Cursors.SizeAll;
            Point start=default;
            handle.MouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(panel);dragging=handle.CaptureMouse();e.Handled=true;};
            handle.MouseMove+=(_,e)=>{
                if(!dragging||panel==null)return;
                var p=e.GetPosition(host.hud);
                static double Fraction(double position,double room)=>Math.Clamp((position-8)/Math.Max(1,room-16),0,1);
                host.positions[PositionKey]=new(Fraction(p.X-start.X,host.root.ActualWidth-panel.Width),Fraction(p.Y-start.Y,host.root.ActualHeight-panel.Height));
                PlaceQueue();
            };
            handle.MouseLeftButtonUp+=(_,e)=>{handle.ReleaseMouseCapture();e.Handled=true;};
            handle.LostMouseCapture+=(_,_)=>{dragging=false;host.layoutPreferences?.Save(host.positions);};
            PlaceQueue();
        }
        internal void PlaceQueue(){
            if(panel==null)return;
            double w=host.root.ActualWidth,h=host.root.ActualHeight;
            if(UiCatalog.Frame(host.catalog.Node(Doc,"ui440")!,w,h,"Landscape") is not {} box)return;
            double x=box.X,y=box.Y;
            // Keep the editor's top-right anchor clear of the wider desktop radar and tracker.
            if(host.indoor==null&&DesktopHudFrame(host.catalog,"hud_radar",w,h) is {} radar&&x+panel.Width>radar.Left)
                x=radar.Left-panel.Width-8;
            if(DesktopHudFrame(host.catalog,"hud_tracker",w,h) is {} tracker &&
                new Rect(x,y,panel.Width,panel.Height).IntersectsWith(tracker))
                x=tracker.Left-panel.Width-8;
            if(host.positions.TryGetValue(PositionKey,out var p)){
                x=8+Math.Clamp(p.X,0,1)*Math.Max(0,w-panel.Width-16);
                y=8+Math.Clamp(p.Y,0,1)*Math.Max(0,h-panel.Height-16);
            }
            Canvas.SetLeft(panel,Math.Clamp(x,0,Math.Max(0,w-panel.Width)));
            Canvas.SetTop(panel,Math.Clamp(y,0,Math.Max(0,h-panel.Height)));
        }
    }
}
