using System.Net.Http;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    void RenderVillageStory(WorldActor actor,JsonNode? node,JsonNode? quest,bool claimed=false){
        bool owner=node.Bool("isOwner",quest.Bool("canClaimReward"));
        var ui=NpcUi(node.Str("npcDisplayName",actor.Name),owner?"Nature Guide  ·  Your village":"Nature Guide  ·  Guest","NPC dialogue");
        var doc=PanelDocument("NPC");var rows=new List<JsonNode>();
        void Field(string id,string value){rows.Add(catalog.Node(doc,id)!);ui.Values[id]=value;}
        int index=0;
        void Choice(string label,Action action,bool enabled=true){
            var row=RepeatNode(doc,"choice0",".runtime."+index++,ui);
            rows.Add(row);EnableAction(ui,row.Str("id"),label,enabled,action);
        }
        if(!claimed){
            var speech=Dialogue(node.Str("speakerText","The roots held fast. Your Home stands, and your Village has awakened around it."));
            Field("greeting","");ui.Values["npc.greeting"]=speech;
            ui.Images["npc.portrait"]=catalog.Art("bramble_guide_v1");
            var height=Math.Max(140,24+Math.Ceiling(speech.Length/26d)*20);
            ui.Heights["greeting"]=height+18;ui.Heights["greetingBody"]=height;
        }
        if(claimed||owner&&quest.Bool("canClaimReward")){
            Field("rewardLabel","FOUNDING QUEST COMPLETE");
            bool xp=quest.Bool("founderExperienceEligible");long amount=Math.Max(0,quest.Long("founderExperienceReward"));
            if(claimed)Field("rewardBody",quest.Str("message","Mini Bramble is waiting in your bag.")+(xp&&amount>0?$"   +{amount} class XP":""));
            else{
                Field("rewardBody","Mini Bramble will join your bag."+(xp?$" You also receive {amount} class XP.":" No additional class XP is awarded."));
                Choice("Claim Mini Bramble",()=>_=RunGameplayAsync(()=>new(HttpMethod.Post,HomeSeedApi+"/claim",new{}),actor:actor,completed:result=>{
                    lastVillageRoster=lastQuestRefresh=DateTime.MinValue;_=RefreshQuestsAsync(true);
                    result["founderExperienceEligible"]=xp;
                    if(npcTarget==actor&&panels.ContainsKey("NPC"))RenderVillageStory(actor,node,result,true);
                }));
                Choice("Not yet",()=>ClosePanel("NPC"));
            }
        }else{
            foreach(var c in node.Rows("choices").Where(c=>c.Str("choiceKey")!="")){
                var key=c.Str("choiceKey");
                Choice(Dialogue(c.Str("label")),()=>_=RequestVillageDialogueAsync(node,key),node.Bool("canAdvanceStory"));
            }
            if(owner&&node.Bool("closeDialogue"))Choice("Continue exploring",()=>ClosePanel("NPC"));
        }
        if(owner&&!claimed)Choice("Relocation Seed",()=>_=OpenSeedOffer(actor));
        ui.Collections["dialogue"]=()=>rows;ShowSharedPanel("NPC",ui);
    }
    async Task OpenSeedOffer(WorldActor actor){
        if(npcBusy||gameplayBusy||worldLifetime==null||!panels.TryGetValue("NPC",out var frame))return;
        var ct=worldLifetime.Token;npcBusy=true;
        bool Current()=>!ct.IsCancellationRequested&&npcTarget==actor&&panels.GetValueOrDefault("NPC")==frame;
        try{
            if(!await NpcReachAsync(actor,ct))throw new InvalidOperationException("Move closer to Bramble.");
            if(!Current()||preview)return;
            var offer=await api!.GetAsync(VillageApi+"/relocation/offer",ct);
            if(Current())RenderSeedOffer(actor,offer);
        }catch(Exception ex){if(Current())NpcStatus(ex.Message,true);}
        finally{if(!ct.IsCancellationRequested)npcBusy=false;}
    }
    void RenderSeedOffer(WorldActor actor,JsonNode offer){
        var ui=NpcUi(actor.Name,"Nature Guide","Trade review");
        long price=offer.Long("goldCost"),gold=offer.Long("goldBalance");
        if(price<0||gold<0)throw new InvalidOperationException("Missing Relocation Seed quote.");
        ui.Images["npc.productArt"]=catalog.Art("hud_gui_home");ui.Values["npc.productName"]="Relocation Seed";
        ui.Values["npc.unit"]=$"{price:N0} Gold";
        ui.Values["npc.description"]="Plant a Relocation Seed outdoors to preview a new site for your Home and Village.";
        ui.Values["npc.terms"]=$"{offer.Int("cooldownHours")}-hour cooldown after each move."+
            (DateTimeOffset.TryParse(offer.Str("nextAvailableAtUtc"),out var next)?$"\nNext move available {next.LocalDateTime:g}.":"");
        ui.Values["npc.limit"]="Quantity";ui.Values["npc.amount"]="1";ui.Values["npc.total"]=$"Total   {price:N0} Gold";
        ui.Values["npc.remaining"]=$"Gold after purchase   {gold-price:N0}";
        ui.Values["npc.alert"]=gold<price?"Not enough Gold.":$"Your gold   {gold:N0}";
        foreach(var id in new[]{"minus","plus","five","max"})ui.Hidden.Add(id);
        ui.Actions["npc.back"]=()=>_=RequestVillageDialogueAsync(null,null);
        var request=new GameplayRequest(HttpMethod.Post,VillageApi+"/relocation/buy",new{clientActionId=Guid.NewGuid(),expectedGoldCost=price});
        EnableAction(ui,"npc.confirm","Buy",price<=gold,()=>_=RunGameplayAsync(()=>request,actor:actor,completed:r=>{
            if(npcTarget==actor&&panels.ContainsKey("NPC"))NpcStatus(r.Str("message","Relocation Seed purchased."));
        }));
        ShowSharedPanel("NPC",ui);
    }
}
