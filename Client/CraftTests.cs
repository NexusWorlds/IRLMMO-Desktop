using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

internal sealed partial class CraftWork
{
    internal void Exercise(Action<string> capture){
        long t=Environment.TickCount64;
        timer.Stop();
        if(kind==Forge){
            Down(Pixel(new(.80,.4)),t);
            Move(default,t+2400,true);
            Advance(t+2800);capture("forge-heat");
            Down(Pixel(new(.80,.4)),t+3600);Advance(t+6000);capture("forge-ready");
            Down(new(ActualWidth/2,ActualHeight/2),t+6100);
            Advance(t+6500);capture("forge-pour");Advance(t+7100);capture("forge-filled");
        }else for(int i=0;i<4;i++,t+=1250){
            if(kind==Anvil)Down(Pixel(XY(paths[i])),t);
            else if(kind==Alchemy){
                Down(Pixel(Origin),t);
                for(int j=1;j<=48;j++){
                    double a=-Math.PI/2+Math.Tau*j/48*(i%2==0?1:-1);
                    Move(Pixel(new(.5+.155*Math.Cos(a),.445+.135*Math.Sin(a))),t+j*20,j==48);
                }
            }else{
                var points=Points(paths[i]);
                Down(Pixel(points[0]),t);
                for(int j=1;j<=45;j++){
                    Move(Pixel(points[0]+(points[1]-points[0])*(j/45d)),t+j*20,j==45);
                    if(i==1&&j==21){Advance(t+j*20);capture(kind==Leather?"pace":"needle");}
                }
            }
            if(Count!=i+1)throw new InvalidOperationException("Rejected input "+kind);
            if(i==0&&kind==Anvil){Advance(t+94);capture("hammer");}
        }
        Advance(t+8000);
    }
}

