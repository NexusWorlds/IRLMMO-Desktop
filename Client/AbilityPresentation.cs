using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// Port of Android TalentBindings: presentation of the authoritative abilities
// and loadout, not a second copy of the combat or unlock rules.
internal static class AbilityPresentation
{
    internal static readonly string[] Slots=["Combat 1","Combat 2","Combat 3","Utility 1","Utility 2","Fallback","Consumable","Retreat"];
    internal static JsonNode[] Cards(JsonNode snap,int filter)=>snap.Rows("abilities")
        .Where(a=>filter==0||a.Bool("isLearned")== (filter==1))
        .OrderBy(a=>a.Bool("canEquipCombat")||a.Str("category")=="combat"?0:a.Bool("canEquipUtility")||a.Str("category")=="utility"?1:a.Bool("isFallback")?2:3)
        .ThenBy(a=>a.Int("unlockLevel",1)).ThenBy(a=>a.Str("displayName"),StringComparer.Ordinal).ToArray();
    internal static JsonNode? AtSlot(JsonNode snap,int index)
    {
        var id=GameplayActions.SlotId(snap,index);return id.Length==0?null:snap.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id);
    }
    internal static int Position(JsonNode snap,JsonNode a)=>Enumerable.Range(0,6).FirstOrDefault(i=>a.Str("id").Length>0&&GameplayActions.SlotId(snap,i)==a.Str("id"),-1);
    internal static string Badge(JsonNode snap,JsonNode a){int i=Position(snap,a);return !a.Bool("isLearned")?"Locked":i>=0?Slots[i]:"Learned";}
    internal static string Cooldown(JsonNode a)
    {
        double? seconds=a.At("currentValues").At("cooldownMilliseconds")!=null?a.At("currentValues").Num("cooldownMilliseconds")/1000:a.At("cooldownSeconds")!=null?a.Num("cooldownSeconds"):null;
        return seconds==null?"":seconds<=0?"Instant":seconds.Value.ToString("0.##",CultureInfo.InvariantCulture)+"s";
    }
    internal static string Category(JsonNode a)=>EquipmentRequirements.Humanize(a.Str("category"));
    internal static string Info(JsonNode a)
    {
        var v=a.At("currentValues");var category=Category(a);
        if(v==null)return category;
        var cost=v.Num("resourceCost");return string.Join(" • ",new[]{category,cost==0?"Free":$"{cost.ToString("0.##",CultureInfo.InvariantCulture)} {v.Str("resourceName")}"}.Where(s=>s.Length>0));
    }
    internal static string Lines(params string[] lines)=>string.Join("\n",lines.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct());
    internal static string Description(JsonNode a)=>Lines(a.Str("summary"),a.Str("description"),string.Join("\n",GameplayActions.Strings(a.At("currentValues"),"effectLines")),string.Join("\n",GameplayActions.Strings(a.At("currentValues"),"conditionalLines")),a.Str("tacticalHint"));
    internal static string Unlock(JsonNode a,string? talentName=null)=>Lines(a.Str("acquisitionSource","baseline") switch
    {
        "level"=>$"Level {a.Int("unlockLevel",1)}", "talent"=>"Talent • "+(talentName??a.Str("displayName")), "baseline"=>"Starting ability",var s=>s
    },a.Bool("isReservedUtility")?"Reserved class command":"",a.Bool("canUseWorldAction")?"Available as a world action":"");
    internal static ImageSource? Icon(UiCatalog catalog,JsonNode? a)=>a==null?null:catalog.AbilityGraphic(a.Str("iconKey"),a.Str("id"));
    internal static ImageSource? SlotIcon(UiCatalog catalog,JsonNode snap,int index)=>index switch {6=>catalog.AbilityGraphic("ability_consumable"),7=>catalog.AbilityGraphic("ability_retreat"),_=>Icon(catalog,AtSlot(snap,index))};
    internal static string SlotName(JsonNode snap,int index)=>index switch {7=>"Retreat",6=>GameplayActions.SlotId(snap,6).Length>0?"Assigned":"Empty",_=>AtSlot(snap,index).Str("displayName","Empty")};
    internal static string SlotHint(JsonNode snap,int index)=>index switch {6=>"Inventory",5=>"Automatic",_=>AtSlot(snap,index) is {} a?a.Bool("isReservedUtility")?"Reserved":"Details":"Browse abilities"};
}
