using System.Net;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    void GreetAuctioneer(WorldActor actor){
        if(preview||api==null||worldLifetime==null||npcBusy||gameplayBusy||!panels.ContainsKey("NPC"))return;
        var view=new AuctionView(this,actor,new AuctionMarket(api,actor,MyCharacterId));
        view.Greet();
    }

    sealed partial class AuctionView(MainWindow host,WorldActor actor,AuctionMarket market)
    {
        const string Doc="AuctionHouse.editor.json",Browse="Auction browse",Sell="Auction sell",Mine="Auction listings";
        readonly Border frame=host.panels["NPC"];
        readonly CancellationToken ct=host.worldLifetime!.Token;
        bool Current=>!ct.IsCancellationRequested&&host.panels.GetValueOrDefault("NPC")==frame&&host.npcTarget==actor;
        string page=Browse,message="";
        bool busy,failed;
        ScrollViewer? scroll;
        public void Greet(){
            var description=actor.Npc?.Description;
            var npc=new JsonObject{
                ["isLanding"]=true,
                ["role"]=string.IsNullOrWhiteSpace(actor.Npc?.Role)?"Auctioneer":actor.Npc.Role.Replace('_',' '),
                ["speakerText"]=string.IsNullOrWhiteSpace(description)?"Welcome! Here you can browse auctions or list an item for sale.":description
            };
            host.RenderNpcTalk(npc,()=>_=Start(),"Auctions");
        }
        public Task Start()=>Request(async()=>{
            await market.Open(ct);
            if(!Current)return;
            host.ApplyGold(market.State.Long("goldBalance"));
            await market.Browse(false,ct);
        });
        async Task Request(Func<Task> operation,bool mutation=false,bool keepScroll=false,Action? done=null){
            if(busy||!Current||host.gameplayBusy||host.housingBusy)return;
            busy=true;failed=false;message="";
            if(mutation)host.gameplayBusy=true;
            host.NpcStatus(mutation?"Confirming the transaction.":"Loading the Auction House.");
            bool sent=false,success=false;
            try{
                if(!await host.NpcReachAsync(actor,ct)){
                    if(Current){host.ClosePanel("NPC");host.ShowInteractionNotice("Move closer to the auctioneer.");}
                    return;
                }
                if(!Current)return;
                sent=mutation;
                await operation();
                success=true;
            }catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
            catch(ApiException ex) when(ex.Code is "village_npc_out_of_interaction_range" or "npc_out_of_interaction_range" or "training_out_of_range"){
                if(Current){host.ClosePanel("NPC");host.ShowInteractionNotice(ex.Message);}return;
            }catch(Exception ex){
                if(!Current)return;
                failed=true;message=ex.Message;
                if(ex is ApiException{Status:HttpStatusCode.Unauthorized})market.State=null;
                if(market.State==null)return;
                if(mutation){
                    if(ex is not ApiException error||(int)error.Status>=500||error.Status==HttpStatusCode.RequestTimeout)
                        message="No confirmed receipt. Check My Listings, Gold and Mail before trying again.";
                    try{
                        if(page==Browse)await market.Browse(false,ct);
                        else await market.MyListings(ct);
                    }catch(Exception){message+=" Reopen the Auction House to refresh.";}
                }
            }finally{
                if(sent&&!ct.IsCancellationRequested){
                    host.lastVillageRoster=DateTime.MinValue;
                    if(!success)_=host.RefreshGoldAsync(true);
                }
                if(mutation&&!ct.IsCancellationRequested)host.gameplayBusy=false;
                busy=false;
                if(Current){
                    if(market.State==null){host.NpcStatus(message);Fatal(message);}
                    else {Render(keepScroll);if(success)done?.Invoke();}
                }
            }
        }
        void Switch(string tab){
            if(!Current||busy||tab==page)return;
            page=tab;
            if(tab==Sell){if(market.Bag==null)_=Request(()=>market.Inventory(ct));else{message="";Render();}}
            else if(tab==Mine)_=Request(()=>market.MyListings(ct));
            else Search();
        }
        void Search(bool more=false)=>_=Request(()=>market.Browse(more,ct),keepScroll:more);
        void ChangeSelection(JsonNode? item){
            if(!Current||busy||page!=Sell)return;
            market.Select(item);message="";Render();
        }
        async Task Commit(Func<Task<JsonNode>> write,string kind){
            await Request(async()=>{
                if(kind=="create"){page=Mine;host.ClosePanel("Inventory");}
                var result=await write();
                if(ct.IsCancellationRequested)return;
                var state=market.State!;
                if(kind!="cancel"){
                    long gold=result.Long(kind=="buy"?"buyerGoldBalance":"sellerGoldBalance");
                    state["goldBalance"]=gold;host.ApplyGold(gold);
                }
                if(kind!="buy"){
                    foreach(string key in new[]{"activeCharacterListings","activeAccountListings"})
                        state[key]=Math.Max(0,state.Int(key)+(kind=="create"?1:-1));
                }
                message=kind switch{
                    "create"=>$"Listing created. {result.Long("depositGold"):N0} Gold deposit paid.",
                    "buy"=>$"Purchase complete. {result.Int("quantityPurchased")} sent to your Home mailbox.",
                    _=>$"Unsold items returned by Mail. {result.Long("depositForfeitedGold"):N0} Gold deposit forfeited."
                };
                market.Mine=null;market.Listings.Clear();market.Cursor="";
                if(!Current){host.ShowInteractionNotice(message);return;}
                try{
                    if(page==Mine)await market.MyListings(ct);else await market.Browse(false,ct);
                }catch(Exception){message+=" Reopen the shop to refresh the listings.";}
            },mutation:true);
        }

        static TextBox Field(string text,int length=19)=>new TextBox{Text=text,MaxLength=length,Foreground=Brushes.White,CaretBrush=Brushes.White};
        static string Human(string key)=>System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(key.Replace('_',' '));
        static string TimeLeft(JsonNode row){
            if(!DateTimeOffset.TryParse(row.Str("expiresAt"),out var end))return "expiry unknown";
            var left=end-DateTimeOffset.UtcNow;
            if(left<=TimeSpan.Zero)return "ending now";
            return left.Days>0?$"{left.Days}d {left.Hours}h left":left.Hours>0?$"{left.Hours}h {left.Minutes}m left":$"{Math.Max(1,left.Minutes)}m left";
        }
        JsonNode Node(string id)=>host.catalog.Node(Doc,id)!;
        void Render(bool keepScroll=false,string? focus=null,int caret=0){
            if(!Current)return;
            double offset=keepScroll?scroll?.VerticalOffset??0:0;
            var ui=new SharedUi(host.catalog,Doc,"Phone",page);
            var opened=market.State!;
            ui.Values["marketActor"]=opened.Str("auctioneerName",actor.Name)+" · Buyout Market";
            ui.Values["balance"]=$"Gold {opened.Long("goldBalance"):N0}";
            ui.Values["limits"]=$"Listings {opened.Int("activeCharacterListings")}/{opened.Int("maximumCharacterListings",10)} character · {opened.Int("activeAccountListings")}/{opened.Int("maximumAccountListings",25)} account";
            ui.Actions["close"]=()=>host.ClosePanel("NPC");
            foreach(var (tab,key) in new[]{(Browse,"browseTab"),(Sell,"sellTab"),(Mine,"mineTab")}){
                ui.Actions[key]=()=>Switch(tab);if(tab==page)ui.Selected.Add(key);
            }
            List<JsonNode> rows=[];
            if(message!=""){
                rows.Add(Node("feedback"));ui.Values["feedback"]=message;
                if(failed)ui.Selected.Add("feedback");
                ui.Heights["feedback"]=Math.Max(46,16+Math.Ceiling(message.Length/46d)*20);
            }
            void Empty(string label){
                var row=host.RepeatNode(Doc,"empty",".runtime."+rows.Count,ui);
                row["when"]="Always";ui.Values[row.Str("id")]=label;rows.Add(row);
            }
            if(page==Browse){
                rows.Add(Node("browseTitle"));rows.Add(Node("searchRow"));rows.Add(Node("sortRow"));
                var input=Field(market.Query,150);ui.Controls["query"]=input;
                void Submit(){market.Query=input.Text.Trim();Search();}
                input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Submit();}};
                ui.Actions["search"]=Submit;
                ui.Actions["filters"]=()=>{market.Query=input.Text.Trim();ShowFilters(new(market.Applied));};
                foreach(var sort in AuctionMarket.Sorts)ui.Actions[sort]=()=>{market.Query=input.Text.Trim();market.Sort=sort;Search();};
                ui.Selected.Add(market.Sort);
                if(market.Applied.Count!=0){
                    rows.Add(Node("summary"));var line=string.Join(" · ",market.Applied.Select(k=>Node(k.Key+"Label").Str("text")+" "+Human(k.Value)));
                    ui.Values["summary"]=line;ui.Heights["summary"]=Math.Max(32,10+Math.Ceiling(line.Length/46d)*18);
                }
                if(market.Listings.Count==0)Empty("No active listings match these filters.");
                foreach(var row in market.Listings)rows.Add(Card(ui,row,rows.Count,false));
                if(market.Cursor!=""){rows.Add(Node("more"));ui.Actions["more"]=()=>Search(true);}
            }else if(page==Mine){
                rows.Add(Node("activeTitle"));
                if(!market.Mine.Rows("active").Any())Empty(market.Mine==null?"Your listings are unavailable.":"You have no active listings.");
                foreach(var row in market.Mine.Rows("active"))rows.Add(Card(ui,row,rows.Count,false));
                rows.Add(Node("recentTitle"));
                if(!market.Mine.Rows("recent").Any())Empty("No completed, cancelled or expired listings yet.");
                foreach(var row in market.Mine.Rows("recent"))rows.Add(Card(ui,row,rows.Count,true));
            }else if(market.Bag==null)Empty("Inventory unavailable. Reopen Sell to try again.");
            else SellRows(ui,rows);
            ui.Collections["marketFeed"]=()=>rows;
            host.ShowSharedPanel("NPC",ui,"marketFrame","Auction");
            scroll=(ui.Elements["marketFeed"] as Grid)?.Children.OfType<ScrollViewer>().SingleOrDefault();
            if(offset>0)scroll?.ScrollToVerticalOffset(offset);
            if(page==Sell&&market.Bag!=null)WireBag(ui);
            if(focus!=null&&ui.Controls.GetValueOrDefault(focus) is TextBox edited){
                edited.Focus();edited.CaretIndex=Math.Min(edited.Text.Length,caret);
            }
        }
        JsonNode Card(SharedUi ui,JsonNode listing,int index,bool history){
            string suffix=".runtime."+index;
            var card=host.RepeatNode(Doc,"marketCard",suffix,ui);
            card["when"]="Always";card["stroke"]=ItemFrameColor(listing);
            var children=card.Rows("children").ToArray();
            foreach(var child in children)child["when"]="Always";
            children.Single(c=>c.Str("id")=="cardArt"+suffix)["stroke"]=ItemFrameColor(listing);
            int count=listing.Int("remainingQuantity");
            ui.Images["cardIcon"+suffix]=host.ItemArt("Inventory",listing);
            if(count>1)ui.Values["cardCount"+suffix]=$"×{count}";else ui.Hidden.Add("cardCount"+suffix);
            ui.Values["cardName"+suffix]=listing.Str("itemName",listing.Str("itemDefinitionId"));
            ui.Values["cardMeta"+suffix]=$"{Human(listing.Str("rarity","common"))} · Level {listing.Int("usableLevel",1)} · Tier {listing.Int("tier",1)}";
            ui.Values["cardPrice"+suffix]=$"{listing.Long("unitPriceGold"):N0} Gold each · {count} remaining";
            ui.Values["cardSeller"+suffix]=$"Seller {listing.Str("sellerName")}"+(history?"":" · "+TimeLeft(listing));
            bool buy=page==Browse&&AuctionMarket.Active(listing,false);
            bool cancel=page==Mine&&!history&&AuctionMarket.Active(listing,true);
            string action=history?"cardHistory":buy?"buyout":cancel?"cancelListing":"own";
            foreach(string key in new[]{"cardHistory","buyout","cancelListing","own"})if(key!=action)ui.Hidden.Add(key+suffix);
            if(history)ui.Values["cardHistory"+suffix]=$"{Human(listing.Str("status"))} · Deposit returned {listing.Long("depositRefundedGold",0):N0}/{listing.Long("depositPaidGold",0):N0} Gold";
            if(buy)ui.Actions[action+suffix]=()=>ChooseQuantity(listing);
            if(cancel)ui.Actions[action+suffix]=()=>CancelPrompt(listing);
            return card;
        }
    }
}
