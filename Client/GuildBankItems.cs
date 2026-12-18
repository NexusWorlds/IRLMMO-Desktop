using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    FrameworkElement BankGrid(BankSession b,bool bag){
        var data=(bag?b.Bag:b.Storage)!;
        int slots=Math.Clamp((bag?data.At("grid"):data).Int("capacitySlots"),0,2000);
        var entries=data.Rows(bag?"entries":"items").Where(x=>!x.Bool("isEquipped")).ToLookup(x=>x.Int(bag?"containerSlot":"storageSlot",-1));
        var grid=new UniformGrid{Columns=4,VerticalAlignment=VerticalAlignment.Top};
        for(int i=0;i<slots;i++){
            int slot=i;var item=entries[i].FirstOrDefault();
            var tile=new Border{Height=76,CornerRadius=new CornerRadius(8),Margin=new Thickness(2),BorderThickness=new Thickness(1),
                Background=UiCatalog.Brush(null,"","#352C22"),BorderBrush=UiCatalog.Brush(null,"","#91734C")};
            grid.Children.Add(tile);
            if(item!=null){
                string name=item.Str(bag?"name":"displayName");
                var art=new Grid();
                art.Children.Add(new Image{Source=ItemArt("Inventory",item),Height=45,Margin=new Thickness(0,0,0,13)});
                art.Children.Add(new TextBlock{Text=name,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=cream,FontSize=10,Margin=new Thickness(3),TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom});
                art.Children.Add(new TextBlock{Text=item.Str("quantity"),Foreground=Brushes.White,Background=Brushes.Black,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top});
                tile.Child=art;tile.Cursor=Cursors.Hand;
                tile.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;if(!b.Busy&&BankHere(b))RenderItemDetail(data,item,b);};
                DragSource(tile,bag?"bank.bag":"bank.vault",new ItemDrag(data,item));
            }
            DropTarget<ItemDrag>(tile,bag?"bank.vault":"bank.bag",d=>!b.Busy&&BankHere(b)&&ReferenceEquals(d.Data,bag?b.Storage:b.Bag),
                d=>BankQuantity(b,d.Item,!bag,slot));
        }
        return new ScrollViewer{Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
    void ShowBankDetail(BankSession b,SharedUi ui,JsonNode item,bool deposit){
        var reason=deposit?b.Rights.Bool("canDeposit")?DepositRestriction(item):"Your guild rank cannot deposit items.":
            b.Rights.Bool("canWithdraw")?null:"Your guild rank cannot withdraw items.";
        ui.Values["item.position"]=(deposit?"Backpack":"Guild Bank")+" / Slot "+(1+item.Int(deposit?"containerSlot":"storageSlot"));
        ui.Values["item.move"]=reason==null?"Available":deposit?"Deposit restricted":"Withdrawal restricted";
        ui.Values["item.help"]=reason??(deposit?"Drag this item to the Guild Bank to deposit it.":"Drag this item to your backpack to withdraw it.");
        ui.Actions["item.close"]=()=>RenderBank(b);
        foreach(string key in new[]{"useTitle","effect","use","discardTitle","warning","discard","versionRow","definitionTitle","definitionRow","iconKeyRow"})ui.Hidden.Add(key);
        ShowSharedPanel("Guild",ui,"detailFrame","Inventory");
    }
    void BankQuantity(BankSession b,JsonNode item,bool deposit,int? destination){
        if(!BankHere(b)||b.Busy||b.Tab!="items"||b.Bag==null||b.Storage==null)return;
        var data=b.Storage;
        var ui=BankUi(b,"Item transfer",item.Str(deposit?"name":"displayName"));
        var amount=new TextBox{Text="1",MaxLength=9,VerticalContentAlignment=VerticalAlignment.Center};
        ui.Values["guild.range"]=$"Quantity   1 to {item.Int("quantity")}";ui.Controls["guild.quantity"]=amount;ui.Values["guild.quantity"]="Quantity";
        ui.Values["guild.back"]="Back";ui.Actions["guild.back"]=()=>RenderBank(b);
        bool allowed=b.Rights.Bool(deposit?"canDeposit":"canWithdraw")&&(!deposit||DepositRestriction(item)==null);
        if(!allowed){RenderItemDetail(deposit?b.Bag:data,item,b);return;}
        ui.Values["guild.status"]=preview?"Local preview. Transfers are disabled.":item.Str("description");
        EnableAction(ui,"guild.moveItem",deposit?"Confirm deposit":"Confirm withdrawal",!preview,()=>{
            if(!BankHere(b)||b.Busy||b.Storage!=data)return;
            try{
                int.TryParse(amount.Text,out var quantity);
                var request=BankItemRequest(b.View.Local.Id,item,deposit,quantity,destination,data,b.Bag!);
                _=LoadBank(b,"items",request);
            }catch(InvalidOperationException ex){ShowInteractionNotice(ex.Message);}
        });
        ShowSharedPanel("Guild",ui);amount.Focus();amount.SelectAll();
    }
    void BankAccess(BankSession b,JsonNode rules){
        if(!BankHere(b)||!b.Rights.Bool("canManage"))return;
        var ui=BankUi(b,"Bank access","Item permissions");
        ui.Values["guild.permissionHelp"]="Choose the lowest rank for each action. Manage gold withdrawals on the Gold tab.";
        ui.Values["guild.back"]="Cancel";ui.Actions["guild.back"]=()=>_=LoadBank(b,"items");
        foreach(var key in new[]{"view","deposit","withdraw"}){
            var label=EquipmentRequirements.Humanize(key);
            EnableAction(ui,"guild."+key+"Items",label+"   /   "+rankLabels[Array.IndexOf(rankKeys,rules.Str(key))],true,()=>{
                var ranks=BankUi(b,"Bank rank",label+" items");
                ranks.Values["guild.rankHelp"]="Choose the lowest rank allowed.";
                ranks.Values["guild.back"]="Back";ranks.Actions["guild.back"]=()=>BankAccess(b,rules);
                for(int i=0;i<3;i++){
                    int index=i;
                    if(rankKeys[i]==rules.Str(key))ranks.Selected.Add("guild.rank."+i);
                    EnableAction(ranks,"guild.rank."+i,rankLabels[i],key=="view"||i>=Array.IndexOf(rankKeys,rules.Str("view")),()=>{
                        rules[key]=rankKeys[index];
                        foreach(var child in new[]{"deposit","withdraw"})
                            if(Array.IndexOf(rankKeys,rules.Str(child))<Array.IndexOf(rankKeys,rules.Str("view")))rules[child]=rules.Str("view");
                        BankAccess(b,rules);
                    });
                }
                ShowSharedPanel("Guild",ranks);
            });
        }
        EnableAction(ui,"guild.saveRules","Save permissions",ValidRanks(rules),()=>_=LoadBank(b,"items",new(HttpMethod.Put,b.Path+"/access",rules.DeepClone())));
        ShowSharedPanel("Guild",ui);
    }
}
