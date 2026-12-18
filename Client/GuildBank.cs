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
    static readonly string[] rankKeys=["member","officer","owner"],rankLabels=["All members","Officers and leader","Leader only"];
    static bool ValidRanks(JsonNode? rules){
        int view=Array.IndexOf(rankKeys,rules.Str("view"));
        return view>=0&&rules.Long("revision")>=0&&Array.IndexOf(rankKeys,rules.Str("deposit"))>=view&&Array.IndexOf(rankKeys,rules.Str("withdraw"))>=view;
    }
    static bool ValidGold(JsonNode? balance,string action,long amount){
        var total=balance.Long("gold");var mine=balance.Long("personalGold");
        if(total<0||mine<0||balance.Long("revision")<0)return false;
        return action switch{
            "donate"=>amount>0&&amount<=mine&&amount<=long.MaxValue-total,
            "withdraw"=>amount>0&&balance.Bool("canWithdraw")&&amount<=total&&amount<=long.MaxValue-mine,
            "expand"=>balance.Bool("isLeader")&&amount>0&&amount<=total&&amount==balance.Long("nextCost")&&balance.Long("capacitySlots")+4<=balance.Long("maxSlots"),
            "enable_officers" or "disable_officers"=>balance.Bool("isLeader")&&amount==0,
            _=>false
        };
    }

    static string? DepositRestriction(JsonNode item){
        static string Key(string raw)=>raw.Trim().ToLowerInvariant().Replace('-','_').Replace(' ','_');
        static bool Bound(string key)=>key is "bound" or "character_bound" or "soulbound" or "soul_bound";
        if(item.Bool("isEquipped"))return "Unequip this item first.";
        if(item.Int("reservedQuantity")>0||item.Bool("isMoveLocked"))return "This item is reserved by another action.";
        var category=Key(item.Str("category"));var type=Key(item.Str("itemType"));
        if(category is "quest" or "quest_items"||type=="quest")return "Quest items cannot be stored.";
        var rule=Key(item.Str("bindingRule"));var status=Key(item.Str("bindingStatus"));
        bool shared=rule=="bind_on_equip"&&status=="bound"&&item.Int("stackLimit")==1&&
            !string.IsNullOrWhiteSpace(item.Str("equipmentSlotType"))&&type!="companion"&&category!="companions";
        return !shared&&(Bound(rule)||Bound(status))?"Character-bound items cannot be shared.":null;
    }
    static GameplayRequest BankItemRequest(string instance,JsonNode item,bool deposit,int count,int? destination,JsonNode storage,JsonNode bag,bool guild=true){
        var id=item.Str(deposit?"inventoryItemId":"storageItemId");
        if(id==""||count<=0||count>item.Int("quantity")||item.Long("rowVersion")<1||storage.Str("instanceId")!=instance||
           storage.Long("contentRevision")<0||bag.At("grid").Long("contentRevision")<0||
           guild&&deposit&&DepositRestriction(item)!=null)
            throw new InvalidOperationException("Check the item and quantity, then refresh storage.");
        return new(HttpMethod.Post,"/api/game/home/storage/"+(deposit?"deposit":"withdraw"),new{
            instanceId=instance,clientActionId=Guid.NewGuid(),itemId=id,quantity=count,preferredDestinationSlot=destination,
            expectedSourceRowVersion=item.Long("rowVersion"),expectedStorageContentRevision=storage.Long("contentRevision"),
            expectedInventoryContentRevision=bag.At("grid").Long("contentRevision")},"transfer");
    }
    sealed class BankSession(IndoorView view,JsonNode service,Border frame,CancellationToken token){
        internal readonly IndoorView View=view;
        internal readonly JsonNode Service=service;
        internal readonly Border Frame=frame;
        internal readonly CancellationToken Token=token;
        internal string Path=>"/api/game/home/guild/"+Enc(View.Local.Id);
        internal JsonNode? Rights,Storage,Bag,Balance,Log;
        internal string Tab="",Note="";
        internal bool Busy;
        internal List<long> Cursors=[];
        internal GameplayRequest? Uncertain;
    }
    BankSession? bank;
    bool BankHere(BankSession b)=>!b.Token.IsCancellationRequested&&bank==b&&indoor==b.View&&b.View.Local.Zone=="treasury"&&
        b.View.CanReach(b.Service)&&panels.GetValueOrDefault("Guild")==b.Frame&&guildScene=="Guild Bank";
    async Task OpenBank(IndoorView view,JsonNode service){
        if(worldLifetime==null||view!=indoor||!view.Hall||view.Local.Zone!="treasury"||!view.CanReach(service)||service.Str("serviceType")!="shared_storage"||guildBusy)return;
        if(bank is {} existing&&BankHere(existing)){BringFront(existing.Frame);return;}
        if(!panels.ContainsKey("Guild"))OpenPanel("Guild");
        var frame=panels["Guild"];BringFront(frame);held.Clear();guildScene="Guild Bank";
        bank=new(view,service,frame,worldLifetime.Token);
        await LoadBank(bank,"");
    }
    async Task LoadBank(BankSession b,string tab,GameplayRequest? write=null){
        if(!BankHere(b)||b.Busy)return;
        b.Busy=true;b.Note=write==null?"Checking Guild Bank...":"Updating Guild Bank...";
        try{
            if(!preview){
                var loading=GuildUi("Guild Bank","Guild Bank");loading.Values["guild.subtitle"]=b.Note;
                ShowSharedPanel("Guild",loading);
            }
            if(preview){PreviewBank(b);b.Tab=tab==""?"items":tab;b.Note="Local preview. Transfers are disabled.";return;}
            if(write!=null){
                var reply=await api!.SendAsync(write.Method,write.Path,write.Body,ct:b.Token);
                if(write.ResultEnvelope!=null&&!(reply.At(write.ResultEnvelope)??reply).Bool("success"))
                    throw new InvalidOperationException(reply.At(write.ResultEnvelope).Str("message","Bank operation declined."));
                b.Uncertain=null;
                if(!BankHere(b))return;
                _=RefreshGoldAsync(true);
            }
            b.Rights=null;b.Balance=b.Storage=b.Bag=b.Log=null;
            var rights=await api!.GetAsync(b.Path+"/access",b.Token);
            if(!BankHere(b))return;
            if(!ValidRanks(rights.At("rules")))throw new InvalidOperationException("Invalid Guild Bank permissions.");
            b.Rights=rights;
            if(tab==""||tab=="items"&&!rights.Bool("canView")||tab is "log" or "access"&&!rights.Bool("canManage"))
                tab=rights.Bool("canView")?"items":"gold";
            b.Tab=tab;
            if(tab=="items"){
                var data=await api.GetAsync("/api/game/home/storage?instanceId="+Enc(b.View.Local.Id),b.Token);
                var vault=data.At("storage");
                if(vault.Str("instanceId")!=b.View.Local.Id)throw new InvalidOperationException("Guild Bank session changed.");
                var backpack=await api.GetAsync(GameplayPath("Inventory"),b.Token);
                if(!BankHere(b))return;
                b.Storage=vault;b.Bag=backpack;
                if(panels.ContainsKey("Inventory")){panelData["Inventory"]=backpack;RenderInventory(backpack);}
            }else if(tab=="log"){
                b.Log=await api.GetAsync(b.Path+"/vault/log"+(b.Cursors.Count>0?"?beforeId="+b.Cursors.Last():""),b.Token);
            }else if(tab!="access")b.Balance=await api.GetAsync(b.Path+"/vault",b.Token);
            b.Note=write==null?"":"Guild Bank updated.";
        }catch(Exception ex){
            if(!BankHere(b))return;
            b.Note=ex.Message;
            if(write!=null){
                if(write.Path.EndsWith("/vault"))b.Uncertain=ex is HttpRequestException or TaskCanceledException?write:null;
                b.Balance=b.Storage=b.Bag=null;b.Note="Check the latest bank state before trying again. "+ex.Message;
            }
        }finally{
            b.Busy=false;if(BankHere(b))RenderBank(b);
        }
    }
    SharedUi BankUi(BankSession b,string scene,string title){
        var ui=GuildUi(scene,"Guild Bank");
        ui.Values["guild.subtitle"]=title;ui.Values["guild.status"]=b.Note;
        if(scene is "Bank access" or "Item transfer" or "Bank rank")return ui;
        ui.Hidden.Remove("bankTabs");
        foreach(var (key,label,allowed) in new[]{("items","Items",b.Rights.Bool("canView")),("gold","Gold",true),("donors","Top 10",true),
            ("log","Log",b.Rights.Bool("canManage")),("manageAccess","Access",b.Rights.Bool("canManage"))}){
            if(!allowed){ui.Hidden.Add(key);continue;}
            if(b.Tab==key)ui.Selected.Add("guild."+key);
            EnableAction(ui,"guild."+key,label,true,()=>{b.Cursors.Clear();_=LoadBank(b,key=="manageAccess"?"access":key);});
        }
        return ui;
    }
    void RenderBank(BankSession b){
        if(!BankHere(b))return;
        if(b.Rights==null){ShowInteractionNotice(b.Note);ClosePanel("Guild");return;}
        if(b.Tab=="access"){BankAccess(b,b.Rights.At("rules")!.DeepClone());return;}
        var tab=b.Tab;
        var ui=BankUi(b,"Bank "+tab,tab=="items"?"Click for details or drag between grids":tab=="donors"?"Top 10 donors":tab=="log"?"Guild Bank activity":"Treasury");
        void Field(string key,string text)=>ui.Values["guild."+key]=text;
        void ButtonFor(string key,string label,Action action,bool show=true){
            if(!show)ui.Hidden.Add(key);else EnableAction(ui,"guild."+key,label,true,()=>{if(BankHere(b)&&!b.Busy&&tab==b.Tab)action();});
        }
        if(tab=="items"){
            ui.Hidden.Add("guild.back"); // the grids fill the footer, keep the shared title-bar X
            Field("vaultTitle",$"Guild Bank   {b.Storage.Int("occupiedSlots")} / {b.Storage.Int("capacitySlots")}");
            var grid=b.Bag.At("grid");Field("bagTitle",$"Character Backpack   {grid.Int("occupiedSlots")} / {grid.Int("capacitySlots")}");
            ButtonFor("sort","Sort",()=>_=LoadBank(b,"items",new(HttpMethod.Post,"/api/game/home/storage/organize",
                new{instanceId=b.View.Local.Id,clientActionId=Guid.NewGuid(),expectedContentRevision=b.Storage.Long("contentRevision"),expectedLayoutRevision=b.Storage.Long("layoutRevision")},"organize")),
                b.Rights.Bool("canManage")&&b.Storage.Long("layoutRevision")>=0&&b.Storage.Long("contentRevision")>=0);
            if(b.Storage!=null&&b.Bag!=null){
                ui.Factories["guild.vaultGrid"]=(w,h)=>BankGrid(b,false);
                ui.Factories["guild.bagGrid"]=(w,h)=>BankGrid(b,true);
            }
        }else if(tab=="log"){
            var rows=b.Log.Rows("entries").ToList();
            Field("logNote",rows.Count==0?"No bank activity.":"Latest transactions first");
            for(int i=0;i<6;i++){
                if(i>=rows.Count){ui.Hidden.Add("entry"+i+"Body");continue;}
                var row=rows[i];string action=EquipmentRequirements.Humanize(row.Str("action"));
                Field("entry."+i,$"{SocialTime(row,"createdAt")}   {SafeName(row.Str("actorName"))}\n{action}   {row.Str("amount")}   {row.Str("detail")}"+
                    (row.At("balanceAfter")!=null?"\nVault balance  "+row.Str("balanceAfter")+"g":""));
            }
            ButtonFor("latest","Latest",()=>{b.Cursors.Clear();_=LoadBank(b,tab);});
            ButtonFor("newer","Newer",()=>{b.Cursors.RemoveAt(b.Cursors.Count-1);_=LoadBank(b,tab);},b.Cursors.Count>0);
            ButtonFor("older","Older",()=>{b.Cursors.Add(b.Log.Long("nextBeforeId"));_=LoadBank(b,tab);},b.Log.Long("nextBeforeId")>0);
        }else if(tab=="donors"){
            Field("donorTitle","Top 10 donors");Field("donorNote","Gold donated to the Guild Bank");
            var rows=b.Balance.Rows("topDonors").ToArray();
            for(int i=0;i<10;i++){
                if(i>=rows.Length){ui.Hidden.Add("donorRow"+i);continue;}
                Field("donorName."+i,SafeName(rows[i].Str("displayName")));Field("donation."+i,rows[i].Str("amount")+"g");
            }
            ButtonFor("reloadDonors","Reload donors",()=>_=LoadBank(b,tab));
        }else{
            var state=b.Balance;
            ui.Images["guild.vaultArt"]=catalog.Art("guild_hall_vault_v1");
            Field("vaultBalance","Vault   "+state.Str("gold","--")+"g");Field("myBalance","Your gold   "+state.Str("personalGold","--")+"g");
            Field("capacity",$"STORAGE   {state.Int("capacitySlots")} / {state.Int("maxSlots")} slots");
            bool officers=state.Bool("officersCanWithdraw"),leader=state.Bool("isLeader");
            Field("goldPolicy",officers?"The leader and officers can withdraw gold.":"Only the leader can withdraw gold.");
            var amount=new TextBox{MaxLength=19,VerticalContentAlignment=VerticalAlignment.Center};ui.Controls["guild.amount"]=amount;Field("amount","Gold amount");
            void Review(string action,long gold,string question){
                if(!ValidGold(state,action,gold)){ShowInteractionNotice("Check the amount, available funds and your permissions.");return;}
                var req=new GameplayRequest(HttpMethod.Post,b.Path+"/vault",new{clientActionId=Guid.NewGuid(),action,amount=gold,expectedRevision=state.Long("revision")});
                TradeQuestion("ui924",()=>{if(state==b.Balance)_=LoadBank(b,tab,req);},"Guild Bank",question,doc:"ServicePrompts.editor.json",positive:"Confirm",negative:"Cancel");
            }
            bool ready=state!=null&&b.Uncertain==null;
            foreach(string action in new[]{"donate","withdraw"})ButtonFor(action,action=="donate"?"Donate":"Withdraw",()=>{
                if(long.TryParse(amount.Text,out var value))Review(action,value,action=="donate"?$"Donate {value}g? Donations are final.":$"Withdraw {value}g from the vault?");
                else ShowInteractionNotice("Enter a whole Gold amount.");
            },ready&&(action=="donate"||state.Bool("canWithdraw")));
            long cost=state.Long("nextCost");
            Field("upgrade",cost>0?$"Four more slots cost {cost}g.":"No further expansion available.");
            ButtonFor("expand","Add 4 slots",()=>Review("expand",cost,$"Spend {cost}g for 4 slots?"),ready&&ValidGold(state,"expand",cost));
            string policy=officers?"Limit gold withdrawals to the leader":"Allow officer gold withdrawals";
            ButtonFor("toggleGold",policy,()=>Review(officers?"disable_officers":"enable_officers",0,policy+"?"),ready&&leader);
            ButtonFor("reloadGold","Check balances",()=>_=LoadBank(b,tab));
            if(b.Uncertain is {} retry){
                Field("bankAlert","Transaction status unknown. Check balances before retrying.");
                ButtonFor("retry","Retry same transaction",()=>_=LoadBank(b,tab,retry));
            }else{ui.Hidden.Add("bankAlertBody");ui.Hidden.Add("retry");}
        }
        ShowSharedPanel("Guild",ui);
    }
}
