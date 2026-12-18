using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckAuction(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        if(!preview)throw new InvalidOperationException("Fixture only");
        var previous=map!.Actors;
        var actor=new WorldActor("Vale Goldgavel",map.Position,"npc","auctioneer-test",Appearance:SpineAvatar.PreviewAppearance.DeepClone(),Npc:new("Auctioneer","Welcome to the village market.",5,true,false,"none"),
            VillageNpc:new("preview-village","owner","village_auctioneer",1));
        var oldGold=goldBalanceText?.Text;var oldTip=goldBalanceText?.ToolTip;
        var listing=new{listingId="ore",sellerName="Morgan",itemName="Copper Ore",iconKey="icon_inventory_copper_ore",category="materials",itemType="ore",rarity="common",unitPriceGold=25,remainingQuantity=12,status="active",rowVersion=3,isOwnListing=false,expiresAt=DateTimeOffset.UtcNow.AddHours(4)};
        var own=new{listingId="mine",sellerName="You",itemName="Copper Ore",iconKey="icon_inventory_copper_ore",unitPriceGold=12,remainingQuantity=3,status="active",rowVersion=15,isOwnListing=true,expiresAt=DateTimeOffset.UtcNow.AddHours(24)};
        var history=new{listingId="old",sellerName="You",itemName="Copper Ore",iconKey="icon_inventory_copper_ore",remainingQuantity=0,unitPriceGold=14,status="sold",depositRefundedGold=6,depositPaidGold=6,isOwnListing=true};
        var entries=new[]{0,1,2,3,5}.Select(i=>new{displayName="Copper Ore",inventoryItemId="stack"+i,quantity=i==1?1:8,containerSlot=i,stackLimit=i==1?1:50,isTradeable=true,reservedQuantity=i==2?1:0,isMoveLocked=i>=3,iconKey="icon_inventory_copper_ore",rowVersion=9}).ToArray();
        var writes=new List<JsonNode>();int opens=0;bool denied=false,cancelled=false,filtered=false;
        void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Auction House / "+why);}
        var handler=new SelfTest.FakeHandler{Handle=async req=>{
            string path=req.RequestUri!.AbsolutePath;
            HttpResponseMessage Reply(object data)=>SelfTest.Json(System.Text.Json.JsonSerializer.Serialize(data));
            if(path=="/api/auth/login")return Reply(new{accessToken="mock",refreshToken="mock",accessTokenExpiresAt="2099-01-01T00:00:00Z"});
            if(path==BagApi&&req.Method==HttpMethod.Get)return Reply(new{characterId=MyCharacterId,grid=new{capacitySlots=8},entries});
            string route=path[AuctionMarket.Path.Length..];
            Check(path.StartsWith(AuctionMarket.Path),"route");
            if(req.Method==HttpMethod.Get){
                if(route=="/listings/mine")return Reply(new{active=cancelled?Array.Empty<object>():new object[]{own},recent=new[]{history}});
                Check(route=="/search","unexpected GET");
                string query=req.RequestUri.Query;
                filtered=query.Contains("category=materials")&&query.Contains("minimumUsableLevel=50");
                if(filtered)return Reply(new{listings=Array.Empty<object>()});
                if(query.Contains("cursor=p%2B1"))return Reply(new{listings=new object[]{listing,own}});
                return Reply(new{auction=new{listings=new[]{listing},hasMore=true,nextCursor="p+1"}});
            }
            var body=JsonNode.Parse(await req.Content!.ReadAsStringAsync())!;
            switch(route){
                case "/open":
                    opens++;
                    Check(body.Str("auctioneerNpcStateId")==actor.Id,"actor");
                    if(denied)return Reply(new{success=false,message="This auctioneer is unavailable."});
                    return Reply(new{auction=new{auctioneerNpcStateId=actor.Id,villageId="preview-village",auctioneerName=actor.Name,goldBalance=1240}});
                case "/listings/ore/buyout/quote":
                    Check(body.Int("expectedListingRowVersion")==3&&body.Int("quantity")==2,"buyout quote");
                    return Reply(new{listing,buyerGoldBalance=1240,grossGold=50,quantity=2,buyerGoldRowVersion=5});
                case "/listings/quote":
                    Check(body.Int("expectedItemRowVersion")==9&&body.Int("durationHours")==24&&body.Int("quantity")==3&&body.Long("unitPriceGold")==12,"seller quote");
                    return Reply(new{inventoryItemId="stack0",quantity=3,itemName="Copper Ore",unitPriceGold=12,durationHours=24,totalAskingGold=36,depositGold=1,sellerGoldBalance=1190,itemRowVersion=10,sellerGoldRowVersion=11,sellerInventoryRowVersion=12,expiresAt=own.expiresAt});
            }
            writes.Add(body);
            switch(route){
                case "/listings/ore/buyout":return Reply(new{receiptId="p",listing,buyerGoldBalance=1190,quantityPurchased=2,buyerItemMailId="mail"});
                case "/listings":return Reply(new{receiptId="s",listing=own,depositGold=1,sellerGoldBalance=1189});
                case "/listings/mine/cancel":cancelled=true;return Reply(new{receiptId="c",listing=own,depositForfeitedGold=1,returnMailId="return"});
                default:throw new InvalidOperationException(route);
            }
        }};
        using var client=new GameApi("https://test.invalid",handler,"offline-auction");
        await client.LoginAsync("test@example.invalid","fixture");
        map.Actors=previous.Append(actor).ToArray();map.RefreshActorPositions(Environment.TickCount64);npcTarget=actor;
        var market=new AuctionMarket(client,actor,MyCharacterId);
        var view=new AuctionView(this,actor,market);
        void Capture(string scene)=>render("smoke-auction-"+scene+".png",1440,900);
        IEnumerable<T> Find<T>() where T:DependencyObject{
            root.UpdateLayout();
            return descendants((DependencyObject?)tradePrompt??panelHosts["NPC"]).OfType<T>();
        }
        async Task Click(string key){
            var button=Find<Button>().FirstOrDefault(b=>Equals(b.Content,key)||b.Tag?.ToString()?.Split(".runtime.")[0]=="ui."+key);
            Check(button!=null&&button.IsEnabled&&button.Visibility==Visibility.Visible,"missing "+key+" / "+string.Join(",",Find<Button>().Select(b=>b.Tag)));
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await view.Settled();
        }
        try{
            view.Greet();
            root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
            foreach(var avatar in Find<AnimatedAvatar>())await avatar.PrimeAsync();
            Capture("greeting");
            Check(opens==0&&Find<TextBlock>().Any(b=>b.Text=="Welcome to the village market.")&&Find<Button>().Count(b=>Equals(b.Content,"Auctions"))==1,"greeting or unsolicited market request");
            await Click("Auctions");Check(opens==1,"auction service action");
            Check(market.Listings.Count==1,"open");
            await Click("more");Check(market.Listings.Count==2&&market.Cursor=="","cursor or duplicate");
            Capture("browse");
            await Click("filters");Capture("filters");
            Find<TextBox>().ElementAt(2).Text="99";await Click("category");Capture("options");
            await Click("Materials");await Click("Apply");Check(filtered,"draft or range");
            Capture("empty");await Click("filters");await Click("Clear");
            await Click("buyout");Capture("quantity");Find<TextBox>().Single().Text="13";await Click("Review");
            Check(tradePrompt!=null&&writes.Count==0,"excess quantity");
            Find<TextBox>().Single().Text="2";await Click("Review");Capture("buyout");
            Check(writes.Count==0,"premature buy");await Click("Buyout");
            Check(writes.Count==1&&writes[0].Int("quantity")==2&&writes[0].Int("expectedListingRowVersion")==3&&writes[0].Int("expectedBuyerGoldRowVersion")==5&&market.State.Long("goldBalance")==1190,"purchase");
            await Click("sellTab");Capture("bag");
            Check(market.Bag.Rows("entries").Count(AuctionMarket.Eligible)==2,"reserved or locked inventory");
            await Click("slot1");Capture("single");
            Check(!Find<FrameworkElement>().Any(v=>Equals(v.Tag,"ui.pickedCount"))&&Find<TextBox>().Count()==1,"single item displayed stack controls");
            await Click("picked");await Click("slot0");await Click("duration24");
            Find<TextBox>().First().Text="3";Find<TextBox>().Last().Text="12";Capture("draft");await Click("review");
            Check(market.Quote!=null&&writes.Count==1,"premature listing");
            Find<TextBox>().Last().Text="13";Check(market.Quote==null,"stale quote");
            Check(Find<Button>().Count(b=>Equals(b.Content,"Review Listing"))==1&&!Find<Button>().Any(b=>Equals(b.Content,"Create Listing")),"edited draft actions");
            Find<TextBox>().Last().Text="12";await Click("review");Capture("sell");
            Check(!Find<Button>().Any(b=>Equals(b.Content,"Review Listing")),"review still visible after quote");
            var feed=Find<ScrollViewer>().First(x=>x.Content is System.Windows.Controls.Canvas);
            var confirm=Find<Button>().Single(b=>Equals(b.Content,"Create Listing"));
            Check(confirm.TranslatePoint(new Point(0,confirm.ActualHeight),feed).Y<=feed.ActualHeight,"listing action clipped");
            await Click("create");Capture("mine");
            Check(writes.Count==2&&writes[1].Str("inventoryItemId")=="stack0"&&writes[1].Int("expectedItemRowVersion")==10&&writes[1].Int("expectedSellerGoldRowVersion")==11&&writes[1].Int("expectedSellerInventoryRowVersion")==12&&market.State.Long("goldBalance")==1189,"escrow");
            await Click("cancelListing");Capture("cancel");await Click("Keep Listing");Check(writes.Count==2,"cancel aborted");
            await Click("cancelListing");await Click("Cancel Listing");Capture("return");
            Check(writes.Count==3&&writes[2].Int("expectedListingRowVersion")==15&&writes.Select(n=>Guid.Parse(n.Str("clientActionId"))).Distinct().Count()==3&&!market.Mine.Rows("active").Any(),"cancel receipt");
            Check(!AuctionMarket.Active(JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(own))!,false),"buying own listing");
            var blocked=JsonNode.Parse("""{"inventoryItemId":"locked","isTradeable":true,"containerSlot":0,"quantity":2,"eligibleQuantity":0}""")!;
            Check(!AuctionMarket.Eligible(blocked),"no eligible items");
            denied=true;await new AuctionView(this,actor,new AuctionMarket(client,actor,MyCharacterId)).Start();
            Check(tradePrompt!=null,"denial prompt");Capture("denied");
        }finally{
            CloseTradePrompt();map.Actors=previous;map.RefreshActorPositions(Environment.TickCount64);
            if(goldBalanceText!=null){goldBalanceText.Text=oldGold;goldBalanceText.ToolTip=oldTip;}
        }
    }
    sealed partial class AuctionView
    {
        public async Task Settled(){
            for(int i=0;i<200&&busy;i++)await Task.Delay(10);
            if(busy)throw new TimeoutException("Auction fixture");
            if(failed)throw new InvalidOperationException("Auction fixture "+message);
        }
    }
}
