using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private static string VendorPath(WorldActor actor)=>actor.VillageNpc?.DefinitionId switch{"npc.vendor.furniture.v1"=>"/api/game/village/merchant/furniture","npc.vendor.pet.hilda_nadir.v1"=>"/api/game/village/merchant/pets",_=>GameplayActions.NpcPath(actor.Id)+"/merchant"};
    private async Task OpenNpcServiceAsync(bool recipes,bool sell=false)
    {
        if(npcBusy||gameplayBusy||npcTarget is not {} actor||worldLifetime==null||!panels.TryGetValue("NPC",out var frame))return;
        if(!recipes && run!=null){run.Shop(actor,"winter:shop");return;}
        int gen=worldGeneration;var ct=worldLifetime.Token;npcBusy=true;NpcStatus(recipes?"Loading recipes.":"Loading shop.");
        try{
            if(!await NpcReachAsync(actor,ct))throw new InvalidOperationException("Move closer to the NPC and try again.");
            JsonNode cat=await LoadNpcCatalogueAsync(actor,recipes,ct);
            if(gen==worldGeneration&&panels.TryGetValue("NPC",out var current)&&ReferenceEquals(current,frame)){if(recipes)RenderTrainer(actor,cat);else if(actor.VillageNpc?.DirectService==true)VendorGreeting(actor,cat);else RenderVendor(actor,cat,sell);}
        }catch(OperationCanceledException){}catch(Exception ex){if(gen==worldGeneration&&panels.TryGetValue("NPC",out var current)&&ReferenceEquals(current,frame))NpcStatus(ex.Message,true);}
        finally{if(gen==worldGeneration)npcBusy=false;}
    }
    private async Task<JsonNode> LoadNpcCatalogueAsync(WorldActor actor,bool recipes,CancellationToken ct)
    {
        if(preview)return JsonNode.Parse(recipes?"""{"professionId":"blacksmithing","currentProfessionLevel":5,"recipes":[{"recipeDefinitionId":"preview-recipe","name":"Iron bar","description":"Smelt iron ore.","requiredProfessionLevel":1,"canTrain":true}]}""":"""{"characterGold":500,"goldRowVersion":1,"inventory":{"rowVersion":1},"canSell":true,"offers":[{"offerKey":"preview-offer","offerVersionToken":"preview","displayName":"Major Healing Tonic","description":"Restores health.","iconKey":"inv_major_healing_tonic","unitPrice":20,"maximumPurchaseQuantity":10,"currencyType":"Gold"}],"sellItems":[{"inventoryItemId":"preview-ore","displayName":"Copper Ore","iconKey":"inv_copper_ore","eligibleQuantity":5,"quantity":5,"unitSellPrice":4,"canSell":true,"currencyType":"Gold"}]}""")!;
        return await FetchCatalogueAsync(api!,actor,recipes,ct);
    }
    static async Task<JsonNode> FetchCatalogueAsync(GameApi client,WorldActor actor,bool recipes,CancellationToken ct){
        string path=recipes?GameplayActions.NpcPath(actor.Id)+"/recipes":VendorPath(actor);
        bool village=path.StartsWith("/api/game/village/");
        if(village)path+="?ownerUserId="+Uri.EscapeDataString(actor.VillageNpc!.OwnerUserId);
        var root=await client.GetAsync(path,ct);var cat=root.At(village?"merchant":"catalogue")??root;
        if(village&&(cat.Str("ownerUserId")!=actor.VillageNpc!.OwnerUserId||cat.Str("villageId")!=actor.VillageNpc.VillageId||
            cat.At("merchant").Str("npcDefinitionId",actor.VillageNpc.DefinitionId)!=actor.VillageNpc.DefinitionId))throw new InvalidOperationException("The server returned a different village vendor.");
        return cat;
    }
    private async Task RefreshNpcServiceAsync(WorldActor actor,bool recipes,bool sell)
    {
        if(worldLifetime==null||npcTarget!=actor||!panels.TryGetValue("NPC",out var frame))return;int gen=worldGeneration;
        var cat=await LoadNpcCatalogueAsync(actor,recipes,worldLifetime.Token);
        if(gen!=worldGeneration||!panels.TryGetValue("NPC",out var current)||!ReferenceEquals(frame,current))return;
        if(recipes)RenderTrainer(actor,cat);else RenderVendor(actor,cat,sell);
    }
    void VendorGreeting(WorldActor actor,JsonNode cat){
        var npc=cat.At("merchant")?.DeepClone()??new JsonObject();
        npc["isLanding"]=true;
        npc["role"]=npc.Str("role",actor.Npc?.Role??"Merchant").Replace('_',' ');
        npc["speakerText"]=npc.Str("description") is {Length:>0} intro?intro:"Welcome. Would you like to see my wares?";
        RenderNpcTalk(npc,()=>RenderVendor(actor,cat,false));
    }
    static int FreeVillageSlots(JsonNode cat){
        var inventory=cat.At("inventory");
        return inventory.At("emptySlots") is JsonArray slots?slots.Select(v=>int.TryParse(v?.ToString(),out int i)?i:-1)
            .Where(i=>i>=0&&i<inventory.Int("capacitySlots",24)).Distinct().Count():0;
    }
    static string? PetBlock(JsonNode cat,JsonNode item){
        if(item.Bool("isEquipped"))return "Currently Equipped";
        if(item.Bool("isOwned"))return "Already Owned";
        if(FreeVillageSlots(cat)==0)return "Bag Full";
        var missing=item.Long("unitPrice")-cat.Long("characterGold");
        if(missing>0)return $"Need {missing:N0} Gold More";
        return cat.Bool("canPurchase")&&item.Bool("canPurchase")?null:"Currently Unavailable";
    }
    System.Windows.Media.ImageSource? MerchantArt(WorldActor actor,JsonNode item)=>
        (actor.VillageNpc?.DirectService==true||item.Str("itemDefinitionId").StartsWith("item.home.furniture.",StringComparison.Ordinal))&&catalog.Art(IndoorScene.DecorArt(item).Str("key")) is {} art?art:ItemArt("NPC",item);
    private void RenderVendor(WorldActor actor,JsonNode cat,bool sell,string? feedback=null)
    {
        sell=sell&&cat.Bool("canSell");const string doc="Npcs.editor.json";bool village=actor.VillageNpc?.DirectService==true,pet=actor.VillageNpc?.DefinitionId=="npc.vendor.pet.hilda_nadir.v1";
        string role=village?(!cat.Bool("isOwner")&&!cat.Bool("canPurchase")?"Guest browsing":pet?"Companion Keeper":"Housing"):actor.Npc?.Role??"Vendor";
        var ui=NpcUi(actor.Name,role,"Vendor");
        bool mixed=cat.At("frostlightBalance")!=null || cat.At("tokenBalance")!=null &&
            cat.Rows("offers").Any(o=>o.Str("currencyType").Equals("gold",StringComparison.OrdinalIgnoreCase));
        var tokens=cat.At("tokenBalance")!=null?cat.Long("tokenBalance"):cat.Long("frostlightBalance");
        ui.Values["npc.balance"]=mixed?$"{cat.Long("characterGold"):N0} Gold   ·   {tokens:N0} Frostlight Tokens":cat.At("tokenBalance")!=null?$"{cat.Long("tokenBalance"):N0} Frostlight Tokens":village?$"{cat.Long("characterGold"):N0} Gold     ·     {FreeVillageSlots(cat)} bag slots open":$"{cat.Long("characterGold"):N0} Gold";ui.Selected.Add(sell?"npc.sell":"npc.buy");ui.Actions["npc.buy"]=()=>RenderVendor(actor,cat,false);EnableAction(ui,"npc.sell","Sell",cat.Bool("canSell"),()=>RenderVendor(actor,cat,true));
        ui.Values["npc.back"]="Back to NPC";ui.Actions["npc.back"]=()=>{if(village)VendorGreeting(actor,cat);else _=RequestNpcAsync(null,null,true,null);};
        var products=cat.Rows(sell?"sellItems":"offers").Concat(!sell?cat.Rows("pets").Concat(cat.Rows("furniture")).Concat(cat.Rows("floorPlans")):[]).ToArray();var rows=new List<JsonNode>();
        if(products.Length==0)feedback=string.Join("\n",new[]{feedback,sell?"Nothing eligible to sell.":"No offers available."}.Where(s=>!string.IsNullOrEmpty(s)));
        if(!string.IsNullOrEmpty(feedback)){
            rows.Add(catalog.Node(doc,"shopMessageBody")!);ui.Values["npc.message"]=feedback;
            ui.Heights["shopMessageBody"]=Math.Max(38,12+feedback.Split('\n').Sum(s=>Math.Max(1,Math.Ceiling(s.Length/38d)))*20);
        }
        for(int i=0;i<products.Length;i++){
            var item=products[i];string suffix=".runtime."+i;
            if(!sell&&actor.VillageNpc?.DefinitionId=="npc.vendor.furniture.v1"&&item.Parent==cat.At("floorPlans")){
                bool canBuy=cat.Bool("isOwner")&&cat.Bool("canPurchase")&&item.Bool("canPurchase")&&!item.Bool("isUnlocked")&&cat.Long("homeRowVersion")>0;
                rows.Add(RepeatNode(doc,"stock0",suffix,ui,canBuy?()=>RenderPlanOffer(actor,cat,item):null));
                ui.Images["npc.icon.0"+suffix]=catalog.Art("hud_gui_home");
                ui.Values["npc.item.0"+suffix]=item.Str("displayName");
                ui.Values["npc.note.0"+suffix]=item.Bool("isActive")?"Active plan":item.Bool("isUnlocked")?"Unlocked":canBuy?$"Floor plan  ·  {item.Int("floorCount",1)} floors":"Browse only";
                ui.Values["npc.price.0"+suffix]=$"{item.Long("unitPrice"):N0} Gold";
                continue;
            }
            bool eligible=sell?item.Bool("canSell"):(!item.Bool("isOwned")&&(item.At("canPurchase")==null||item.Bool("canPurchase"))&&(cat.At("canPurchase")==null||cat.Bool("canPurchase")));
            if(village)eligible=sell?cat.Bool("canSell")&&item.Bool("canSell")&&item.Int("eligibleQuantity")>0:
                pet||cat.Bool("isOwner")&&cat.Bool("canPurchase")&&item.Bool("canPurchase");
            rows.Add(RepeatNode(doc,"stock0",suffix,ui,eligible?()=>RenderTrade(actor,cat,item,sell,1):null));
            ui.Images["npc.icon.0"+suffix]=MerchantArt(actor,item);ui.Values["npc.item.0"+suffix]=item.Str("displayName");ui.Values["npc.note.0"+suffix]=village&&!sell?
                (pet?PetBlock(cat,item)??"Companion":eligible?$"Furnishing  ·  {item.Int("characterInventoryQuantity")} owned":"Browse only"):eligible?(sell?$"Available: {item.Int("eligibleQuantity")}":item.Str("rarity")):(item.Bool("isOwned")?"Owned":"Unavailable");ui.Values["npc.price.0"+suffix]=$"{item.Num(sell?"unitSellPrice":"unitPrice"):N0} {item.Str("currencyType","Gold")}";
        }
        ui.Collections["catalogue"]=()=>rows;ShowSharedPanel("NPC",ui);
    }
    static GameplayRequest UnlockPlan(VillageNpcIdentity npc,JsonNode cat,JsonNode item){
        if(npc.DefinitionId!="npc.vendor.furniture.v1"||!cat.Bool("isOwner")||npc.OwnerUserId!=cat.Str("ownerUserId")||!cat.Bool("canPurchase")||!item.Bool("canPurchase")||item.Bool("isUnlocked"))
            throw new InvalidOperationException("Refresh the furniture merchant before buying a floor plan.");
        string key=Uri.EscapeDataString(GameplayActions.Id(item,"offerKey"));
        return new(System.Net.Http.HttpMethod.Post,"/api/game/village/merchant/furniture/floor-plans/"+key+"/unlock",new{
            clientActionId=Guid.NewGuid(),ownerUserId=npc.OwnerUserId,npcDefinitionId=npc.DefinitionId,
            expectedOfferVersionToken=GameplayActions.Id(item,"offerVersionToken"),expectedHomeRowVersion=GameplayActions.Version(cat,"homeRowVersion"),
            expectedGoldRowVersion=GameplayActions.Version(cat,"goldRowVersion")},"floorPlanPurchase");
    }
    void RenderPlanOffer(WorldActor actor,JsonNode cat,JsonNode item,string? feedback=null){
        var ui=NpcUi(actor.Name,"Confirm purchase","Trade review");
        long price=item.Long("unitPrice"),gold=cat.Long("characterGold");
        ui.Images["npc.productArt"]=catalog.Art("hud_gui_home");ui.Values["npc.productName"]=item.Str("displayName");
        ui.Values["npc.unit"]=$"{price:N0} Gold";ui.Values["npc.description"]=item.Str("description");
        var terms=new List<string>{$"{item.Int("floorCount",1)} floors   ·   {item.Int("maximumOccupants")} occupants   ·   {item.Int("placementLimit")} placements"};
        if(item.At("requiredAccountLevel")!=null)terms.Add($"Account level {item.Int("requiredAccountLevel")} required");
        if(item.At("requiredCharacterLevel")!=null)terms.Add($"Character level {item.Int("requiredCharacterLevel")} required");
        ui.Values["npc.terms"]=string.Join("\n",terms);ui.Heights["termsBody"]=Math.Max(46,terms.Count*21+8);
        ui.Values["npc.limit"]="Account unlock";ui.Values["npc.amount"]="1";ui.Values["npc.total"]=$"Total   {price:N0} Gold";
        ui.Values["npc.remaining"]=gold<price?$"{gold:N0} Gold":$"{gold:N0} Gold    →    {gold-price:N0} Gold";
        ui.Values["npc.alert"]=gold<price?"Not enough Gold.":"Unlock only. Activate separately in Housing Management.";
        foreach(var id in new[]{"minus","plus","five","max"})ui.Hidden.Add(id);
        ui.Actions["npc.back"]=()=>RenderVendor(actor,cat,false);
        AddTradeFeedback(ui,feedback);
        EnableAction(ui,"npc.confirm","Unlock",price>=0&&price<=gold,()=>_=RunVillageOrder(actor,cat,item,1,false,true));
        ShowSharedPanel("NPC",ui);
    }
    private void RenderTrade(WorldActor actor,JsonNode cat,JsonNode item,bool sell,int quantity,string? feedback=null)
    {
        var ui=NpcUi(actor.Name,actor.Npc?.Role??"Vendor","Trade review");int max=Math.Max(1,item.Int(sell?"eligibleQuantity":"maximumPurchaseQuantity",1));decimal unit=decimal.TryParse(item.Str(sell?"unitSellPrice":"unitPrice"),out var price)?price:0;decimal gold=decimal.TryParse(cat.Str("characterGold"),out var g)?g:0;
        bool village=actor.VillageNpc?.DirectService==true;
        bool pet=!sell&&actor.VillageNpc?.DefinitionId=="npc.vendor.pet.hilda_nadir.v1";
        bool seasonal=cat.At("tokenBalance")!=null;
        bool tokenPrice=!sell && item.Str("currencyType").ToLowerInvariant() is "tokens" or "frostlight" or "frostlight tokens";
        if(tokenPrice)gold=cat.Long(seasonal?"tokenBalance":"frostlightBalance");
        if(!village&&!sell&&unit>0)max=Math.Max(1,(int)Math.Min(max,Math.Floor(gold/unit)));
        int limit=village?VillageLimit(cat,item,sell,pet):max;
        if(village)max=Math.Max(1,limit);
        quantity=Math.Clamp(quantity,1,max);decimal total=unit*quantity;string currency=tokenPrice?"Tokens":"Gold";
        ui.Images["npc.productArt"]=MerchantArt(actor,item);ui.Values["npc.productName"]=item.Str("displayName");ui.Values["npc.unit"]=$"{unit:N0} {currency} each";ui.Values["npc.description"]=item.Str("description");ui.Values["npc.terms"]=sell?"Sell from your bag":$"Receives {item.Int("grantedQuantity",1)} per purchase";ui.Values["npc.alert"]=!sell&&total>gold?$"Not enough {currency}.":"";if(ui.Values["npc.alert"]=="")ui.Hidden.Add("alertBody");
        ui.Values["npc.limit"]=$"Quantity (up to {max})";ui.Values["npc.amount"]=quantity.ToString();ui.Values["npc.total"]=$"Total: {total:N0} {currency}";ui.Values["npc.remaining"]=tokenPrice?(total>gold?$"{gold:N0} Tokens":$"{gold:N0} Tokens → {gold-total:N0} Tokens"):total>gold&&!sell?$"{gold:N0} Gold":$"{gold:N0} Gold → {(sell?gold+total:gold-total):N0} Gold";
        if(seasonal)ui.Values["npc.terms"]=$"{item.Int("grantedQuantity",1)} per pack. Full bag? Check your mail.";
        var block=pet?PetBlock(cat,item):null;
        if(village&&!sell)ui.Values["npc.terms"]=pet?"This companion goes into your bag. Equip it to change your active pet.":$"{FreeVillageSlots(cat)} bag slots open";
        if(block!=null){ui.Hidden.Remove("alertBody");ui.Values["npc.alert"]=block;}
        if(village&&sell){
            ui.Values["npc.terms"]=$"{item.Int("eligibleQuantity")} available   ·   {item.Num("resaleBasisPoints")/100:0.##}% resale on {item.Long("purchaseValue"):N0} Gold";
            if(item.Bool("isHousingBacked")){
                ui.Hidden.Remove("alertBody");ui.Values["npc.alert"]="Selling permanently removes the linked Home furnishing ownership.";
            }
        }
        if(village&&max==1)foreach(var id in new[]{"minus","plus","five","max"})ui.Hidden.Add(id);
        if(village){
            ui.Values["npc.role"]=sell?"Confirm sale":"Confirm purchase";
            ui.Values["npc.total"]=(sell?"You receive ":"You pay ")+$"{total:N0} Gold";
            ui.Values["npc.remaining"]=limit==0?$"{gold:N0} Gold":$"{gold:N0} Gold    →    {(sell?gold+total:gold-total):N0} Gold";
        }
        AddTradeFeedback(ui,feedback);
        void Change(long q)=>RenderTrade(actor,cat,item,sell,(int)Math.Clamp(q,1,max),feedback);
        ui.Actions["npc.minus"]=()=>Change(quantity-1);ui.Actions["npc.plus"]=()=>Change(quantity+1L);ui.Actions["npc.five"]=()=>Change(quantity+5L);ui.Actions["npc.max"]=()=>Change(max);ui.Actions["npc.back"]=()=>RenderVendor(actor,cat,sell);
        if(village&&max>1){
            EnableAction(ui,"npc.minus","−",quantity>1,()=>Change(quantity-1));
            EnableAction(ui,"npc.plus","+",quantity<max,()=>Change(quantity+1L));
            EnableAction(ui,"npc.five","+5",quantity<max,()=>Change(quantity+5L));
            EnableAction(ui,"npc.max","Max",quantity<max,()=>Change(max));
        }
        if(seasonal){
            if(quantity==1)ui.Disabled.Add("npc.minus");
            if(quantity>=max)foreach(var button in new[]{"npc.plus","npc.five","npc.max"})ui.Disabled.Add(button);
            string order=item.Str("offerVersionToken");
            EnableAction(ui,"npc.confirm","Buy",!sell&&total<=gold&&order.StartsWith("winter:order:",StringComparison.Ordinal),()=>run?.Shop(actor,quantity==1?order:$"{order}:{quantity}"));
        }
        else if(village)EnableAction(ui,"npc.confirm",sell?"Sell":"Buy",limit>0&&block==null,()=>_=RunVillageOrder(actor,cat,item,quantity,sell,false));
        else EnableAction(ui,"npc.confirm",sell?"Sell":"Buy",sell||total<=gold,()=>_=RunGameplayAsync(()=>VendorTradeRequest(actor,cat,item,quantity,sell),()=>RefreshNpcServiceAsync(actor,false,sell),actor));
        ShowSharedPanel("NPC",ui);
    }
    private static GameplayRequest VendorTradeRequest(WorldActor actor,JsonNode cat,JsonNode item,int quantity,bool sell)
    {
        string path=VendorPath(actor);if(!path.StartsWith("/api/game/village/"))return GameplayActions.Trade(path,cat,item,quantity,sell);
        var identity=actor.VillageNpc!;
        if(identity.OwnerUserId!=cat.Str("ownerUserId")||quantity<1||
           (sell?(!cat.Bool("canSell")||!item.Bool("canSell")||quantity>item.Int("eligibleQuantity")):
            path.EndsWith("/pets")?(quantity!=1||PetBlock(cat,item)!=null):
            (!cat.Bool("isOwner")||!cat.Bool("canPurchase")||!item.Bool("canPurchase")||quantity>item.Int("maximumPurchaseQuantity",1))))
            throw new InvalidOperationException("Refresh the village merchant before trading.");
        var b=new JsonObject{["clientActionId"]=Guid.NewGuid().ToString(),["ownerUserId"]=identity.OwnerUserId,["npcDefinitionId"]=identity.DefinitionId,["expectedGoldRowVersion"]=GameplayActions.Version(cat,"goldRowVersion"),["expectedInventoryRowVersion"]=GameplayActions.Version(cat.At("inventory"),"rowVersion")};
        if(sell){b["inventoryItemId"]=GameplayActions.Id(item,"inventoryItemId");b["sellQuantity"]=quantity;b["expectedSellVersionToken"]=GameplayActions.Id(item,"sellVersionToken");b["expectedItemRowVersion"]=GameplayActions.Version(item,"itemRowVersion");}
        else{b["offerKey"]=GameplayActions.Id(item,"offerKey");b["expectedOfferVersionToken"]=GameplayActions.Id(item,"offerVersionToken");if(path.EndsWith("furniture"))b["purchaseQuantity"]=quantity;}
        return new(System.Net.Http.HttpMethod.Post,path+(sell?"/sell":"/purchase"),b,sell?"sale":"purchase");
    }
    private void RenderTrainer(WorldActor actor,JsonNode cat)
    {
        const string doc="Npcs.editor.json";var ui=NpcUi(actor.Name,actor.Npc?.Role??"Trainer","Recipe training");var rows=new List<JsonNode>{catalog.Node(doc,"trainingMessageBody")!};
        ui.Values["npc.message"]=$"{cat.Str("professionId")} • Level {cat.Int("currentProfessionLevel")}";int i=0;
        foreach(var recipe in cat.Rows("recipes")){
            string suffix=".runtime."+i++;foreach(var template in new[]{"recipe0","requirements0Body","learn0"})rows.Add(RepeatNode(doc,template,suffix,ui));
            ui.Values["npc.recipe.0"+suffix]=recipe.Str("name");ui.Values["npc.requirements.0"+suffix]=$"Level {recipe.Int("requiredProfessionLevel",1)} • {recipe.Str("description")}";string label=recipe.Bool("isLearned")?"Learned":recipe.Bool("canTrain")?"Train recipe":"Requirements not met";
            EnableAction(ui,"npc.learn.0"+suffix,label,recipe.Bool("canTrain")&&!recipe.Bool("isLearned"),()=>_=RunGameplayAsync(()=>GameplayActions.Train(actor.Id,recipe),()=>RefreshNpcServiceAsync(actor,true,false),actor));
        }
        ui.Collections["lessons"]=()=>rows;ui.Values["npc.back"]="Back to NPC";ui.Actions["npc.back"]=()=>_=RequestNpcAsync(null,null,true,null);ShowSharedPanel("NPC",ui);
    }
}
