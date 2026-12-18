using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// AuthApiClient and AuctionHouseModels. Only the server can quote escrow,
// deposits, buyer charges and mail delivery. Never infer receipt from HTTP 200.
internal sealed class AuctionMarket(GameApi api,WorldActor actor,string character)
{
    internal const string Path="/api/game/auction-house";
    internal static readonly string[] Sorts=["lowest_unit_price","highest_unit_price","newest","soonest_expiry"];
    internal static readonly string[] Filters=["category","rarity","materialType","professionCategory","minimumUnitPriceGold","maximumUnitPriceGold","minimumUsableLevel","maximumUsableLevel","minimumTier","maximumTier"];
    internal readonly Dictionary<string,string> Applied=new();
    internal string Query="",Sort=Sorts[0];
    internal readonly List<JsonNode> Listings=[];
    internal string Cursor="";
    internal JsonNode? State,Bag,Mine,Selected,Quote;
    internal string Quantity="1",Price="1";
    internal int Duration=12;
    internal static int Available(JsonNode item)=>Math.Min(item.Int("quantity"),item.Int("eligibleQuantity",item.Int("quantity")));
    internal static bool Eligible(JsonNode item)=>item.Bool("isTradeable")&&!item.Bool("isEquipped")&&
        item.Int("containerSlot",-1)>=0&&!item.Bool("isMoveLocked")&&item.Int("reservedQuantity")==0&&
        Available(item)>0&&item.Str("inventoryItemId")!="";
    internal static bool Active(JsonNode row,bool own)=>row.Str("status")=="active"&&row.Int("remainingQuantity")>0&&
        row.At("isOwnListing")!=null&&row.Bool("isOwnListing")==own&&row.Str("listingId")!=""&&row.Long("rowVersion")>=0;
    internal void Select(JsonNode? item){
        if(item!=null&&(!Eligible(item)||!Bag.Rows("entries").Contains(item)))throw new InvalidOperationException("That item cannot be listed.");
        Selected=item;Duration=12;Quantity=Price="1";Quote=null;
    }
    static void Require(bool ok,string message="The server returned incomplete Auction House data."){
        if(!ok)throw new InvalidDataException(message);
    }
    static long Version(JsonNode? n,string key)=>GameplayActions.Version(n,key);
    static string Listing(JsonNode row)=>"/listings/"+Uri.EscapeDataString(GameplayActions.Id(row,"listingId"));
    async Task<JsonNode> Send(string path,object? body,CancellationToken ct){
        var root=await api.SendAsync(body==null?HttpMethod.Get:HttpMethod.Post,Path+path,body,ct:ct);
        ct.ThrowIfCancellationRequested();
        GameplayActions.CheckResult(root,null);
        var result=root.At("auction")??root;
        GameplayActions.CheckResult(result,null);
        return result;
    }
    internal async Task Open(CancellationToken ct){
        var state=await Send("/open",new{auctioneerNpcStateId=actor.Id},ct);
        Require(state.Str("auctioneerNpcStateId")==actor.Id&&state.Str("villageId")==actor.VillageNpc?.VillageId&&state.Long("goldBalance")>=0,
            "The auctioneer or village changed. Talk to the auctioneer again.");
        State=state;
    }
    internal async Task Browse(bool more,CancellationToken ct){
        if(more&&Cursor=="")return;
        var query=new List<string>();
        void Add(string key,string value){if(!string.IsNullOrWhiteSpace(value))query.Add(key+"="+Uri.EscapeDataString(value.Trim()));}
        Add("query",Query);foreach(var key in Filters)Add(key,Applied.GetValueOrDefault(key,""));
        Add("sort",Sort);if(more)Add("cursor",Cursor);Add("limit","30");
        if(!more){Listings.Clear();Cursor="";}
        var page=await Send("/search?"+string.Join("&",query),null,ct);
        Require(page.At("listings") is JsonArray);
        var ids=Listings.Select(n=>n.Str("listingId")).ToHashSet();
        foreach(var row in page.Rows("listings"))if(row.Str("listingId")!=""&&ids.Add(row.Str("listingId")))Listings.Add(row);
        string next=page.Str("nextCursor");Cursor=page.Bool("hasMore")&&next!=Cursor?next:"";
    }
    internal async Task Inventory(CancellationToken ct){
        Select(null);Bag=null;
        var bag=await api.GetAsync("/api/game/world/inventory",ct);
        Require(bag.Str("characterId")==character&&bag.At("entries") is JsonArray&&bag.At("grid").Int("capacitySlots") is >0 and <=4096,"Your inventory changed. Reopen Sell.");
        Bag=bag;
    }
    internal async Task MyListings(CancellationToken ct){
        Mine=null;var result=await Send("/listings/mine",null,ct);
        Require(result.At("active") is JsonArray&&result.At("recent") is JsonArray);
        Mine=result;
    }
    internal async Task QuoteListing(CancellationToken ct){
        Quote=null;
        var item=Selected??throw new InvalidOperationException("Choose an inventory item.");
        if(!Eligible(item)||!int.TryParse(Quantity,out int requested)||!long.TryParse(Price,out long unitPriceGold)||unitPriceGold<1||Duration is not (12 or 24 or 48))
            throw new InvalidOperationException("Enter a valid quantity and a unit price of at least 1 Gold.");
        int quantity=Math.Clamp(requested,1,Available(item));
        string inventoryItemId=item.Str("inventoryItemId");int durationHours=Duration;
        var quote=await Send("/listings/quote",new{inventoryItemId,quantity,unitPriceGold,durationHours,expectedItemRowVersion=Version(item,"rowVersion")},ct);
        Require(quote.Str("inventoryItemId")==inventoryItemId&&quote.Int("quantity")==quantity&&quote.Long("unitPriceGold")==unitPriceGold&&
            quote.Int("durationHours")==durationHours&&quote.Long("depositGold")>=0&&quote.Long("totalAskingGold")>0&&
            quote.Long("sellerGoldBalance")>=quote.Long("depositGold")&&quote.Long("itemRowVersion")>=0&&quote.Long("sellerGoldRowVersion")>=0&&quote.Long("sellerInventoryRowVersion")>=0,
            "The item or deposit changed. Check your bag and Gold, then request a new quote.");
        Quantity=quantity.ToString();Price=unitPriceGold.ToString();Quote=quote;
    }
    internal async Task<JsonNode> Create(JsonNode quote,CancellationToken ct){
        Require(ReferenceEquals(quote,Quote)&&quote.Str("inventoryItemId")==Selected.Str("inventoryItemId")&&quote.Str("quantity")==Quantity&&
            long.TryParse(Price,out var price)&&quote.Long("unitPriceGold")==price&&quote.Int("durationHours")==Duration,"Review the listing again.");
        Quote=null;Bag=null;Selected=null;
        var result=await Send("/listings",new{clientActionId=Guid.NewGuid(),inventoryItemId=quote.Str("inventoryItemId"),quantity=quote.Int("quantity"),
            unitPriceGold=quote.Long("unitPriceGold"),durationHours=Duration,expectedItemRowVersion=Version(quote,"itemRowVersion"),
            expectedSellerGoldRowVersion=Version(quote,"sellerGoldRowVersion"),expectedSellerInventoryRowVersion=Version(quote,"sellerInventoryRowVersion")},ct);
        Require(result.Str("receiptId")!=""&&result.At("listing").Str("listingId")!=""&&result.Long("depositGold")>=0&&result.Long("sellerGoldBalance")>=0);
        return result;
    }
    internal async Task<JsonNode> QuoteBuy(JsonNode row,int quantity,CancellationToken ct){
        Require(Active(row,false)&&quantity>=1&&quantity<=Math.Min(9999,row.Int("remainingQuantity")),"Check the available quantity.");
        var quote=await Send(Listing(row)+"/buyout/quote",new{quantity,expectedListingRowVersion=Version(row,"rowVersion")},ct);
        var listing=quote.At("listing");
        Require(listing!=null&&listing.Str("listingId")==row.Str("listingId")&&Active(listing,false)&&quantity<=listing.Int("remainingQuantity")&&
            quote.Int("quantity")==quantity&&quote.Long("grossGold")>0&&listing.Long("unitPriceGold")>0&&quote.Long("buyerGoldRowVersion")>=0&&
            quote.Long("buyerGoldBalance")>=quote.Long("grossGold"),"Listing or Gold balance changed. Review the listing again.");
        return quote;
    }
    internal async Task<JsonNode> Buy(JsonNode quote,CancellationToken ct){
        var listing=quote.At("listing")!;
        var result=await Send(Listing(listing)+"/buyout",new{clientActionId=Guid.NewGuid(),quantity=quote.Int("quantity"),
            expectedListingRowVersion=Version(listing,"rowVersion"),expectedBuyerGoldRowVersion=Version(quote,"buyerGoldRowVersion")},ct);
        Require(result.Str("receiptId")!=""&&result.At("listing").Str("listingId")==listing.Str("listingId")&&result.Long("buyerGoldBalance")>=0&&
            result.Int("quantityPurchased")==quote.Int("quantity")&&result.Str("buyerItemMailId")!="");
        return result;
    }
    internal async Task<JsonNode> Cancel(JsonNode row,CancellationToken ct){
        Require(Active(row,true)&&Mine.Rows("active").Contains(row),"Only your active listings can be cancelled.");
        var result=await Send(Listing(row)+"/cancel",new{clientActionId=Guid.NewGuid(),expectedListingRowVersion=Version(row,"rowVersion")},ct);
        Require(result.Str("receiptId")!=""&&result.At("listing").Str("listingId")==row.Str("listingId")&&result.Long("depositForfeitedGold")>=0&&result.Str("returnMailId")!="");
        return result;
    }
}
