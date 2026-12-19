using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class DungeonRun
    {
        const string ReleaseDoc="Finder.editor.json", ReleaseKey="DungeonRelease";
        internal FrameworkElement? ReleasePanel {get; private set;}
        JsonNode? release;
        bool confirming;
        void UpdateRelease(JsonNode? value){
            if(JsonNode.DeepEquals(release,value))return;
            release=value?.DeepClone();confirming=false;
            RenderRelease();
        }
        internal void RenderRelease(){
            if(host.hud==null)return;
            if(ReleasePanel!=null)host.hud.Children.Remove(ReleasePanel);
            ReleasePanel=null;
            string stage=release.Str("stage"), revision=release.Str("revision");
            if(stage is not ("Test" or "Pre-Release")||revision.Length==0)return;
            bool manage=release.Bool("canManage");
            var frame=host.catalog.Node(ReleaseDoc,"release_frame")!.DeepClone();
            var ui=new SharedUi(host.catalog,ReleaseDoc,"Landscape","Dungeon release");
            if(!manage){
                ui.Hidden.UnionWith(["ui.stage","ui.publish"]);
                frame["h"]=60;frame["rules"]!["Landscape"]!["h"]=60;
            }
            var box=ui.Box(frame,host.root.ActualWidth,host.root.ActualHeight)!.Value;
            var caption=frame.Rows("children").Single(n=>n.Str("binding")=="ui.summary");
            var label=SharedUi.Text(caption,confirming?"Publish for all players?":
                $"{stage.ToUpperInvariant()}  ·  {revision[..Math.Min(8,revision.Length)]}\nStaff only");
            label.Cursor=Cursors.SizeAll;
            ui.Controls["ui.summary"]=label;
            void SendStatus(string next){
                if(!Current||!manage||busy||leaving||dialogueOpen||InHarvest||fighting||host.CombatOwnsInput)return;
                Command("release",$"{revision}|{stage}|{next}");
            }
            if(manage){
                string other=stage=="Test"?"Pre-Release":"Test";
                ui.Values["ui.stage"]=confirming?"Cancel":other;
                ui.Values["ui.publish"]=confirming?"Confirm publish":"Publish";
                ui.Actions["ui.stage"]=()=>{if(confirming){confirming=false;RenderRelease();}else SendStatus(other);};
                ui.Actions["ui.publish"]=()=>{
                    if(confirming){confirming=false;RenderRelease();SendStatus("Published");}
                    else {confirming=true;RenderRelease();}
                };
            }
            var panel=ReleasePanel=ui.Build(frame,box.Width,box.Height);
            host.hud.Children.Add(panel);Panel.SetZIndex(panel,101);
            Point start=default;
            label.MouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(panel);label.CaptureMouse();e.Handled=true;};
            label.MouseMove+=(_,e)=>{
                if(!label.IsMouseCaptured)return;
                var p=e.GetPosition(host.hud);
                static double Fraction(double offset,double room)=>Math.Clamp((offset-8)/Math.Max(1,room-16),0,1);
                host.positions[ReleaseKey]=new(Fraction(p.X-start.X,host.root.ActualWidth-panel.Width),
                    Fraction(p.Y-start.Y,host.root.ActualHeight-panel.Height));
                PlaceRelease();
            };
            label.MouseLeftButtonUp+=(_,e)=>{label.ReleaseMouseCapture();e.Handled=true;};
            label.LostMouseCapture+=(_,_)=>host.layoutPreferences?.Save(host.positions);
            PlaceRelease();
        }
        internal void PlaceRelease(){
            if(ReleasePanel is not {} panel)return;
            double w=host.root.ActualWidth,h=host.root.ActualHeight;
            if(UiCatalog.Frame(host.catalog.Node(ReleaseDoc,"release_frame")!,w,h,"Landscape") is not {} b)return;
            double x=b.X,y=b.Y;
            if(host.positions.TryGetValue(ReleaseKey,out var p)){
                x=8+p.X*Math.Max(0,w-panel.Width-16);
                y=8+p.Y*Math.Max(0,h-panel.Height-16);
            }
            Canvas.SetLeft(panel,Math.Clamp(x,0,Math.Max(0,w-panel.Width)));
            Canvas.SetTop(panel,Math.Clamp(y,0,Math.Max(0,h-panel.Height)));
        }
    }
}
