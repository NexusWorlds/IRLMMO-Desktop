using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

internal sealed class TradeDraft
{
    internal const string Root="/api/game/trade";
    internal const int Slots=6;
    internal sealed record Line(string inventoryItemId,int quantity,long expectedItemRowVersion);
    internal readonly Dictionary<string,Line> Lines=new();
    internal JsonNode? Session {get;private set;}
    internal bool Dirty;
    internal string Gold="0";
    internal string Id=>Session.Str("tradeSessionId");
    internal long Revision=>Session.Long("revision");
    internal bool Completed=>Session.Str("status")=="completed"||Session.At("receipt")!=null;
    internal bool Open=>!Completed&&Id!=""&&Session.Str("status")=="open"&&Revision>=0;
    internal bool CanConfirm=>Open&&!Dirty&&!Session.Bool("youConfirmed");
    internal static int Eligible(JsonNode row)=>!row.Bool("isEquipped")&&row.Bool("isTradeable")&&row.Str("inventoryItemId")!=""&&row.Long("rowVersion")>=1?
        Math.Max(0,row.Int("eligibleQuantity",row.Int("quantity"))):0;
    internal bool Apply(JsonNode next,bool saved=false){
        string id=next.Str("tradeSessionId");
        if(id==""||next.Long("revision")<0||id==Id&&(next.Long("revision")<Revision||Completed&&next.At("receipt")==null))return false;
        bool reset=saved||id!=Id||!Dirty||next.Str("status")!="open";
        Session=next;
        if(reset){
            Dirty=false;Lines.Clear();Gold=next.At("yourOffer").Str("gold","0");
            foreach(var item in next.At("yourOffer").Rows("items")){
                string key=item.Str("inventoryItemId");
                if(key!="")Lines[key]=new(key,item.Int("quantity"),item.Long("itemRowVersion"));
            }
        }
        return true;
    }
    internal void Set(JsonNode item,int count){
        var key=item.Str("inventoryItemId");
        if(!Open||count<1||count>Eligible(item)||!Lines.ContainsKey(key)&&Lines.Count>=Slots)throw new InvalidOperationException("Check the item quantity and available offer slots.");
        Lines[key]=new(key,count,item.Long("rowVersion"));Dirty=true;
    }
    internal GameplayRequest Command(string action,long displayedRevision){
        if(!Open||Revision!=displayedRevision)throw new InvalidOperationException("Trade changed. Review the latest offers.");
        object body;
        switch(action){
            case "offer":
                if(!Dirty||!long.TryParse(Gold,out long gold)||gold<0||Lines.Count>Slots||Lines.Values.Any(l=>l.quantity<=0||l.expectedItemRowVersion<1))
                    throw new InvalidOperationException("Check your items and enter a whole Gold amount.");
                body=new{clientActionId=Guid.NewGuid(),expectedRevision=Revision,gold,items=Lines.Values.ToArray()};break;
            case "confirm" when CanConfirm:body=new{clientActionId=Guid.NewGuid(),expectedRevision=Revision};break;
            case "cancel":body=new{};break;
            default:throw new InvalidOperationException("Review and update your offer first.");
        }
        return new(HttpMethod.Post,Root+"/sessions/"+Uri.EscapeDataString(Id)+"/"+action,body);
    }
}

