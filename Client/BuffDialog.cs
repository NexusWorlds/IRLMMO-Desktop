using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    Task permissionRequest=Task.CompletedTask;
    BuffDialog? buffDialog;

    void OpenWorldBuffs(){
        if(!CanOpenGameTools||!assistantAccess.Buffs||worldLifetime==null||api==null||
            tradePrompt!=null||preview&&!api.IsOfflineFixture)return;
        buffDialog=new(this,api,MyCharacterId,api.SessionId,worldLifetime.Token);
        buffDialog.Load();
    }

    sealed class BuffDialog(MainWindow host,GameApi client,string owner,string session,CancellationToken token)
    {
        const string doc="WorldPrompts.editor.json",route="/admin/world-buffs";
        bool busy;
        int version;
        internal Task Pending {get;private set;}=Task.CompletedTask;
        bool Valid=>host.buffDialog==this&&host.api==client&&client.SessionId==session&&host.MyCharacterId==owner&&
            !token.IsCancellationRequested&&host.CanOpenGameTools&&host.assistantAccess.Buffs;
        internal void Load(WorldBuff? change=null,bool enable=false){
            if(busy||host.buffDialog!=this)return;
            if(!Valid){host.CloseTradePrompt();return;}
            Pending=Request(change,enable);
        }
        async Task Request(WorldBuff? change,bool enable){
            busy=true;
            Render(change==null?"Loading world buffs\u2026":$"Saving {change.Name}\u2026",[]);
            WorldBuff[] buffs=[];
            string message;
            try{
                var result=change==null?await client.GetAsync(route,token):
                    await client.PostAsync(route,change.Request(enable),token);
                if(result.At("buffs") is not JsonArray)throw new InvalidOperationException();
                buffs=WorldBuff.Read(result,"buffs").ToArray();
                message=buffs.Length==0?"No world buffs are available.":
                    "Changes apply to all players and stay in effect until turned off.";
            }catch(OperationCanceledException) when(token.IsCancellationRequested){return;}
            catch(Exception){
                message=change==null?"Could not load world buffs. Tap Refresh to retry.":
                    "Could not confirm the change. Tap Refresh to check the current setting.";
            }finally{busy=false;}
            if(host.buffDialog!=this)return;
            if(!Valid){host.CloseTradePrompt();return;}
            Render(message,buffs);
            if(change!=null)host.nextVitalsRead=0;
        }
        void Render(string status,WorldBuff[] buffs){
            int pass=++version;
            if(host.tradePrompt!=null){
                host.promptDismissed=null;host.CloseTradePrompt();
            }
            var frame=host.catalog.Node(doc,"ui1075")!.DeepClone();
            var ui=new SharedUi(host.catalog,doc,"Phone",frame.Str("when"));
            ui.Hidden.Add("ui.message");
            ui.Actions["ui.positive"]=()=>{if(pass==version&&host.buffDialog==this)host.CloseTradePrompt();};
            ui.Actions["ui.neutral"]=()=>{if(pass==version)Load();};
            if(busy)ui.Disabled.Add("ui.neutral");

            // Android's WorldBuffAdminDialog inserts the native rows into the custom control.
            var column=new StackPanel{Margin=new Thickness(22,6,22,6)};
            void Message(string value)=>column.Children.Add(new TextBlock{Text=value,FontSize=14,
                Foreground=UiCatalog.Brush(null,"","#D3D9DC"),Padding=new Thickness(0,5,0,5),TextWrapping=TextWrapping.Wrap});
            Message(status);
            foreach(var buff in buffs){
                var row=new DockPanel{Margin=new Thickness(0,14,0,0)};
                row.Children.Add(new Image{Width=48,Height=48,Source=host.catalog.Art(buff.Icon)});
                var check=new CheckBox{Tag=buff.Id,IsChecked=buff.Enabled,VerticalAlignment=VerticalAlignment.Center,
                    VerticalContentAlignment=VerticalAlignment.Center,Background=UiCatalog.Brush(null,"","#FFE4A4"),
                    Margin=new Thickness(8,0,0,0),Content=new TextBlock{Text=buff.Label,FontWeight=FontWeights.Bold,
                        Foreground=Brushes.White,FontSize=16,TextWrapping=TextWrapping.Wrap}};
                check.Click+=(_,_)=>{if(pass==version)Load(buff,check.IsChecked==true);};
                row.Children.Add(check);column.Children.Add(row);Message(buff.Description);
            }
            ui.Controls["ui.custom"]=new ScrollViewer{Content=column,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            // Keep editor margins, button alignment and spacing, collapsing the unused message.
            JsonNode Part(string role)=>frame.Rows("children").Single(p=>p.Str("binding")=="ui."+role);
            var body=Part("custom");
            var bounds=ui.Box(frame,PhoneW,PhoneH)!.Value;
            double width=ui.Box(body,bounds.Width,bounds.Height)!.Value.Width;
            column.Measure(new Size(width-4,double.PositiveInfinity));
            double y=Part("message").Num("y");
            double height=Math.Clamp(Math.Ceiling(column.DesiredSize.Height)+6,body.Num("h"),PhoneH-bounds.Height+body.Num("h"));
            double shift=y+height-body.Num("y")-body.Num("h");
            body["y"]=y;body["h"]=height;
            foreach(var key in new[]{"neutral","positive"})Part(key)["y"]=Part(key).Num("y")+shift;
            frame["h"]=bounds.Height+shift;
            host.ShowPrompt(ui,frame);
            host.promptDismissed=()=>{if(host.buffDialog==this)host.buffDialog=null;};
        }
    }
}