public sealed partial class MainWindow
{
    sealed partial class CraftStation
    {
        internal CraftWork? Active=>work;
        internal bool Waiting=>busy;
    }
    static void CraftCheck(bool ok,string reason){if(!ok)throw new InvalidOperationException("Crafting: "+reason);}
    static void CheckSkinning(){
        var reward=new JsonObject{["characterId"]="a",["classId"]="hunter",["classExperienceAwarded"]=60,["bonusExperienceAwarded"]=10};
        var s=new JsonObject{["status"]="victory",["outcome"]=new JsonObject{["participantRewards"]=new JsonArray(reward)}};
        foreach(var code in new[]{"missing_tool","profession_locked"}){
            reward["skinningEligibility"]=new JsonObject{["eligible"]=false,["reasonCode"]=code};
            CraftCheck(!CombatRewards.Summary(s,"a").Contains("Skinning")&&!LevelUpNotice.Awards(reward).Any(),code);
        }
        reward.Remove("skinningEligibility");
        reward["skinningLoot"]=JsonNode.Parse("""[{"displayName":"Hide","quantity":2,"sentToMail":true}]""");
        reward["skinningProgression"]=JsonNode.Parse("""{"professionName":"Skinning","experienceAwarded":30,"bonusExperienceAwarded":5,"previousLevel":4,"newLevel":5}""");
        string msg=CombatRewards.Summary(s,"a");reward["isReplay"]=true;
        CraftCheck(msg.Contains("Hide x2 (sent to mail)")&&msg.Contains("+30 Skinning XP (+5 bonus XP)")&&msg.Contains("+60 Hunter XP (+10 bonus XP)")&&
            msg==CombatRewards.Summary(s,"a")&&!CombatRewards.Summary(s,"b").Contains("Hide")&&LevelUpNotice.Awards(reward).Single().Profession,"personal skinning receipt");
        reward["rewardEligible"]=false;CraftCheck(!CombatRewards.Summary(s,"a").Contains("Hide"),"ineligible");
    }
    async Task CheckCraftStations(IndoorView view,JsonNode chest,Action<string> capture){
        CheckSkinning();
        var previous=api;var dir=Path.Combine(Path.GetTempPath(),"craft-"+Guid.NewGuid().ToString("N"));
        static IEnumerable<DependencyObject> Tree(DependencyObject obj){
            yield return obj;
            foreach(var c in LogicalTreeHelper.GetChildren(obj).OfType<DependencyObject>())foreach(var n in Tree(c))yield return n;
        }
        IEnumerable<T> Find<T>()=>Tree(tradePrompt!).OfType<T>();
        Button Action(string tag)=>Find<Button>().First(b=>Equals(b.Tag,tag));
        void Click(Button b){CraftCheck(b.IsEnabled,"disabled "+b.Tag);b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));}
        bool Contains(string s)=>Find<TextBlock>().Any(t=>t.Text.Contains(s));
        async Task Wait(){
            for(int i=0;i<100&&crafting?.Waiting==true;i++)await Task.Delay(10);
            CraftCheck(crafting?.Waiting==false,"request timeout");
            root.UpdateLayout();
        }
        try{
            foreach(var (id,p,station,product,key) in new[]{
                ("alchemy","alchemy","Alchemy","Healing Potion","alchemyStrokes"),("blacksmith_anvil","blacksmithing","Anvil","Copper Sword","strikes"),
                ("blacksmith_forge","blacksmithing","Forge","Copper Ingot","bellowsEvents"),("tailoring_workbench","tailoring","Tailoring","Silk Mask","tailoringStrokes"),
                ("leatherworking_tanning","leatherworking","Leatherworking","Roughhide Gloves","leatherworkingStrokes")}){
                var service=chest.DeepClone();string stationKey="home.station."+id+".v1";
                service["serviceDefinitionKey"]=stationKey;service["serviceType"]="crafting_station";
                string kind=CraftWork.Kind(stationKey);
                var recipe=JsonSerializer.SerializeToNode(new{recipeDefinitionId="work",serviceDefinitionKey=stationKey,name=product,professionId=p,characterProfessionLevel=11,
                    description="Made by hand. Materials: hidden",requiredProfessionLevel=1,recipeTier=1,recipeRowVersion=8,professionUnlocked=true,isLearned=true,eligible=true,
                    maximumCraftableQuantity=28,outputCapacityAvailable=true,baseProfessionExperience=5,qualityEligible=p!="tailoring",
                    qualityFinalChanceBasisPoints=725,qualityBaseChanceBasisPoints=625,qualityGuildBonusBasisPoints=100,
                    ingredients=new[]{new{itemDefinitionId="wild_herb",itemName="Wild Herb",iconKey="icon_inventory_wild_herb",quantityPerCraft=2,selectedQuantityAvailable=42},
                        new{itemDefinitionId="ore",itemName="Copper Ore",iconKey="icon_inventory_copper_ore",quantityPerCraft=1,selectedQuantityAvailable=22}},
                    outputs=new[]{new{itemDefinitionId="made",itemName=product,iconKey=kind switch{CraftWork.Anvil=>"icon_bs_warrior_copper_sword",CraftWork.Forge=>"icon_inventory_copper_ingot",CraftWork.Alchemy=>"icon_inventory_minor_healing_tonic",CraftWork.Tailor=>"equipment.face.tailoring.f12",_=>"icon_lw_armor_chloromancer_roughhide_hands"},quantityPerCraft=1,stackLimit=99,bindingRule="unbound"}}})!;
                var blocked=recipe.DeepClone();blocked["recipeDefinitionId"]="locked";blocked["eligible"]=false;blocked["name"]="Mana Potion";blocked["recipeTier"]=2;
                blocked["ingredients"]![0]!["selectedQuantityAvailable"]=0;blocked["outputs"]![0]!["allowedClassIds"]=new JsonArray("mage","hunter");
                blocked["outputs"]![0]!["itemName"]="Mana Potion";blocked["outputs"]![0]!["iconKey"]="inventory.consumable.minor_mana_potion";
                var hidden=recipe.DeepClone();hidden["isLearned"]=false;
                var data=JsonSerializer.SerializeToNode(new{instanceId=view.Local.Id,anchorId="box",stationDisplayName=station,serviceDefinitionKey=stationKey,
                    stationTier=2,stationRowVersion=7,inventoryContentRevision=15,sharedStorageContentRevision=21,craftCommitAvailable=true,materialSource="bag_only",
                    allowedMaterialSources=new[]{"bag_only","bag_and_shared_storage"},recipes=new[]{recipe,blocked,hidden}})!;
                var model=new CraftBook(data);
                CraftCheck(model.Entries.Length==2&&model.Search(new("copper mana",Tier:"Umbral (Levels 11-20)",Class:"Hunter",Ready:2)).Length==(p=="alchemy"?1:0),"combined filters");
                CraftCheck(model.Search(new(Class:"Shared",Ready:1)).Single().Limit==20,"shared cap");
                string saved="",begin="",source="bag_only";int sent=0,started=0;bool invalid=false,unavailable=false;
                var paths=Enumerable.Range(0,4).Select(index=>new{index,laneHalfWidth=.08,targetDurationMilliseconds=900,controlPoints=new[]{new{x=.28,y=.32+index*.11},new{x=.72,y=.32+index*.11}}}).ToArray();
                HttpResponseMessage Reply(object x)=>SelfTest.Json(JsonSerializer.Serialize(x));
                using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async req=>{
                    string path=req.RequestUri!.AbsolutePath;
                    if(path=="/api/auth/login")return Reply(new{accessToken="mock",refreshToken="mock",accessTokenExpiresAt="2099-01-01T00:00:00Z"});
                    if(path==HomeApi+"/services/box/recipes"){
                        if(unavailable)return new HttpResponseMessage(System.Net.HttpStatusCode.Conflict){Content=new StringContent("""{"message":"This station changed. Reload recipes."}""")};
                        source=req.RequestUri.Query.Contains("bag_and_shared_storage")?"bag_and_shared_storage":"bag_only";
                        data["materialSource"]=source;return Reply(new{recipeCatalogue=data});
                    }
                    var body=JsonNode.Parse(await req.Content!.ReadAsStringAsync())!.AsObject();
                    if(path==HomeApi+"/services/box/craft/interaction"){
                        started++;begin=body.ToJsonString();
                        return Reply(new{interaction=new{interactionSessionId="session",interactionType=invalid?"wrong":kind,
                            targets=Enumerable.Range(0,4).Select(index=>new{index,x=.34+.1*index,y=.52}),
                            alchemyGrindProfile=new{directions=new[]{"cw","ccw","cw","ccw"}},
                            forgeHeatProfile=new{startingHeat=.2,idealMinimumHeat=.49,idealMaximumHeat=.72,heatGainPerSecond=.18,heatLossPerSecond=.13},
                            tailoringThreadworkProfile=new{presentation="weave",paths},leatherworkingBladeworkProfile=new{presentation="scrape",paths}}});
                    }
                    if(path!=HomeApi+"/services/box/craft")throw new InvalidOperationException("Unexpected "+path);
                    sent++;var raw=body.ToJsonString();
                    if(saved=="")saved=raw;
                    CraftCheck(raw==saved,"exact recovery");
                    if(kind==CraftWork.Forge&&sent==1)throw new HttpRequestException("lost reply");
                    return Reply(new{crafting=new{success=true,isReplay=sent>1,clientActionId=body.Str("clientActionId"),receipt=new{serviceDefinitionKey=stationKey,
                        outputs=new[]{new{itemDefinitionId="made",itemName=product,quantity=20,quality=p=="tailoring"?"standard":"fine"}},
                        craftingQuality=new{interactionBand="excellent",interactionScore=88,upgradedOutputLines=1,totalOutputLines=1,finalChanceBasisPoints=950,interactionBonusBasisPoints=225},
                        professionProgression=new{professionName=CraftBook.Title(p),experienceAwarded=125,bonusExperienceAwarded=25,newTier=2,previousTier=1}}}});
                }},"offline-craft");
                await client.LoginAsync("","");api=client;
                await HomeRecipes(view,service,dir);root.UpdateLayout();
                CraftCheck(Contains("2 / 2 recipes"),"catalogue "+string.Join(" ",Find<TextBlock>().Select(x=>x.Text)));
                if(id!="blacksmith_forge"){
                    var (tag,item)=p switch{
                        "alchemy"=>("lights","Lights"),"tailoring"=>("garland","Garland"),
                        "leatherworking"=>("stockings","Stockings"),_=>("bell_wreath","Bell Wreath")};
                    var seasonal=recipe.DeepClone();
                    seasonal["recipeDefinitionId"]="recipe.season.frostlight."+tag+".v1";
                    seasonal["name"]="Frostlight "+item;
                    seasonal["description"]="Carry your decoration to the Great Frostlight Tree in the village.";
                    seasonal["qualityEligible"]=false;seasonal["baseProfessionExperience"]=12;
                    var goods=seasonal["outputs"]![0]!;
                    goods["itemName"]="Frostlight "+item;goods["itemDefinitionId"]="frostlight_"+tag;
                    goods["iconKey"]="inventory.frostlight."+tag;
                    if(p=="alchemy"){
                        var ingredients=seasonal["ingredients"]!;
                        ingredients[0]!["itemName"]="Verdant Herbal Extract";ingredients[0]!["itemDefinitionId"]="herbal_extract";
                        ingredients[0]!["iconKey"]="inventory.material.herbal_extract";
                        ingredients[1]!["itemName"]="Creature Essence";ingredients[1]!["itemDefinitionId"]="creature_essence";
                        ingredients[1]!["iconKey"]="pack_magicdust_blue_e9b270665f3eee4e";
                    }
                    data["recipes"]!.AsArray().Add(seasonal);
                    var workshop=new CraftBook(data);
                    var found=workshop.Search(new("frostlight",Type:"Festival Decorations")).Single();
                    CraftCheck(workshop.Request(found,1).Str("recipeDefinitionId")==seasonal.Str("recipeDefinitionId"),"seasonal output and skill");
                    if(p=="alchemy"){
                        await crafting!.Load();root.UpdateLayout();
                        CraftCheck(Contains("FESTIVAL DECORATIONS"),"seasonal filter");
                        capture("frostlight-recipes");Click(Action("craft.row.0"));root.UpdateLayout();
                        CraftCheck(Contains("Frostlight Lights")&&Action("craft.start").IsEnabled,"light recipe");
                        capture("frostlight-batch");Click(Action("craft.back"));
                        seasonal["recipeDefinitionId"]="recipe.season.frostlight.heart.v1";
                        seasonal["name"]="Frostlight Heart";
                        seasonal["description"]="Craft a tradeable guild construction part.";
                        goods["itemName"]="Frostlight Heart";goods["itemDefinitionId"]="frostlight_heart";
                        goods["iconKey"]="inventory.frostlight.heart";
                        seasonal["ingredients"]![1]!["quantityPerCraft"]=1;
                        await crafting.Load();root.UpdateLayout();
                        CraftCheck(Contains("Frostlight Heart"),"snowman recipe");
                        capture("snowman-recipes");Click(Action("craft.row.0"));root.UpdateLayout();
                        CraftCheck(Contains("Frostlight Heart")&&Action("craft.start").IsEnabled,"heart recipe");
                        capture("snowman-batch");Click(Action("craft.back"));
                    }
                    data["recipes"]!.AsArray().RemoveAt(3);
                    await crafting!.Load();root.UpdateLayout();
                }
                if(id=="alchemy"){
                    capture("recipes");Click(Action("craft.class"));capture("craft-class");crafting!.Back();
                    var search=Find<TextBox>().Single();search.Text="copper mana";CraftCheck(Contains("1 / 2"),"ingredient filter");
                    search.Text="unknown";capture("craft-empty");Click(Action("craft.reset"));root.UpdateLayout();
                    Click(Action("craft.tab.2"));root.UpdateLayout();Click(Action("craft.row.0"));capture("craft-blocked");
                    CraftCheck(!Action("craft.start").IsEnabled&&Contains("Short 2"),"blocked");Click(Action("craft.back"));Click(Action("craft.reset"));root.UpdateLayout();
                    Click(Action("craft.source"));root.UpdateLayout();Click(Find<Button>().Single(b=>Equals(b.Content,"Bag, then Shared Storage")));await Wait();
                    CraftCheck(source=="bag_and_shared_storage","source switch");
                }
                Click(Action("craft.tab.1"));Click(Action("craft.row.0"));Click(Action("craft.five"));Click(Action("craft.minus"));Click(Action("craft.plus"));Click(Action("craft.max"));root.UpdateLayout();
                CraftCheck(Contains("Need 40")&&Contains("Base profession XP   +100")&&!Action("craft.plus").IsEnabled,"batch totals");
                if(id=="alchemy")capture("craft-batch");
                invalid=true;Click(Action("craft.start"));await Wait();
                CraftCheck(crafting!.Active==null&&sent==0&&Contains("Unavailable"),"invalid "+id);
                capture("craft-error-"+id);CloseTradePrompt();invalid=false;
                await HomeRecipes(view,service,dir);root.UpdateLayout();
                if(id=="alchemy")await crafting!.Load("bag_and_shared_storage");
                Click(Action("craft.tab.1"));Click(Action("craft.row.0"));Click(Action("craft.max"));Click(Action("craft.start"));await Wait();
                if(id=="alchemy"){
                    CraftCheck(crafting!.Back()&&sent==0&&crafting.Active==null,"cancel");Click(Action("craft.start"));await Wait();
                }
                if(kind==CraftWork.Anvil)CraftCheck(Contains("Strike 1 / 4"),"anvil label");
                capture("craft-"+id);
                crafting!.Active!.Exercise(s=>capture("craft-"+s));await Wait();
                var payload=JsonNode.Parse(saved)!.AsObject();
                CraftCheck(payload.Int("quantity")==20&&payload.Str("instanceId")==view.Local.Id&&payload.Str("materialSource")==source&&payload.Int("expectedRecipeRowVersion")==8&&
                    payload.Int("expectedStationRowVersion")==7&&payload.Int("expectedInventoryContentRevision")==15&&payload.Int("expectedSharedStorageContentRevision")==21&&
                    Guid.TryParse(payload.Str("clientActionId"),out _)&&payload.Str("interactionSessionId")=="session","request versions");
                var evidence=payload.At("interactionEvidence");
                CraftCheck(evidence.At(key) is JsonArray a&&a.Count==(kind==CraftWork.Forge?3:4),"evidence "+key);
                if(kind==CraftWork.Forge){
                    CraftCheck(evidence.Int("pourTimeMilliseconds")==6100,"explicit pour");capture("craft-recover");CloseTradePrompt();
                    await HomeRecipes(view,service,dir);root.UpdateLayout();Click(Action("accept"));await Wait();
                    CraftCheck(started==2&&sent==2&&Contains("Recovered safely"),"restart recovery");
                }else if(kind!=CraftWork.Anvil)foreach(var row in evidence.Rows(key)){
                    var samples=row.Rows("samples").ToArray();
                    CraftCheck(samples.Length is >=8 and <=32&&samples.Zip(samples.Skip(1)).All(x=>x.First.Long("timeMilliseconds")<x.Second.Long("timeMilliseconds")),"gesture samples");
                }
                payload.Remove("interactionSessionId");payload.Remove("interactionEvidence");
                CraftCheck(begin==payload.ToJsonString()&&Contains("Excellent")&&Contains("+125")&&Contains(p=="tailoring"?"Cosmetic recipe":"[HQ]"),"receipt "+id);
                capture("craft-receipt-"+id);
                Click(Find<Button>().Single(b=>Equals(b.Content,"Done")));await Wait();
                CraftCheck(Contains(kind==CraftWork.Forge?"2 / 2 recipes":"1 / 2 recipes")&&new GatherJournal(client.BaseUri,client.UserId,MyCharacterId,dir).Read().Length==0,"reload after acknowledgement");
                CloseTradePrompt();
                if(id=="blacksmith_anvil"){
                    // Exercise every category and item slot in the editor, including a long multi-output batch.
                    var rows=data["recipes"]!.AsArray();rows.Clear();
                    foreach(string slot in new[]{"head","chest","hands","legs","feet","belt","cloak","mask","sword","shield","ring","necklace"}){
                        var copy=recipe.DeepClone();copy["name"]="Copper "+CraftBook.Title(slot);copy["recipeDefinitionId"]="make_"+slot;
                        var output=copy["outputs"]![0]!;
                        output["itemName"]=copy.Str("name");output["itemDefinitionId"]="crafted_blacksmithing_warrior_copper_"+slot;
                        if(slot=="necklace"){
                            output["allowedClassIds"]=new JsonArray();
                            for(int i=2;i<7;i++){
                                var extra=copy["ingredients"]![1]!.DeepClone();extra["itemName"]="Ingredient "+(i+1);
                                copy["ingredients"]!.AsArray().Add(extra);
                            }
                            var second=output.DeepClone();second["itemName"]="Returned Ingot";second["iconKey"]="icon_inventory_copper_ingot";
                            copy["outputs"]!.AsArray().Add(second);
                        }
                        rows.Add(copy);
                    }
                    var all=new CraftBook(data);
                    CraftCheck(all.Search(new(Class:"Warrior")).Length==11&&all.Search(new(Class:"Shared")).Single().Type=="Necklaces","legacy class versus explicit shared");
                    await HomeRecipes(view,service,dir);root.UpdateLayout();
                    var list=Find<ScrollViewer>().Single();
                    capture("craft-slots-top");list.ScrollToVerticalOffset(428);root.UpdateLayout();capture("craft-slots-center");
                    list.ScrollToEnd();root.UpdateLayout();capture("craft-slots-end");Click(Action("craft.row.11"));root.UpdateLayout();
                    Find<ScrollViewer>().Last().ScrollToEnd();root.UpdateLayout();capture("craft-multiple");
                    CraftCheck(Contains("Returned Ingot")&&Contains("Ingredient 7"),"additional item slots");
                    CloseTradePrompt();
                }
                if(id=="alchemy"){
                    unavailable=true;await HomeRecipes(view,service,dir);capture("craft-stale");
                    CraftCheck(Contains("station changed"),"load failure");
                    unavailable=false;Click(Action("ui.positive"));await Wait();
                    CraftCheck(Contains("2 / 2 recipes"),"catalogue retry");CloseTradePrompt();
                    var rows=data["recipes"]!.AsArray();
                    for(int i=0;i<18;i++){
                        var copy=recipe.DeepClone();copy["name"]="Extra "+i;copy["recipeDefinitionId"]="extra"+i;
                        rows.Add(copy);
                    }
                    await HomeRecipes(view,service,dir);root.UpdateLayout();
                    var list=Find<ScrollViewer>().Single();list.ScrollToEnd();root.UpdateLayout();
                    CraftCheck(Contains("20 / 20")&&Contains("Mana Potion")&&Find<Button>().Count(b=>b.Tag?.ToString()?.StartsWith("craft.row.")==true)<15,"virtual rows beyond editor samples");
                    capture("craft-scroll");CloseTradePrompt();
                }
            }
        }finally{CloseTradePrompt();api=previous;if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);}
    }
}
