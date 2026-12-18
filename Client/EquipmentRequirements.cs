using System.Globalization;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Display the server's class restrictions. Never infer eligibility from the
// selected character's level or missing names; the comparison remains authority.
internal static class EquipmentRequirements
{
    private static JsonNode? Source(JsonNode? primary,JsonNode? fallback,string key)
    {
        if(primary.At(key)!=null)return primary;
        // Only fall back to an inventory snapshot for the very same item.
        return primary.Str("inventoryItemId") is {Length:>0} id&&id==fallback.Str("inventoryItemId")?fallback:null;
    }
    internal static string Humanize(string value)=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.Replace('_',' ').Replace('-',' ').Trim().ToLowerInvariant());
    private static string FromClassId(string id)
    {
        if(id.StartsWith("class.",StringComparison.OrdinalIgnoreCase)||id.StartsWith("class_",StringComparison.OrdinalIgnoreCase))id=id[6..];
        return Humanize(id.Replace('.',' '));
    }
    internal static string Classes(JsonNode? item,JsonNode? fallback=null)
    {
        var names=GameplayActions.Strings(Source(item,fallback,"allowedClassNames"),"allowedClassNames").Where(n=>!string.IsNullOrWhiteSpace(n)).Select(n=>n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(names.Length>0)return string.Join(", ",names);
        var ids=GameplayActions.Strings(Source(item,fallback,"allowedClassIds"),"allowedClassIds").Where(n=>!string.IsNullOrWhiteSpace(n)).Select(FromClassId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(ids.Length>0)return string.Join(", ",ids);
        if(Source(item,fallback,"allowedClassNames").At("allowedClassNames") is JsonArray||Source(item,fallback,"allowedClassIds").At("allowedClassIds") is JsonArray)return "All classes";
        return "Class not specified";
    }
    internal static int MinimumLevel(JsonNode? item,JsonNode? fallback=null)=>Math.Max(1,Source(item,fallback,"minimumClassLevel").Int("minimumClassLevel",1));
    internal static string Summary(JsonNode? item,JsonNode? fallback=null)=>item==null?"":$"{Classes(item,fallback)} • Level {MinimumLevel(item,fallback)}";
    internal static bool Restricted(JsonNode? item,JsonNode? fallback=null)=>Source(item,fallback,"canEquipForCurrentClass") is {} state&&state.At("canEquipForCurrentClass")!=null&&!state.Bool("canEquipForCurrentClass");
    internal static string Status(JsonNode? item,JsonNode? fallback=null)=>Restricted(item,fallback)?Source(item,fallback,"equipmentRestrictionMessage").Str("equipmentRestrictionMessage","Requirements not met"):"Requirements met";
    internal static string Metadata(JsonNode? item)
    {
        var type=string.Join(" ",new[]{Humanize(item.Str("rarity")),Humanize(item.Str("itemType",item.Str("category")))}.Where(x=>x.Length>0));
        var hand=item.Str("weaponHandedness");if(hand.Length>0)type=string.Join(" • ",new[]{type,hand.Equals("two_hand",StringComparison.OrdinalIgnoreCase)?"Two-handed":Humanize(hand)}.Where(x=>x.Length>0));return type;
    }
}