public sealed partial class MainWindow
{
    private TradeDraft trade=new();
    private JsonNode? tradeState,tradeBag;
    private bool tradeReading,tradeWriting,tradeUncertain;
    private string tradeStatus="",tradeSignal="";
    private int tradeEpoch;
    private long nextTrade;
    private readonly HashSet<string> tradeReceipts=[];
    private FrameworkElement? tradePrompt;
    private void ResetTrade(){
        CloseTradePrompt();trade=new();tradeState=tradeBag=null;tradeReading=tradeWriting=tradeUncertain=false;
        tradeStatus=tradeSignal="";tradeEpoch++;nextTrade=0;tradeReceipts.Clear();
    }
    void TradeSignal(string name,JsonNode data){
        nextTrade=0;
        var id=data.At("session").Str("tradeSessionId",data.Str("sessionId"));
        if(id!=""&&!tradeReceipts.Contains(id))tradeSignal=id;
        if(name=="TradeCapabilityChanged"&&map?.FindActor("player",data.Str("affectedCharacterId")) is {} player&&map.IsSelectedPlayer(player.Id))_=InspectSocialAsync(player);
    }
    IEnumerable<SocialNotice> TradeNotices(){
        if(tradeWriting)return [];
        if(trade.Open){
            var id=trade.Id;var revision=trade.Revision;
            if(panels.ContainsKey("Trade"))return [];
            return [new SocialNotice("resume:"+id+":"+trade.Revision,"ui476","Trade in progress",SafeName(trade.Session.Str("counterpartDisplayName")),$"Revision {trade.Revision}. Review both offers before confirming.",Veilkeeper.Date(trade.Session,"expiresAt"),()=>{if(trade.Id==id&&trade.Open)OpenTrade();},()=>TradeCommand(id,revision,"cancel"),Primary:"Resume",Secondary:"Cancel",Dismissible:false)];
        }
        return tradeState.Rows("incomingInvitations").Where(i=>i.Str("status","pending")=="pending"&&i.Str("invitationId")!="")
            .Select(i=>new SocialNotice("trade:"+i.Str("invitationId"),"ui476","Trade invitation",SafeName(i.Str("counterpartDisplayName")),"Would like to trade with you.",Veilkeeper.Date(i,"expiresAt"),
            ()=>AnswerTrade(i,"accept"),()=>AnswerTrade(i,"decline")));
    }
    void InviteTrade(string id){
        if(id==""||id==MyCharacterId||trade.Open||tradeWriting)return;
        _=WriteTrade(new(HttpMethod.Post,TradeDraft.Root+"/invitations",new{targetCharacterId=id,clientActionId=Guid.NewGuid()}));
    }
    void AnswerTrade(JsonNode invitation,string action){
        if(invitation.Str("invitationId")==""||Veilkeeper.Date(invitation,"expiresAt")<=DateTimeOffset.UtcNow)return;
        _=WriteTrade(new(HttpMethod.Post,TradeDraft.Root+"/invitations/"+Enc(invitation.Str("invitationId"))+"/"+action,new{}));
    }
    void TradeCommand(string id,long revision,string action){
        if(id!=trade.Id||tradeWriting||tradeUncertain)return;
        try{_=WriteTrade(trade.Command(action,revision));}catch(Exception ex){ShowInteractionNotice(ex.Message);}
    }
    async Task ReadTrade(){
        if(tradeReading||tradeWriting||preview||worldLifetime==null||CombatOwnsInput)return;
        var ct=worldLifetime.Token;var epoch=tradeEpoch;tradeReading=true;
        nextTrade=Environment.TickCount64+(trade.Open?2000:12000);
        var signal=tradeSignal;tradeSignal="";
        bool current()=>!ct.IsCancellationRequested&&epoch==tradeEpoch;
        try{
            var state=await api!.GetAsync(TradeDraft.Root+"/state",ct);
            if(!current())return;
            var previous=tradeState;tradeState=state;
            var next=state.At("activeSession");
            string lookup=signal!=""?signal:next==null&&trade.Open?trade.Id:"";
            if(lookup!=""&&!tradeReceipts.Contains(lookup)){
                try{
                    var result=await api.GetAsync(TradeDraft.Root+"/sessions/"+Enc(lookup),ct);
                    if(!current())return;
                    if(result.At("session").Str("tradeSessionId")==lookup&&(next==null||next.Str("tradeSessionId")==lookup))next=result.At("session");
                }catch(ApiException ex)when((int)ex.Status is 404 or 410){if(!current())return;}
            }
            if(next!=null&&!tradeReceipts.Contains(next.Str("tradeSessionId"))){
                bool replacement=next.Str("tradeSessionId")!=trade.Id;
                bool changed=tradeUncertain||!JsonNode.DeepEquals(next,trade.Session);
                if(trade.Apply(next)){
                    if(replacement)tradeBag=null;
                    tradeUncertain=false;
                    if(changed){tradeStatus="";PresentTrade();}
                    if(trade.Open&&tradeBag==null)await ReadTradeBag();
                }
            }else if(trade.Open){
                trade=new();tradeBag=null;tradeUncertain=false;tradeStatus="Trade ended.";CloseTradePrompt();
                if(panels.ContainsKey("Trade"))RenderTrade();
                _=RefreshGoldAsync(true);
            }else if(panels.ContainsKey("Trade")&&!JsonNode.DeepEquals(previous.At("outgoingInvitations"),state.At("outgoingInvitations")))RenderTrade();
        }catch(OperationCanceledException){}catch(Exception ex){
            if(current()&&panels.ContainsKey("Trade")){tradeStatus=ex.Message;RenderTrade();}
        }finally{if(!ct.IsCancellationRequested)tradeReading=false;}
    }
    async Task ReadTradeBag(){
        if(worldLifetime==null||preview)return;
        var ct=worldLifetime.Token;var id=trade.Id;var epoch=tradeEpoch;
        try{
            var bag=await api!.GetAsync(GameplayPath("Inventory"),ct);
            if(ct.IsCancellationRequested||id!=trade.Id||epoch!=tradeEpoch)return;
            tradeBag=bag;
            if(panels.ContainsKey("Inventory")){panelData["Inventory"]=bag;RenderInventory(bag);}
            if(panels.ContainsKey("Trade"))RenderTrade();
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
    }
    void PresentTrade(){
        CloseTradePrompt();
        if(trade.Completed){_=RefreshGoldAsync(true);_=ReadTradeBag();}
        if(CombatOwnsInput||tradeReceipts.Contains(trade.Id))return;
        if(!panels.ContainsKey("Trade"))OpenPanel("Trade");
        RenderTrade();
    }
    async Task WriteTrade(GameplayRequest request){
        if(tradeWriting||worldLifetime==null||CombatOwnsInput)return;
        if(preview){ShowInteractionNotice("Local preview. No trade sent.");return;}
        var ct=worldLifetime.Token;tradeWriting=true;tradeEpoch++;tradeStatus="Updating trade...";
        if(panels.ContainsKey("Trade"))RenderTrade();
        try{
            var result=await api!.SendAsync(request.Method,request.Path,request.Body,ct:ct);
            if(ct.IsCancellationRequested)return;
            tradeStatus="";var path=request.Path;
            if(path.EndsWith("/invitations")){
                var inv=result.At("invitation")??throw new InvalidOperationException("Missing trade invitation.");
                tradeState=new JsonObject{["outgoingInvitations"]=new JsonArray(inv.DeepClone())};
                ShowInteractionNotice("Trade invitation sent.");remotePolicy=null;
            }else if(path.EndsWith("/decline")||path.EndsWith("/cancel")){
                if(path.Contains("/sessions/")){trade=new();tradeBag=null;ClosePanel("Trade");_=RefreshGoldAsync(true);_=ReadTradeBag();}
                tradeStatus=path.EndsWith("/cancel")?"Trade cancelled.":"Trade invitation declined.";
            }else{
                var session=result.At("session")??throw new InvalidOperationException("Missing trade session.");
                bool replacement=session.Str("tradeSessionId")!=trade.Id;
                if(path.Contains("/sessions/")&&session.Str("tradeSessionId")!=trade.Id||!trade.Apply(session,true))throw new InvalidOperationException("Trade changed. Refreshing.");
                if(replacement)tradeBag=null;
                tradeUncertain=false;PresentTrade();
                if(!trade.Completed)_=ReadTradeBag();
            }
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}catch(Exception ex){
            if(ct.IsCancellationRequested)return;
            tradeStatus=ex.Message;tradeUncertain=trade.Open;ShowInteractionNotice(tradeStatus);
        }finally{
            if(!ct.IsCancellationRequested){
                tradeWriting=false;nextTrade=0;
                if(panels.ContainsKey("Trade"))RenderTrade();
            }
        }
    }
}
