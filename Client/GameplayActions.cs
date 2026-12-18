using System.Net.Http;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Contracts copied from Android's AuthApiClient and Gameplay*ApiExtensions.
// Every request uses the selected server snapshot, never a locally generated revision.
internal sealed record GameplayRequest(HttpMethod Method,string Path,object Body,string? ResultEnvelope=null);
internal static class GameplayActions
{
    internal static string Id(JsonNode? n,string key)=>n.Str(key) is {Length:>0} s?s:throw new InvalidOperationException("The server did not provide "+key+". Refresh and try again.");
    internal static long Version(JsonNode? n,string key)=>long.TryParse(n.Str(key),out var v)&&v>=0?v:throw new InvalidOperationException("The server did not provide "+key+". Refresh and try again.");
    static string ActionId()=>Guid.NewGuid().ToString();
    static GameplayRequest Post(string path,object body,string? envelope=null)=>new(HttpMethod.Post,path,body,envelope);
    const string Inventory="/api/game/world/inventory";
    internal static string NpcPath(string npc)=>"/api/game/npcs/"+Uri.EscapeDataString(npc);
    internal static GameplayRequest Move(JsonNode data,JsonNode item,int destination)=>Post(Inventory+"/move",new{clientActionId=ActionId(),inventoryItemId=Id(item,"inventoryItemId"),expectedSourceSlot=item.Int("containerSlot",-1),destinationSlot=destination,expectedLayoutRevision=Version(data.At("grid"),"layoutRevision")});
    internal static GameplayRequest Discard(JsonNode data,JsonNode item)=>Post(Inventory+"/discard",new{clientActionId=ActionId(),inventoryItemId=Id(item,"inventoryItemId"),expectedItemRowVersion=Version(item,"rowVersion"),expectedInventoryContentRevision=Version(data.At("grid"),"contentRevision"),confirmationLevel=StrongDiscard(item)?"strong":"standard"});
    internal static GameplayRequest Use(JsonNode item,bool recipe)=>Post(recipe?"/api/game/professions/recipes/learn-item":Inventory+"/consumables/use",new{clientActionId=ActionId(),inventoryItemId=Id(item,"inventoryItemId"),expectedInventoryItemRowVersion=Version(item,"rowVersion")});
    internal static GameplayRequest Equip(JsonNode comparison)=>Post("/api/game/equipment/equip",new{inventoryItemId=Id(comparison.At("selectedItem"),"inventoryItemId"),slotKey=Id(comparison,"slotKey")});
    internal static GameplayRequest Unequip(string slot)=>Post("/api/game/equipment/unequip",new{slotKey=slot});
    internal static GameplayRequest InstallBag(JsonNode data,JsonNode item,int slot)=>Post(Inventory+"/expansions/install",new{clientActionId=ActionId(),inventoryItemId=Id(item,"inventoryItemId"),expansionSlot=slot,expectedInventoryContentRevision=Version(data.At("grid"),"contentRevision"),expectedItemRowVersion=Version(item,"rowVersion")},"expansion");
    internal static GameplayRequest RemoveBag(JsonNode data,JsonNode slot)=>Post(Inventory+"/expansions/remove",new{clientActionId=ActionId(),expansionSlot=slot.Int("slotIndex"),expectedInventoryContentRevision=Version(data.At("grid"),"contentRevision"),expectedInstalledItemRowVersion=Version(slot,"itemRowVersion")},"expansion");
    internal static GameplayRequest Trade(string path,JsonNode cat,JsonNode item,int quantity,bool sell)
    {
        if(quantity<1||quantity>item.Int(sell?"eligibleQuantity":"maximumPurchaseQuantity"))throw new InvalidOperationException("Quantity is outside the server's offer limit.");
        long expectedGoldRowVersion=Version(cat,"goldRowVersion"),expectedInventoryRowVersion=Version(cat.At("inventory"),"rowVersion");
        return sell?Post(path+"/sell",new{clientActionId=ActionId(),inventoryItemId=Id(item,"inventoryItemId"),sellQuantity=quantity,expectedSellVersionToken=Id(item,"sellVersionToken"),expectedGoldRowVersion,expectedInventoryRowVersion,expectedItemRowVersion=Version(item,"itemRowVersion")},"sale"):
            Post(path+"/purchase",new{clientActionId=ActionId(),offerKey=Id(item,"offerKey"),quantity,expectedOfferVersionToken=Id(item,"offerVersionToken"),expectedGoldRowVersion,expectedInventoryRowVersion},"result");
    }
    internal static GameplayRequest Train(string npc,JsonNode recipe)=>Post(NpcPath(npc)+"/recipes/"+Uri.EscapeDataString(Id(recipe,"recipeDefinitionId"))+"/train",new{clientActionId=ActionId()},"training");
    internal static string ClassOutcome(JsonNode result){
        var operation=result.At("operation");
        if(operation==null||result.At("characterSheet")==null)
            throw new InvalidOperationException(result.Str("message","Unable to confirm the class change. Refresh your character."));
        CheckResult(result,"operation");
        return operation.Str("message","Class changed.");
    }
    internal static GameplayRequest SwitchClass(JsonNode target,string? retry=null)=>Post("/api/game/classes/switch",new{clientActionId=retry??ActionId(),targetClassId=Id(target,"classId")},"operation");
    internal static GameplayRequest Talent(JsonNode snap,string action,JsonNode? node)
    {
        var body=new JsonObject{["clientActionId"]=ActionId(),["actionType"]=action,["knownRevision"]=Version(snap,snap.At("revision")!=null?"revision":"talentRevision")};
        if(node!=null)body["talentNodeId"]=Id(node,"id");return Post("/api/game/talents/mutate",body);
    }
    internal static string[] Strings(JsonNode? n,string key)=>n.At(key) is JsonArray a?a.Select(x=>x?.ToString()??"").ToArray():[];
    internal static string SlotId(JsonNode snap,int index){var load=snap.At("loadout");return index switch{>=0 and <=2=>Strings(load,"combatAbilityIds").ElementAtOrDefault(index)??"",3 or 4=>Strings(load,"utilityAbilityIds").ElementAtOrDefault(index-3)??"",5=>load.Str("fallbackAbilityId"),6=>load.Str("consumableInventoryItemId"),_=>""};}
    internal static bool CompleteLoadout(JsonNode snap)=>snap.At("loadoutShape").Int("combatSlots",3)==3&&snap.At("loadoutShape").Int("utilitySlots",2) is >=0 and <=2&&Strings(snap.At("loadout"),"combatAbilityIds") is {Length:3} combat&&combat.All(x=>x.Length>0)&&Strings(snap.At("loadout"),"utilityAbilityIds").Length<=snap.At("loadoutShape").Int("utilitySlots",2);
    internal static bool AcceptAbility(JsonNode snap,JsonNode ability,int slot)
    {
        string id=ability.Str("id");if(!CompleteLoadout(snap)||id.Length==0||!ability.Bool("isLearned")||ability.Bool("isFallback")||ability.Bool("isReservedUtility")||id==SlotId(snap,5))return false;
        if(slot is >=0 and <=2)return ability.Bool("canEquipCombat");
        if(slot<3||slot>=3+snap.At("loadoutShape").Int("utilitySlots",2)||!ability.Bool("canEquipUtility")||Strings(snap.At("loadout"),"combatAbilityIds").Contains(id))return false;
        if(slot==4&&(SlotId(snap,3)==""||(SlotId(snap,3)==id&&SlotId(snap,4)=="")))return false;
        string current=SlotId(snap,slot);return current==""||snap.Rows("abilities").Any(a=>a.Str("id")==current&&!a.Bool("isReservedUtility"));
    }
    internal static GameplayRequest AssignAbility(JsonNode snap,JsonNode ability,int slot)
    {
        if(!AcceptAbility(snap,ability,slot))throw new InvalidOperationException("This ability cannot occupy that slot.");
        var load=snap.At("loadout");var combat=Strings(load,"combatAbilityIds").ToList();var utility=Strings(load,"utilityAbilityIds").Concat(new[]{"",""}).Take(2).ToList();var id=Id(ability,"id");
        if(slot<3){int old=combat.IndexOf(id);if(old>=0)combat[old]=combat[slot];combat[slot]=id;for(int i=0;i<utility.Count;i++)if(utility[i]==id)utility[i]="";}
        else{int dest=slot-3,old=utility.IndexOf(id);if(old>=0)utility[old]=utility[dest];utility[dest]=id;}
        return Loadout(snap,combat,utility.Where(x=>x.Length>0).ToArray(),load.Str("consumableInventoryItemId") is {Length:>0} s?s:null);
    }
    internal static GameplayRequest RemoveUtility(JsonNode snap,int slot){if(slot is <3 or >4||!CompleteLoadout(snap))throw new InvalidOperationException("Utility slot unavailable.");string id=SlotId(snap,slot);if(id==""||!snap.Rows("abilities").Any(a=>a.Str("id")==id&&!a.Bool("isReservedUtility")&&!a.Bool("isFallback")))throw new InvalidOperationException("This ability is reserved.");return Loadout(snap,Strings(snap.At("loadout"),"combatAbilityIds"),Strings(snap.At("loadout"),"utilityAbilityIds").Where(x=>x!=id).ToArray(),SlotId(snap,6) is {Length:>0} s?s:null);}
    internal static GameplayRequest Loadout(JsonNode snap,IEnumerable<string> combat,IEnumerable<string> utility,string? consumable)=>new(HttpMethod.Put,"/api/game/abilities/loadout",new{combatAbilityIds=combat,utilityAbilityIds=utility,consumableInventoryItemId=consumable,knownVersion=Version(snap.At("loadout"),snap.At("loadout").At("version")!=null?"version":"loadoutVersion")});
    internal static bool CanDiscard(JsonNode item)=>!item.Bool("isEquipped")&&item.Str("equippedSlotKey")==""&&item.Int("containerSlot",-1)>=0&&item.Int("reservedQuantity")==0;
    static string DiscardKey(string s)=>s.Trim().ToLowerInvariant().Replace('-','_').Replace(' ','_');
    static bool DiscardBound(string s)=>DiscardKey(s) is not ("" or "unbound" or "none" or "bind_on_equip");
    static bool DiscardCategory(JsonNode item,params string[] keys)=>keys.Contains(DiscardKey(item.Str("category")))||keys.Contains(DiscardKey(item.Str("itemType")));
    static bool DiscardRare(JsonNode item)=>DiscardKey(item.Str("rarity")) is not ("" or "common" or "basic" or "normal" or "standard");
    internal static string[] StrongDiscardReasons(JsonNode item){var reasons=new List<string>();if(DiscardCategory(item,"quest","quest_item","quest_items"))reasons.Add("This is a quest item. Discarding it may require reacquiring it before an objective can continue.");if(DiscardCategory(item,"companion","companions","pet","pets"))reasons.Add("This companion item is linked to companion ownership. Discarding it permanently removes that companion too.");if(DiscardCategory(item,"furniture","furnishing","furnishings","home_furnishing","home_furnishings"))reasons.Add("This Home furnishing is linked to furnishing ownership. Discarding it permanently removes that furnishing too.");if(item.Bool("isUnique"))reasons.Add("This item is unique and may be difficult or impossible to replace.");if(DiscardBound(item.Str("bindingStatus"))||DiscardBound(item.Str("bindingRule")))reasons.Add("This item is bound to your character or account.");if(DiscardRare(item))reasons.Add("This is a high-quality or rare item ("+EquipmentRequirements.Humanize(item.Str("rarity"))+").");return reasons.ToArray();}
    internal static bool StrongDiscard(JsonNode item)=>StrongDiscardReasons(item).Length>0;
    internal static string StrongDiscardWarning(JsonNode item)=>string.Join("\n\n",StrongDiscardReasons(item).Append("Discard is permanent. The item will not be dropped on the ground and cannot be recovered from the Bag."));
    internal static bool Recipe(JsonNode item)=>item.Str("itemType").Equals("recipe",StringComparison.OrdinalIgnoreCase)||item.Str("iconKey").StartsWith("inventory.recipe.",StringComparison.OrdinalIgnoreCase);
    internal static bool Consumable(JsonNode item)=>item.Str("itemType").Equals("consumable",StringComparison.OrdinalIgnoreCase)&&item.Int("quantity")>item.Int("reservedQuantity")&&item.Int("containerSlot",-1)>=0&&!item.Bool("isEquipped")&&(item.Str("category").Equals("potion",StringComparison.OrdinalIgnoreCase)||item.Str("category").Equals("pet_cage",StringComparison.OrdinalIgnoreCase));
    internal static void CheckResult(JsonNode root,string? envelope){var result=envelope==null?root:root.At(envelope)??root;if((envelope=="operation"&&result.Str("resultCode") is not ("class_switch_completed" or "class_switch_already_current"))||(result.At("success")!=null&&!result.Bool("success")))throw new InvalidOperationException(result.Str("message","The server rejected that action."));}
}
