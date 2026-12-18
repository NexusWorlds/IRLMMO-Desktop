using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static JsonObject PreviewOccupant(VillageOverlay site,string character)=>new(){
        ["occupantId"]="fixture",["villageId"]=site.Id,["homeId"]=site.HomeId,["characterId"]=character,
        ["localXCm"]=0,["localYCm"]=0,["stateVersion"]=4,["movementSequence"]=8,["facingDegrees"]=0
    };
    static bool SameArt(ImageSource? actual,System.Windows.Media.Imaging.BitmapSource? expected){
        if(actual is not System.Windows.Media.Imaging.BitmapSource bitmap||expected==null||
           bitmap.PixelWidth!=expected.PixelWidth||bitmap.PixelHeight!=expected.PixelHeight||bitmap.Format!=expected.Format)return false;
        int stride=(bitmap.PixelWidth*bitmap.Format.BitsPerPixel+7)/8;
        var pixels=new byte[stride*bitmap.PixelHeight];var other=new byte[pixels.Length];
        bitmap.CopyPixels(pixels,stride,0);expected.CopyPixels(other,stride,0);
        return pixels.AsSpan().SequenceEqual(other);
    }
    void CheckProfessionRows(JsonNode data,Action<string,int,int> render){
        var rows=new JsonArray();
        foreach(var (name,tool) in new[]{("Herbalism","sickle"),("Mining","pickaxe"),("Skinning","skinning_knife"),("Alchemy","alchemy_kit"),("Blacksmithing","blacksmith_hammer"),("Leatherworking","leatherworking_knife"),("Tailoring","tailoring_kit")}){
            rows.Add(new JsonObject{["professionName"]=name,["professionId"]=name.ToLowerInvariant(),["category"]=rows.Count<3?"gathering":"crafting",
                ["basicToolItemDefinitionId"]="tool.profession."+tool+".basic",["isUnlocked"]=name=="Mining",["hasBasicTool"]=true,["level"]=12,["tier"]=2,
                ["experienceIntoCurrentLevel"]=200,["experienceNeededWithinCurrentLevel"]=400});
        }
        data["professions"]=rows;RenderCharacter(data,3);render("smoke-professions.png",1440,900);
        var icons=new List<ImageSource>();
        void Visit(DependencyObject obj){
            if(obj is FrameworkElement e&&e.Tag is string id&&id.StartsWith("profession0Icon.runtime.")){
                if(VisualTreeHelper.GetChild(e,1) is not Image {Source:{} source})throw new InvalidOperationException("Missing profession tool "+id);
                icons.Add(source);
            }
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)Visit(VisualTreeHelper.GetChild(obj,i));
        }
        Visit(panelHosts["Character"]);
        if(icons.Count!=7||icons.Distinct().Count()!=7)throw new InvalidOperationException("Expected seven distinct profession icons.");
        foreach(var band in new[]{"Phone","Compact"}){
            var box=UiCatalog.Frame(catalog.Node("Character.editor.json","sheetAvatar")!,354,544,band)!.Value;
            if(Math.Abs(box.Left+box.Width/2-177)>.01)throw new InvalidOperationException("Off-centre sheet avatar.");
        }
    }
    async Task CheckVillageScreens(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> Descendants){
        var site=map!.Village!;var outdoor=movement!.Position;
        VillageControls();render("smoke-village-enter.png",1440,900);CloseTradePrompt();
        await ChangeVillage(true);
        var walk=villageWalk??throw new InvalidOperationException("Village entry failed.");
        if(!map.PrivateVillage||map.FindActor("npc","preview-npc")!=null||map.FindActor("npc","preview-smith")==null)throw new InvalidOperationException("Village actor isolation.");
        if(!walk.Advance(new Vector(1,0),.25,10)||movement.Position!=outdoor||Math.Abs(walk.Target.X-250)>.01)throw new InvalidOperationException("Private movement leaked.");
        var cmd=walk.Command(1000)!;
        if(cmd.Int("targetXCm")!=120||cmd.Int("expectedOccupantStateVersion")!=4||cmd.Int("expectedMovementSequence")!=8)throw new InvalidOperationException("Wrong village movement contract.");
        var next=PreviewOccupant(site,MyCharacterId);next["localXCm"]=120;next["movementSequence"]=9;next["stateVersion"]=5;
        var result=new JsonObject{["reason"]="village_movement_rate_limited",["occupant"]=next};
        walk.Apply(result,1000);
        if(walk.Command(1219)!=null||walk.Command(1220).Int("targetXCm")!=240)throw new InvalidOperationException("Rate retry mismatch.");
        result["reason"]="village_boundary_reached";walk.Apply(result,1220);
        if(!walk.Settled||walk.Advance(new(1,0),2,10))throw new InvalidOperationException("Village boundary violation.");
        var entry=VillageWalk.Entry(site,site.At(200,100),90);
        if(entry.Int("requestedLocalXCm")!=200||entry.Int("requestedLocalYCm")!=100||VillageWalk.Entry(site,outdoor,0).At("requestedLocalXCm")!=null)throw new InvalidOperationException("Road coordinate conversion.");
        VillageControls();render("smoke-village-exit.png",1440,900);CloseTradePrompt();
        await ChangeVillage(false);
        if(VillageMode||map.Position!=outdoor)throw new InvalidOperationException("Outdoor position lost.");
        var evidence=VillageRoadEvidence.Collect(outdoor,[]);
        if(evidence.Str("featureId")!=VillageRoadEvidence.Collect(outdoor,[]).Str("featureId")||
           evidence.Str("roadClass")!="home_anchor"||evidence.Rows("vertices").Count()!=2)throw new InvalidOperationException("Adaptive layout mismatch.");
        var tile=new MapFeature("transportation",2,1000000,new(){{"class","Service Road"},{"access","private"},{"osm_id","99"}},[[new Point(500000,500000),new Point(500001,500000)]]);
        var mapped=VillageRoadEvidence.Collect(new(0,0),new Dictionary<(int,int,int),List<MapFeature>>{[(0,0,0)]=[tile]});
        if(mapped.Str("featureId")!="99"||mapped.Str("roadClass")!="service_road"||!mapped.Bool("accessRestricted"))throw new InvalidOperationException("Mapped road layout mismatch.");
        var status=JsonNode.Parse("""{"serverTimeUtc":"2026-12-16T00:00:00Z","nextAvailableAtUtc":"2026-12-16T01:00:00Z"}""")!;
        if(CooldownLabel(3662)!="1h 1m 2s"||CooldownLabel(59)!="59s"||RelocationWait(status)!=TimeSpan.FromHours(1))throw new InvalidOperationException("Relocation clock mismatch.");
        var prompt=SitePrompt(true,"Move your Home, buildings, belongings, and village progress to this site. The entrance will move for all your characters and one Relocation Seed will be used.",site);
        render("smoke-village-site.png",1440,900);CloseTradePrompt();
        if(await prompt||map.Village!=site||map.VillageNpcs==null)throw new InvalidOperationException("Preview was not rolled back.");
        prompt=SitePrompt(false,"Adaptive Private Village\nLayout guide: home anchor\nSide: left\n\nYour Home and private village will be generated together. Nearby roads guide the layout when available. Other players can share the same area in separate villages.");
        render("smoke-village-found.png",1440,900);
        Descendants(tradePrompt!).OfType<Button>().Single(b=>Equals(b.Content,"Place Home and Village")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        if(!await prompt||tradePrompt!=null)throw new InvalidOperationException("Site confirmation action failed.");
        var actor=map.FindActor("npc","preview-bramble")!;
        npcTarget=actor;OpenPanel("NPC");
        var owner=new JsonObject{["isOwner"]=true};
        var reward=new JsonObject{["canClaimReward"]=true,["founderExperienceEligible"]=true,["founderExperienceReward"]=125};
        RenderVillageStory(actor,owner,reward);render("smoke-village-reward.png",1440,900);
        var guest=JsonNode.Parse("""{"isOwner":false,"canAdvanceStory":false,"speakerText":"Welcome to the village.","choices":[{"choiceKey":"next","label":"Continue"}]}""")!;
        RenderVillageStory(actor,guest,null);render("smoke-village-guest.png",1440,900);
        if(Descendants(panelHosts["NPC"]).OfType<Button>().Any(b=>Equals(b.Content,"Relocation Seed")||Equals(b.Content,"Continue")&&b.IsEnabled))throw new InvalidOperationException("Guest was offered owner actions.");
        var quote=new JsonObject{["goldCost"]=450,["goldBalance"]=900,["cooldownHours"]=24};
        RenderSeedOffer(actor,quote);render("smoke-village-offer.png",1440,900);
        quote["goldBalance"]=10;RenderSeedOffer(actor,quote);render("smoke-village-poor.png",1440,900);
        if(!Descendants(panelHosts["NPC"]).OfType<Button>().Any(b=>Equals(b.Content,"Buy")&&!b.IsEnabled))throw new InvalidOperationException("Unaffordable seed purchase enabled.");
        var hilda=actor with{Name="Hilda Nadir",VillageNpc=new(site.Id,"owner","npc.vendor.pet.hilda_nadir.v1",1)};
        var merchant=JsonNode.Parse("""{"merchant":{"displayName":"Hilda Nadir","description":"Welcome. Would you like to see my wares?","role":"Companion Keeper"},"ownerUserId":"owner","isOwner":true,"characterGold":1000,"canPurchase":true,"canSell":true,"inventory":{"emptySlots":[0,1],"rowVersion":3},"goldRowVersion":4,"pets":[{"displayName":"Bat","iconKey":"companion.pet.bat","offerKey":"test","unitPrice":500,"offerVersionToken":"test-1","canPurchase":true}]}""")!;
        merchant.At("merchant")!["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone();
        npcTarget=hilda;VendorGreeting(hilda,merchant);
        root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
        foreach(var avatar in Descendants(panelHosts["NPC"]).OfType<AnimatedAvatar>())await avatar.PrimeAsync();
        render("smoke-village-greeting.png",1440,900);
        Descendants(panelHosts["NPC"]).OfType<Button>().Single(b=>Equals(b.Content,"Browse goods")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        render("smoke-village-pets.png",1440,900);
        var pet=merchant.Rows("pets").First();
        var purchase=VendorTradeRequest(hilda,merchant,pet,1,false);
        if(purchase.Path!=VillageApi+"/merchant/pets/purchase"||purchase.Body is not JsonObject body||body.Int("expectedInventoryRowVersion")!=3||
            body.Int("expectedGoldRowVersion")!=4||body.ContainsKey("purchaseQuantity")||!SameArt(MerchantArt(hilda,pet),catalog.Art("icon_companion_pet_bat")))throw new InvalidOperationException("Incorrect companion purchase.");
        pet["isOwned"]=true;if(PetBlock(merchant,pet)!="Already Owned")throw new InvalidOperationException("Pet duplicate.");
        pet["isOwned"]=false;merchant.At("inventory")!["emptySlots"]=new JsonArray();
        if(PetBlock(merchant,pet)!="Bag Full")throw new InvalidOperationException("Missing bag guard.");
        RenderTrade(hilda,merchant,pet,false,1);render("smoke-village-bag-full.png",1440,900);
        var furniture=hilda with{Name="Furniture",VillageNpc=new(site.Id,"owner","npc.vendor.furniture.v1",1)};
        merchant.AsObject().Remove("pets");merchant["furniture"]=JsonNode.Parse("""[{"displayName":"Simple Bed","itemDefinitionId":"item.home.furniture.simple_bed","canPurchase":true,"unitPrice":100,"characterInventoryQuantity":1}]""");
        merchant["isOwner"]=false;merchant["canPurchase"]=false;
        if(!SameArt(MerchantArt(furniture,merchant.Rows("furniture").First()),catalog.Art("home_furniture_simple_bed")))throw new InvalidOperationException("Missing home art.");
        npcTarget=furniture;RenderVendor(furniture,merchant,false);render("smoke-village-furniture.png",1440,900);
        await CheckMerchantRecovery(furniture,hilda,render,Descendants);
        await CheckAuction(render,Descendants);
        ClosePanel("NPC");npcTarget=null;
        OpenPanel("Inventory");var inventory=panelData["Inventory"];
        foreach(bool relocate in new[]{false,true}){
            var seed=new JsonObject{["itemDefinitionId"]=relocate?"quest.relocation_seed":"quest.home_seed",["name"]=relocate?"Relocation Seed":"Home Seed",["category"]="quest",["quantity"]=1,["containerSlot"]=0,["inventoryItemId"]="test",["rowVersion"]=1,["description"]="Plant outdoors."};
            RenderItemDetail(inventory,seed);render(relocate?"smoke-village-relocate.png":"smoke-village-seed.png",1440,900);
            if(!Descendants(panelHosts["Inventory"]).OfType<Button>().Any(b=>Equals(b.Content,relocate?"Plant":"Use")&&b.IsEnabled))throw new InvalidOperationException("Missing seed action.");
        }
        ClosePanel("Inventory");
    }
}
