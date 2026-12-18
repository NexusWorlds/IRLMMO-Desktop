using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IRLMMO.Desktop;

internal sealed class ActorInteractionApi(GameApi api)
{
    public async Task<JsonNode> TalkAsync(string npcId,string? dialogue,string? choice,bool landingOnly,string? objective,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(npcId))throw new ArgumentException("No NPC selected.");
        var body=new JsonObject();
        if(!string.IsNullOrWhiteSpace(dialogue))body["dialogueId"]=dialogue;
        if(!string.IsNullOrWhiteSpace(choice))body["choiceId"]=choice;
        if(landingOnly)body["landingOnly"]=true;
        if(!string.IsNullOrWhiteSpace(objective))body["objectiveKey"]=objective;
        var result=await api.PostAsync("/api/game/npcs/"+Uri.EscapeDataString(npcId)+"/talk",body,ct);
        Verify(result,"npcSpawnId",npcId);
        return result;
    }
    public async Task<JsonNode> InspectAsync(WorldActor actor,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(actor.Id))throw new ArgumentException("No actor selected.");
        if(actor.Kind=="npc"){
            var data=await api.GetAsync("/api/game/npcs/"+Uri.EscapeDataString(actor.Id)+"/inspection",ct);
            Verify(data,"npcSpawnId",actor.Id);return data;
        }
        if(actor.Kind!="player"||actor.AppearanceVersion.Length==0||actor.EquipmentVersion.Length==0)throw new InvalidOperationException("Actor visuals are not synchronized.");
        var response=await api.GetAsync("/api/game/nearby-players/"+Uri.EscapeDataString(actor.Id)+"/inspection?appearanceVersion="+Uri.EscapeDataString(actor.AppearanceVersion)+"&equipmentVisualVersion="+Uri.EscapeDataString(actor.EquipmentVersion),ct);
        Verify(response,"characterId",actor.Id);
        if(response.Str("appearanceVersion")!=actor.AppearanceVersion||response.Str("equipmentVisualVersion")!=actor.EquipmentVersion)throw new InvalidDataException("The player's appearance has changed. Select them again.");
        return response;
    }
    public async Task<JsonNode> VillageDialogueAsync(VillageNpcIdentity npc,JsonNode? node,string? choice,CancellationToken ct)
    {
        var body=new JsonObject{["ownerUserId"]=npc.OwnerUserId,["npcDefinitionId"]=npc.DefinitionId};
        if(choice!=null){
            if(node==null||node.Str("dialogueKey").Length==0||node.Str("nodeKey").Length==0||!node.Rows("choices").Any(c=>c.Str("choiceKey")==choice)||!long.TryParse(node.At("progress").Str("stateVersion"),out long version))throw new InvalidOperationException("Village dialogue has changed. Reopen it.");
            body["clientActionId"]=Guid.NewGuid().ToString();body["dialogueKey"]=node.Str("dialogueKey");body["dialogueVersion"]=node.Int("dialogueVersion",1);body["nodeKey"]=node.Str("nodeKey");body["choiceKey"]=choice;body["expectedStoryStateVersion"]=version;
        }
        var envelope=await api.PostAsync("/api/game/village/story/dialogue/"+(choice==null?"open":"choose"),body,ct);var result=envelope.At("dialogue")??envelope;
        Verify(result,"npcDefinitionId",npc.DefinitionId);Verify(result,"ownerUserId",npc.OwnerUserId);Verify(result,"villageId",npc.VillageId);return result;
    }
    static void Verify(JsonNode response,string key,string expected)
    {
        if(!response.Str(key).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The server returned a different actor.");
    }
    internal static string DialogueText(string text,string name,string className,int? level)=>Regex.Replace(text,@"\[(name|class|level)\]",m=>m.Groups[1].Value.ToLowerInvariant() switch
    {"name"=>string.IsNullOrWhiteSpace(name)?"adventurer":name,"class"=>string.IsNullOrWhiteSpace(className)?"your class":className,"level"=>level?.ToString()??m.Value,_=>m.Value},RegexOptions.IgnoreCase);
}
