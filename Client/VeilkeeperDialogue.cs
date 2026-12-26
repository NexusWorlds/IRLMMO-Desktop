using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private void CloseLantern(){
        if(lanternDialog!=null)root.Children.Remove(lanternDialog);
        lanternDialog=null;
    }
    private async Task LanternAsync(string id,string action){
        if(preview||worldLifetime==null||map?.Spectral!=true||recovery.Busy)return;
        if(map.FindActor("veilkeeper",id) is not {} actor||!ActorRadialMenu.Actions(actor,map.Position).Any(a=>a.Id=="talk"&&a.Enabled)){
            ShowInteractionNotice("Move closer to the Veilkeeper.");return;
        }
        var r=recovery;var ct=worldLifetime.Token;r.Busy=true;r.Revision++;CloseLantern();
        try{
            var result=await RecoveryApi.LanternAsync(api!,id,action,ct);
            if(ct.IsCancellationRequested||recovery!=r||map?.Spectral!=true)return;
            if(result.At("status")==null){ShowInteractionNotice(result.Str("message","Speak to the Veilkeeper again."));return;}
            var quest=result.Str("status") switch{"offer"=>"quest","active"=>"quest_active","completed"=>"quest_complete",_=>"none"};
            map.Keepers=map.Keepers.Select(a=>a with{Keeper=a.Keeper! with{Quest=quest}}).ToArray();
            map.RefreshActorPositions(Environment.TickCount64);
            ShowLantern(id,result);
            if(action!="talk"){_=RefreshQuestsAsync(true);if(result.Str("status")=="claimed")_=RefreshAfterRewardAsync(worldGeneration,ct);}
        }catch(OperationCanceledException){}
        catch(Exception ex){if(r==recovery)ShowInteractionNotice(ex.Message);}
        finally{r.Busy=false;r.NextRead=r.NextMarkers=0;}
    }
    private void ShowLantern(string id,JsonNode data){
        CloseLantern();held.Clear();
        const string file="WorldPrompts.editor.json";
        var layout=catalog.Node(file,"lanternPrompt")!.DeepClone();
        var nodes=layout.Rows("children").ToDictionary(n=>n.Str("id"));
        var ui=new SharedUi(catalog,file,"Phone",layout.Str("when"));
        var status=data.Str("status");
        ui.Values["ui.title"]=data.Str("title");
        ui.Values["ui.message"]="Veilkeeper\n"+data.Str("dialogue");
        var rows=new StackPanel();
        void Row(string icon,string label,string ink){
            var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
            row.Children.Add(new Image{Source=catalog.Graphic(file,icon)??catalog.Art("icon_inventory_fallback_material"),Width=32,Height=32});
            row.Children.Add(new TextBlock{Text=label,Foreground=UiCatalog.Brush(null,"",ink),FontSize=15,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(9,0,0,0),TextWrapping=TextWrapping.Wrap});
            rows.Children.Add(row);
        }
        foreach(var item in data.Rows("items")){
            var icon=item.Str("itemDefinitionId") switch{
                "graveiron_lantern_frame"=>"pack_adamantine_plate_r_82480f298b029da0","primal_leather_lantern_grip"=>"pack_leather_r_e1a3c3c4f179cd4c",
                "brocade_lantern_wick"=>"pack_rope_r_63e6b1383b15ab8e","herbal_extract_v"=>"icon_inventory_herbal_extract",
                "creature_essence"=>"pack_magicdust_blue_e9b270665f3eee4e","lantern_shard"=>"pack_crystal_t_ad1a8373515607d3",_=>"icon_inventory_fallback_material"};
            Row(icon,$"{item.Str("displayName")}   {item.Int("currentQuantity")}/{item.Int("requiredQuantity")}",item.Bool("satisfied")?"#B9ECA7":"#FFFFFF");
        }
        Row("pack_scroll_magic1_b4a46f18ea2eaeb0",status=="claimed"?"Learned Veilkeeper's Lantern":"Recipe for Veilkeeper's Lantern","#FFD78A");
        Row("pack_crystal_t_ad1a8373515607d3",$"{data.Int("quantity")} Lantern Shards"+(data.Bool("mailed")?" (sent by mail)":""),"#FFD78A");
        ui.Factories["ui.custom"]=(w,h)=>new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        ui.Values["ui.negative"]=status=="claimed"?"Farewell":"Leave";ui.Actions["ui.negative"]=CloseLantern;
        if(status is "offer" or "completed"){
            ui.Values["ui.positive"]=status=="offer"?"Accept quest":"Bind the flame";
            ui.Actions["ui.positive"]=()=>_=LanternAsync(id,status=="offer"?"accept":"turn_in");
        }else ui.Hidden.Add("lantern_positive");
        var message=nodes["lantern_message"];
        double extra=Math.Clamp(RequiredTextHeight(message,ui.Values["ui.message"],365)-message.Num("h"),0,180);
        message["h"]=message.Num("h")+extra;
        foreach(var key in new[]{"lantern_custom","lantern_negative","lantern_positive"})nodes[key]["y"]=nodes[key].Num("y")+extra;
        double added=Math.Min(120,Math.Max(0,rows.Children.Count*38-148));
        nodes["lantern_custom"]["h"]=148+added;
        foreach(var key in new[]{"lantern_negative","lantern_positive"})nodes[key]["y"]=nodes[key].Num("y")+added;
        var frame=ui.Build(layout,408,layout.Num("h")+extra+added);
        var modal=new Grid{Background=new SolidColorBrush(Color.FromArgb(110,0,0,0))};
        modal.Children.Add(new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=frame});
        root.Children.Add(modal);lanternDialog=modal;
    }
}
