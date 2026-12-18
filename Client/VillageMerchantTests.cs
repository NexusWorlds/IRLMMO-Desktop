using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckMerchantRecovery(WorldActor furniture,WorldActor hilda,Action<string,int,int> render,
        Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        if(!preview)throw new InvalidOperationException("Local fixtures only.");
        furniture=furniture with{Name="Furniture Merchant",Npc=furniture.Npc! with{Role="Housing"}};
        hilda=hilda with{Npc=hilda.Npc! with{Role="Companion Keeper"}};
        var initial=JsonNode.Parse("""
        {"ownerUserId":"owner","isOwner":true,"canPurchase":true,"canSell":true,"characterGold":1000,"goldRowVersion":2,
         "inventory":{"emptySlots":[0,1,2],"rowVersion":3},"homeRowVersion":4,"homeId":"home",
         "furniture":[{"displayName":"Simple Bed","itemDefinitionId":"item.home.furniture.simple_bed","offerKey":"bed",
           "description":"A simple wooden bed.","offerVersionToken":"old","unitPrice":100,"maximumPurchaseQuantity":6,"stackLimit":10,"canPurchase":true}],
         "pets":[{"displayName":"Bat","offerKey":"bat","iconKey":"companion.pet.bat","offerVersionToken":"old","unitPrice":100,"canPurchase":true}],
         "floorPlans":[{"displayName":"Expanded Cottage","offerKey":"expanded","definitionKey":"expanded","floorCount":2,"description":"A larger home for your account.","offerVersionToken":"old",
           "unitPrice":500,"maximumOccupants":5,"placementLimit":60,"canPurchase":true}],
         "sellItems":[{"displayName":"Simple Bed","itemDefinitionId":"item.home.furniture.simple_bed","inventoryItemId":"mine",
           "unitSellPrice":50,"eligibleQuantity":4,"purchaseValue":100,"resaleBasisPoints":5000,"stackLimit":10,"isHousingBacked":true,
           "canSell":true,"itemRowVersion":5,"sellVersionToken":"old"}]}
        """)!;
        initial["villageId"]=furniture.VillageNpc!.VillageId;
        var fresh=initial.DeepClone();
        fresh["characterGold"]=700;fresh["goldRowVersion"]=12;fresh["inventory"]!["rowVersion"]=13;fresh["homeRowVersion"]=14;
        foreach(var list in new[]{"furniture","pets","floorPlans"})fresh.Rows(list).First()["offerVersionToken"]="new";
        var sale=fresh.Rows("sellItems").First();sale["itemRowVersion"]=15;sale["sellVersionToken"]="new";
        var offer=fresh.Rows("furniture").First();
        var plan=fresh.Rows("floorPlans").First();
        var requests=new List<JsonNode>();int catalogues=0,bags=0;
        string scenario="";Order current=null!;
        void Require(bool ok,string why){if(!ok)throw new InvalidOperationException("Merchant "+scenario+" / "+why);}
        var handler=new SelfTest.FakeHandler{Handle=async req=>{
            string path=req.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""");
            if(req.Method==HttpMethod.Get){
                if(path==BagApi){
                    bags++;
                    if(scenario=="refresh failure")throw new HttpRequestException("Bag unavailable");
                    return SelfTest.Json("""{"characterId":"tester","grid":{"rowVersion":13},"entries":[{"quantity":1}]}""");
                }
                Require(path==VendorPath(current.Actor)&&req.RequestUri.Query=="?ownerUserId=owner","wrong refresh scope");
                catalogues++;
                var view=fresh.DeepClone();
                if(scenario=="stable"&&requests.Count==2)view.Rows("furniture").First()["characterInventoryQuantity"]=3;
                if(current.PetShop){view.AsObject().Remove("furniture");view.AsObject().Remove("floorPlans");}
                else view.AsObject().Remove("pets");
                return SelfTest.Json(new JsonObject{["merchant"]=view}.ToJsonString());
            }
            Require(req.Method==HttpMethod.Post&&path==current.Request.Path,"wrong mutation");
            var body=JsonNode.Parse(await req.Content!.ReadAsStringAsync())!;
            requests.Add(body);
            if(scenario=="lost"||scenario=="refresh failure")throw new HttpRequestException("Lost after commit");
            if(scenario=="timeout")throw new TaskCanceledException("Response timeout");
            if(scenario=="malformed")return SelfTest.Json("{}");
            if(scenario=="unknown conflict")return new HttpResponseMessage(HttpStatusCode.Conflict){Content=new StringContent("""{"error":"other_conflict"}""")};
            if(scenario=="twice"||requests.Count==1&&scenario!="replay"){
                var code=current.Selling?"vendor_sale_terms_changed":"village_merchant_offer_changed";
                return new HttpResponseMessage(HttpStatusCode.Conflict){Content=new StringContent(new JsonObject{["error"]=code}.ToJsonString())};
            }
            if(current.Plan)return SelfTest.Json("""{"floorPlanPurchase":{"homeId":"home","result":"unlocked","definitionKey":"expanded","homeRowVersion":15}}""");
            var receipt=new JsonObject{["receiptId"]="receipt",[current.Key]=current.Item.Str(current.Key),
                [current.Selling?"soldQuantity":"purchaseQuantity"]=current.Quantity};
            var value=new JsonObject{["clientActionId"]=body.Str("clientActionId"),["receipt"]=receipt,
                ["success"]=true,["isReplay"]=scenario=="replay",["message"]="Transaction recorded."};
            return SelfTest.Json(new JsonObject{[current.Request.ResultEnvelope!]=value}.ToJsonString());
        }};
        using var client=new GameApi("https://test.invalid",handler,"offline-village");
        await client.LoginAsync("test@example.invalid","fixture");
        async Task<MerchantResult> Run(string name,string list="furniture",bool pet=false,Order? repeat=null){
            scenario=name;requests.Clear();bags=catalogues=0;
            npcTarget=pet?hilda:furniture;
            current=repeat??CreateOrder(npcTarget,initial,initial.Rows(list).First(),list is "pets" or "floorPlans"?1:3,list=="sellItems",list=="floorPlans");
            var result=await ExchangeOrder(client,"tester",current,()=>Task.FromResult(true),default,repeat!=null);
            Require(catalogues==requests.Count&&bags==requests.Count&&result.Catalogue.Long("characterGold")==700&&result.Bag.At("grid").Long("rowVersion")==13,"incomplete refresh");
            return result;
        }
        void Capture(string name,MerchantResult result){
            PresentMerchantResult(result);
            render("smoke-merchant-"+name+".png",1440,900);
        }
        void Retried(MerchantResult result){
            Require(requests.Count==2&&result.Step==MerchantStep.Confirmed&&requests[0].Str("clientActionId")!=requests[1].Str("clientActionId")&&
                requests[1].Long("expectedGoldRowVersion")==12&&requests[1].Str("ownerUserId")=="owner","retry identity");
        }
        var success=await Run("stable");
        Retried(success);
        Require(requests[1].Long("expectedInventoryRowVersion")==13&&requests[1].Str("expectedOfferVersionToken")=="new"&&requests[1].Int("purchaseQuantity")==3,"furniture revisions");

        Capture("refreshed",success);
        offer["maximumPurchaseQuantity"]=2;
        Require((await Run("reduced purchase")).Step==MerchantStep.Review&&requests.Count==1,"quantity silently reduced");
        offer["maximumPurchaseQuantity"]=6;
        offer["unitPrice"]=150;
        var changed=await Run("changed price");
        Require(requests.Count==1&&changed.Step==MerchantStep.Review&&changed.Updated.Long("unitPrice")==150,"price requires review");
        Capture("price",changed);
        var labels=descendants(panelHosts["NPC"]).OfType<TextBlock>().Select(t=>t.Text).ToArray();
        Require(labels.Contains("You pay 450 Gold")&&labels.Any(t=>t.Contains("terms changed")),"fresh review values");
        offer["unitPrice"]=100;offer["canPurchase"]=false;
        Require((await Run("removed permission")).Step==MerchantStep.Catalogue&&requests.Count==1,"lost permission retried");
        offer["canPurchase"]=true;
        foreach(var pet in new[]{false,true}){
            var stable=await Run("stable sale","sellItems",pet);
            Retried(stable);
            Require(requests[1].Long("expectedInventoryRowVersion")==13&&requests[1].Long("expectedItemRowVersion")==15&&
                requests[1].Str("expectedSellVersionToken")=="new"&&requests[1].Int("sellQuantity")==3,"sale revisions");
        }
        sale["eligibleQuantity"]=2;
        var reduced=await Run("quantity","sellItems");
        Require(reduced.Step==MerchantStep.Review&&requests.Count==1&&reduced.Quantity==2,"reduced sale requires consent");
        Capture("sale",reduced);
        sale["eligibleQuantity"]=4;sale["unitSellPrice"]=20;
        Require((await Run("pet merchant sale price","sellItems",true)).Step==MerchantStep.Review&&requests.Count==1,"changed resale value accepted");
        sale["unitSellPrice"]=50;
        Retried(await Run("floor plan","floorPlans"));
        Require(requests[1].Long("expectedHomeRowVersion")==14&&requests[1].Str("expectedOfferVersionToken")=="new"&&requests[1].At("expectedInventoryRowVersion")==null,"home revisions");
        plan["unitPrice"]=550;
        var updatedPlan=await Run("plan price","floorPlans");
        Require(updatedPlan.Step==MerchantStep.Review&&requests.Count==1,"plan price requires review");
        Capture("plan",updatedPlan);
        Require((await Run("pet","pets",true)).Step==MerchantStep.Catalogue&&requests.Count==1,"pet buy repeated");
        Require((await Run("twice")).Step==MerchantStep.Catalogue&&requests.Count==2,"second conflict repeated");
        Require((await Run("unknown conflict")).Step==MerchantStep.Catalogue&&requests.Count==1,"unknown refusal retried");
        foreach(var mode in new[]{"timeout","malformed","lost"}){
            var unknown=await Run(mode);
            Require(unknown.Step==MerchantStep.Uncertain&&requests.Count==1,"ambiguous purchase repeated");
            if(mode!="lost")continue;
            Capture("uncertain",unknown);
            var first=requests.Single();
            var replay=await Run("replay",repeat:unknown.Order);
            Require(replay.Replay&&replay.Step==MerchantStep.Confirmed&&JsonNode.DeepEquals(first,requests.Single()),"manual retry changed the original request");
        }
        bool failed=false;
        try{await Run("refresh failure");}catch(InvalidOperationException ex) when(ex.InnerException is HttpRequestException){
            failed=true;NpcStatus(ex.Message);render("smoke-merchant-failed.png",1440,900);
        }
        Require(failed&&requests.Count==1&&!descendants(panelHosts["NPC"]).OfType<Button>().Any(b=>Equals(b.Content,"Buy")),"stale buy left open");
    }
}
