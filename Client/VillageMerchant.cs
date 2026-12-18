using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // NpcQuote and VillageMerchantRecoveryPolicy. A transport error is never
    // evidence of rejection. A user retry in that case must keep the exact body.
    sealed record Order(WorldActor Actor,JsonNode Item,int Quantity,bool Selling,bool Plan,GameplayRequest Request){
        public bool PetShop=>Actor.VillageNpc!.DefinitionId=="npc.vendor.pet.hilda_nadir.v1";
        public string Key=>Selling?"inventoryItemId":"offerKey";
        public string Price=>Selling?"unitSellPrice":"unitPrice";
        public string List=>Selling?"sellItems":Plan?"floorPlans":PetShop?"pets":"furniture";
    }
    enum MerchantStep { Catalogue, Review, Uncertain, Confirmed }
    sealed record MerchantResult(Order Order,JsonNode Catalogue,JsonNode Bag,MerchantStep Step,string Message,
                                 JsonNode? Updated=null,int Quantity=1,bool Replay=false);

    static int VillageLimit(JsonNode cat,JsonNode item,bool sell,bool pet){
        long price=item.Long(sell?"unitSellPrice":"unitPrice"),gold=cat.Long("characterGold");
        if(price<0||gold<0)return 0;
        int max=sell?item.Int("eligibleQuantity"):item.Int("maximumPurchaseQuantity",1);
        if(pet||item.Int("stackLimit",1)<=1)max=Math.Min(1,max);
        return price==0?Math.Max(0,max):(int)Math.Clamp((sell?long.MaxValue-gold:gold)/price,0L,Math.Max(0,max));
    }
    static void AddTradeFeedback(SharedUi ui,string? feedback){
        if(string.IsNullOrWhiteSpace(feedback))return;
        ui.Hidden.Remove("alertBody");
        ui.Values["npc.alert"]=string.Join("\n",new[]{feedback,ui.Values.GetValueOrDefault("npc.alert")}.Where(s=>!string.IsNullOrWhiteSpace(s)));
        ui.Heights["alertBody"]=Math.Max(52,12+ui.Values["npc.alert"].Split('\n').Sum(t=>Math.Ceiling(t.Length/36d))*20);
    }
    static bool StaleMerchantTerms(string code)=>code.Trim().ToLowerInvariant() is
        "village_merchant_offer_changed" or "inventory_state_changed" or "gold_balance_changed" or
        "home_state_changed" or "home_layout_changed" or "home_floor_plan_content_mismatch" or
        "vendor_sale_terms_changed" or "vendor_sale_item_unavailable" or "vendor_sale_quantity_unavailable" or "inventory_item_changed";

    static Order CreateOrder(WorldActor actor,JsonNode cat,JsonNode item,int quantity,bool sell,bool plan){
        var merchant=actor.VillageNpc??throw new InvalidOperationException("Missing village merchant.");
        if(!VendorPath(actor).StartsWith(VillageApi+"/merchant/")||merchant.VillageId!=cat.Str("villageId")||
            merchant.OwnerUserId!=cat.Str("ownerUserId")||quantity<1||plan&&(sell||quantity!=1||item.Long("unitPrice")<0||item.Long("unitPrice")>cat.Long("characterGold"))||
            !plan&&quantity>VillageLimit(cat,item,sell,!sell&&merchant.DefinitionId=="npc.vendor.pet.hilda_nadir.v1"))
            throw new InvalidOperationException("Refresh the shop and check the quantity.");
        var req=plan?UnlockPlan(merchant,cat,item):VendorTradeRequest(actor,cat,item,quantity,sell);
        return new(actor,item,quantity,sell,plan,req);
    }

    static bool MatchesReceipt(Order order,JsonNode result){
        if(order.Plan)return result.Str("result")!=""&&result.Str("homeId")!=""&&result.Str("definitionKey")==order.Item.Str("definitionKey")&&
            result.Str("definitionKey")!=""&&result.Long("homeRowVersion")>=0;
        var receipt=result.At("receipt");
        return result.Bool("success")&&receipt.Str("receiptId")!=""&&receipt.Str(order.Key)==order.Item.Str(order.Key)&&
            result.Str("clientActionId").Equals(((JsonObject)order.Request.Body).Str("clientActionId"),StringComparison.OrdinalIgnoreCase)&&
            (order.PetShop&&!order.Selling||receipt.Int(order.Selling?"soldQuantity":"purchaseQuantity")==order.Quantity);
    }

    static async Task<MerchantResult> ExchangeOrder(GameApi client,string characterId,Order order,
        Func<Task<bool>> canSend,CancellationToken ct,bool sameTransaction=false){
        for(int attempt=0;;attempt++){
            ct.ThrowIfCancellationRequested();
            if(!await canSend())throw new InvalidOperationException("Move closer to the merchant and reopen the shop.");
            ct.ThrowIfCancellationRequested();
            string? rejection=null;string? message=null;bool confirmed=false,replay=false;
            try{
                var req=order.Request;
                var root=await client.SendAsync(req.Method,req.Path,req.Body,ct:ct);
                var value=root.At(req.ResultEnvelope!)??root;
                message=value.Str("message");
                if(value.At("success")!=null&&!value.Bool("success"))rejection=value.Str("resultCode");
                else confirmed=MatchesReceipt(order,value);
                replay=value.Bool("isReplay");
            }catch(ApiException ex) when(ex.Status==HttpStatusCode.Unauthorized){throw;}
            catch(ApiException ex) when((int)ex.Status is >=400 and <500 && ex.Status!=HttpStatusCode.RequestTimeout){
                rejection=ex.Code;message=ex.Message;
            }catch(Exception ex) when(!ct.IsCancellationRequested&&ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or ApiException){
                // The transaction may have committed. Only read state below.
            }
            ct.ThrowIfCancellationRequested();
            JsonNode cat,bag;
            try{
                var snapshots=await Task.WhenAll(FetchCatalogueAsync(client,order.Actor,false,ct),client.GetAsync(BagApi,ct));
                cat=snapshots[0];bag=snapshots[1];
                if(!bag.Str("characterId").Equals(characterId,StringComparison.OrdinalIgnoreCase)||bag.At("entries") is not JsonArray||
                    cat.Long("characterGold")<0||cat.Long("goldRowVersion")<0||cat.At("inventory").Long("rowVersion")<0)
                    throw new InvalidDataException("Incomplete merchant or inventory snapshot.");
            }catch(Exception ex) when(!ct.IsCancellationRequested){
                var state=confirmed?"Transaction confirmed.":rejection!=null?"Transaction rejected.":"Transaction unconfirmed. Check your bag and Gold before trading again.";
                throw new InvalidOperationException(state+" Refresh failed. Reopen the shop.",ex);
            }
            ct.ThrowIfCancellationRequested();
            if(confirmed){
                var fallback=order.Plan?"Floor plan unlocked. Your active plan is unchanged.":order.Selling?"Sale confirmed.":"Purchase confirmed.";
                return new(order,cat,bag,MerchantStep.Confirmed,string.IsNullOrWhiteSpace(message)?fallback:message,Replay:replay);
            }
            if(rejection==null)
                return new(order,cat,bag,MerchantStep.Uncertain,"No confirmed receipt. Your bag and Gold were refreshed. Check them before placing another order.");
            MerchantResult Catalogue(string text)=>new(order,cat,bag,MerchantStep.Catalogue,text);
            // A generic 409 triggers a refresh but is insufficient to authorize
            // a second mutation. Pet purchases always return to Hilda's list.
            if(sameTransaction||!StaleMerchantTerms(rejection)||order.PetShop&&!order.Selling)
                return Catalogue(string.IsNullOrWhiteSpace(message)?"Transaction declined. The shop has been refreshed.":message);
            if(attempt>0&&!order.PetShop)return Catalogue("The shop changed again. Select the item again to review the latest terms.");
            var matches=cat.Rows(order.List).Where(i=>i.Str(order.Key)==order.Item.Str(order.Key)).Take(2).ToArray();
            if(matches.Length!=1)return Catalogue("That item is no longer available.");
            var fresh=matches[0];
            if(order.Selling?(!cat.Bool("canSell")||!fresh.Bool("canSell")):
               (!cat.Bool("isOwner")||!cat.Bool("canPurchase")||!fresh.Bool("canPurchase")||
                order.Plan&&(fresh.Bool("isUnlocked")||cat.Long("homeRowVersion")<=0)))
                return Catalogue("That transaction is no longer available.");
            var limit=VillageLimit(cat,fresh,order.Selling,false);
            if(limit==0)return Catalogue("The available quantity or Gold balance changed. Review the refreshed shop.");
            int quantity=Math.Min(order.Quantity,limit);
            if(attempt>0||quantity!=order.Quantity||fresh.Long(order.Price)!=order.Item.Long(order.Price)||
                fresh.Int("grantedQuantity",1)!=order.Item.Int("grantedQuantity",1)||fresh.Bool("isHousingBacked")!=order.Item.Bool("isHousingBacked")||
                new[]{"itemDefinitionId","definitionKey","currencyType","bindingRule","requiredAccountLevel","requiredCharacterLevel","contentHash"}.Any(k=>fresh.Str(k)!=order.Item.Str(k)))
                return new(order,cat,bag,MerchantStep.Review,order.Plan?"The floor plan offer changed. Review it before unlocking.":"The terms changed. Review the new quantity and price before confirming.",fresh,quantity);
            // Explicitly rejected, still eligible, identical terms. New server
            // versions require a new action ID. Only one such retry is allowed.
            order=CreateOrder(order.Actor,cat,fresh,quantity,order.Selling,order.Plan);
        }
    }

    async Task RunVillageOrder(WorldActor actor,JsonNode cat,JsonNode item,int quantity,bool sell,bool plan,Order? repeat=null){
        if(gameplayBusy||npcBusy||housingBusy||worldLifetime==null||npcTarget!=actor||!panels.TryGetValue("NPC",out var frame))return;
        if(preview){ShowInteractionNotice("Local preview. No purchases or sales are made.");return;}
        int gen=worldGeneration;var ct=worldLifetime.Token;
        bool Current()=>gen==worldGeneration&&!ct.IsCancellationRequested&&npcTarget==actor&&panels.GetValueOrDefault("NPC")==frame;
        gameplayBusy=true;
        try{
            var order=repeat??CreateOrder(actor,cat,item,quantity,sell,plan);
            NpcStatus("Checking the transaction with the merchant.");
            var result=await ExchangeOrder(api!,MyCharacterId,order,async()=>Current()&&await NpcReachAsync(actor,ct)&&Current(),ct,repeat!=null);
            if(gen!=worldGeneration||ct.IsCancellationRequested)return;
            ApplyGold(result.Catalogue.Long("characterGold"));
            if(result.Step==MerchantStep.Confirmed&&!result.Replay)PlayGameplayCue(result.Order.Request,new JsonObject());
            try{await RefreshGameplayAsync(gen,ct,null,result.Bag);}
            catch(Exception) when(gen==worldGeneration&&!ct.IsCancellationRequested){
                // A secondary character or ability read cannot change a receipt.
                if(panels.ContainsKey("Inventory")){
                    panelData["Inventory"]=result.Bag;RenderInventory(result.Bag);
                }
                ShowInteractionNotice("The shop and bag refreshed. Reopen your character or ability windows to update them.");
            }
            if(Current())PresentMerchantResult(result);
            else if(gen==worldGeneration)ShowInteractionNotice(result.Message);
        }catch(Exception ex) when(!ct.IsCancellationRequested){
            if(gen!=worldGeneration)return;
            ClosePanel("Inventory");
            if(Current())NpcStatus(ex.Message);else ShowInteractionNotice(ex.Message);
        }catch(Exception) when(ct.IsCancellationRequested){}
        finally{if(gen==worldGeneration)gameplayBusy=false;}
    }

    void PresentMerchantResult(MerchantResult result){
        var order=result.Order;var cat=result.Catalogue;var actor=order.Actor;
        switch(result.Step){
            case MerchantStep.Uncertain:
                NpcStatus(result.Message,repeatOrder:order.PetShop?null:()=>_=RunVillageOrder(actor,cat,order.Item,order.Quantity,order.Selling,order.Plan,order),
                    browse:()=>RenderVendor(actor,cat,order.Selling,result.Message));break;
            case MerchantStep.Review:
                if(order.Plan)RenderPlanOffer(actor,cat,result.Updated!,result.Message);
                else RenderTrade(actor,cat,result.Updated!,order.Selling,result.Quantity,result.Message);
                break;
            default:RenderVendor(actor,cat,order.Selling,result.Message);break;
        }
    }
}
