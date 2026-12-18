using System.Text.Json.Nodes;
namespace IRLMMO.Desktop;

// ConsumableUseClientPolicy.resolveForCombat: exact Android families. The server
// still calculates the effect, availability, use and revision atomically.
internal static class CombatBag
{
    static readonly string[] Tiers=["ii","iii","iv","v","vi","vii","viii","ix","x"];
    static bool Family(string id,string first,string prefix,int tierCount)=>id==first||Tiers.Take(tierCount-1).Any(t=>id==prefix+"_"+t);
    public static (string Key,string Tint) Effect(JsonNode result,string fallback=""){
        if(result.Num("healthRestored")>0)return ("HEALING","");
        if(result.Num("manaRestored")>0)return ("ASTRAL","");
        string id=result.Str("itemDefinitionId",fallback).Trim().ToLowerInvariant();
        if(Family(id,"minor_fortitude_elixir","fortitude_elixir",5))return ("BUFF_RISING","48CD70");
        if(Family(id,"minor_offensive_elixir","prowess_elixir",5))return ("BUFF_MAJOR","FFD240");
        return ("","");
    }
    public static string? Group(JsonNode item){if(!GameplayActions.Consumable(item)||!item.Str("category").Equals("potion",StringComparison.OrdinalIgnoreCase))return null;string id=item.Str("itemDefinitionId").ToLowerInvariant();if(Family(id,"minor_healing_tonic","healing_tonic",10))return "consumable.healing_potion";if(Family(id,"minor_mana_potion","mana_potion",10))return "consumable.mana_potion";if(Family(id,"minor_fortitude_elixir","fortitude_elixir",5)||Family(id,"minor_offensive_elixir","prowess_elixir",5))return "";return null;}
    public static JsonNode[] Items(JsonNode inventory)=>inventory.Rows("entries").Where(x=>Group(x)!=null).OrderBy(x=>x.Int("containerSlot",int.MaxValue)).ThenBy(x=>x.Str("name"),StringComparer.OrdinalIgnoreCase).ToArray();
    public static double Remaining(JsonNode? player,JsonNode item,DateTimeOffset now)=>Group(item) is {Length:>0} group?CombatTiming.Until(player.At("cooldowns"),group,now):0;
}
