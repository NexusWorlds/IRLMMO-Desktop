using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IRLMMO.Desktop;

// CraftBrowser.kt. The catalogue already accounts for tool, storage, skill and bag restrictions.
internal sealed class CraftBook(JsonNode data)
{
    internal sealed record Entry(JsonNode Recipe,int Order,string Type,string Tier,string[] Classes,string Keywords,int Limit,string Reason){
        internal string Scope=>Classes.Length==0?"Shared":string.Join(", ",Classes);
        internal JsonNode? Primary=>Recipe.Rows("outputs").FirstOrDefault();
    }
    internal record Filter(string Query="",string Type="",string Tier="",string Class="",int Ready=0);
    internal JsonNode Data=>data;
    internal string Source=>data.Str("materialSource","bag_only");
    internal string[] Sources=>Strings(data,"allowedMaterialSources");
    internal static string[] Strings(JsonNode? n,string key)=>n.At(key) is JsonArray a?a.Select(x=>x?.ToString().Trim().ToLowerInvariant()??"").Where(x=>x!="").ToArray():[];
    internal static string SourceName(string key)=>key switch{
        "bag_only"=>"Character Bag","shared_storage_only"=>"Shared Storage","bag_and_shared_storage"=>"Bag, then Shared Storage",_=>key.Replace('_',' ')};
    internal static string Title(string s)=>string.Join(" ",s.Split('_',StringSplitOptions.RemoveEmptyEntries).Select(w=>char.ToUpperInvariant(w[0])+w[1..]));
    static string[] Classes(JsonNode o){
        if(o.At("allowedClassIds") is JsonArray)return Strings(o,"allowedClassIds");
        if(o.At("classEligibility") is JsonArray)return Strings(o,"classEligibility");
        var id=o.Str("itemDefinitionId").ToLowerInvariant();
        if(id.StartsWith("chloromancer_heartleaf_")||id=="chloromancer_heartthorn")return ["chloromancer"];
        var match=Regex.Match(id,"^crafted_(?:blacksmithing|tailoring|leatherworking)_(bard|chloromancer|dark_knight|hunter|mage|necromancer|paladin|priest|warlock|warrior)_");
        return match.Success?[match.Groups[1].Value]:[];
    }
    static (int,string) Category(string profession,string id,string label){
        if(id is "frostlight_garland" or "frostlight_bell_wreath" or "frostlight_stockings" or "frostlight_lights")return (-1,"Festival Decorations");
        bool Ends(string s)=>id.EndsWith("_"+s)||label.EndsWith(" "+s);
        bool Matches(string s)=>id.Contains(s.Replace(' ','_'))||label.Contains(s);
        bool Any(string suffixes,string phrases)=>suffixes.Split(' ').Any(s=>id.EndsWith("_"+s))||phrases.Split(' ').Any(s=>label.Contains(" "+s.Replace('_',' ')));
        if(profession=="alchemy"){
            if(Matches("healing potion"))return (10,"Healing Potions");
            if(Matches("mana potion"))return (11,"Mana Potions");
            if(Matches("fortitude elixir"))return (12,"Fortitude Elixirs");
            if(Matches("prowess elixir")||Matches("offensive elixir"))return (13,"Prowess Elixirs");
            return (0,"Bottles & Components");
        }
        if(id.StartsWith("inventory_expansion_")||id.StartsWith("storage_expansion_")||label.Contains("inventory expansion")||label.Contains("shared storage expansion"))return (15,"Storage");
        if(Ends("belt")||label.Contains(" belt of "))return (25,"Belts");
        if(id.Contains("tailoring_back")||id.Contains(".back.")||Ends("cloak")||label.Contains(" cloak of "))return (26,"Back");
        if(id.Contains("tailoring_face")||id.Contains(".face.")||Any("mask masque visor","mask masque visor"))return (27,"Face");
        if(Ends("ring"))return (40,"Rings");
        if(Ends("necklace"))return (41,"Necklaces");
        if(Ends("shield"))return (31,"Shields");
        if(Any("head headguard greathelm helm helmet hood hat cap headpiece","headguard greathelm helm helmet hood hat cap headpiece"))return (20,"Head");
        if(Any("hands gauntlets gloves","gauntlets gloves"))return (22,"Hands");
        if(Any("legs greaves legplates leggings trousers pants","robe_hem greaves legplates leggings trousers pants"))return (23,"Legs");
        if(Any("feet boots sabatons shoes","boots sabatons shoes"))return (24,"Feet");
        const string chest="breastplate cuirass chest robe tunic vest coat", weapons="great_axe sword mace axe staff scepter bow lute wand grimoire heartthorn";
        if(Any(chest,chest))return (21,"Chest");
        if(Any(weapons,weapons))return (30,"Weapons");
        return profession is "blacksmithing" or "leatherworking" or "tailoring"?(0,"Materials & Components"):(90,"Other");
    }
    static string Tier(string p,int n){
        n=Math.Clamp(n,1,5);
        string[] names=p switch{
            "alchemy"=>["Verdant","Umbral","Radiant","Lunar","Astral"],
            "blacksmithing"=>["Copper","Iron","Steel","Blacksteel","Graveiron"],
            "leatherworking"=>["Roughhide","Coarsehide","Hardened Hide","Direhide","Primal Hide"],_=>[]};
        return (names.ElementAtOrDefault(n-1)??"Tier "+n)+$" (Levels {n*10-9}-{n*10})";
    }
    static Entry Parse(JsonNode r,bool available){
        var first=r.Rows("outputs").FirstOrDefault();
        string name=r.Str("name",r.Str("recipeDefinitionId")),p=r.Str("professionId").ToLowerInvariant();
        var (order,type)=Category(p,first.Str("itemDefinitionId").ToLowerInvariant(),(first.Str("itemName")+" "+name).Trim().ToLowerInvariant());
        var classes=r.Rows("outputs").SelectMany(Classes).Distinct().Select(Title).ToArray();
        string tier=Tier(p,r.Int("recipeTier",1));
        var text=string.Join(" ",classes.Append(name).Append(type).Append(tier)
            .Concat(r.Rows("outputs").Select(o=>o.Str("itemName")+" "+o.Str("itemDefinitionId").Replace('_',' ').Replace('.',' ')))
            .Concat(r.Rows("ingredients").Select(i=>i.Str("itemName"))));
        int limit=available&&r.Bool("eligible")?Math.Clamp(r.Int("maximumCraftableQuantity"),0,20):0;
        string reason=!available?"Station unavailable":limit>0?"Ready x "+limit:!r.Bool("professionUnlocked")?"Profession locked":
            r.Int("minimumStationTier",1)>r.Int("stationTier",1)?"Station tier "+r.Int("minimumStationTier"):
            r.Int("characterProfessionLevel")<r.Int("requiredProfessionLevel",1)?"Skill "+r.Int("requiredProfessionLevel",1):
            !r.Bool("toolAvailable")&&r.Str("requiredToolCategory")!=""?"Tool needed":
            r.Rows("ingredients").Any(i=>i.Long("selectedQuantityAvailable")<i.Long("quantityPerCraft"))?"Missing materials":
            !r.Bool("outputCapacityAvailable")?"Bag full":"Unavailable";
        return new(r,order,type,tier,classes,text,limit,reason);
    }
    internal Entry[] Entries {get;}=data.Rows("recipes").Where(r=>r.Bool("isLearned")).Select(r=>Parse(r,data.Bool("craftCommitAvailable")))
        .OrderBy(e=>e.Order).ThenBy(e=>e.Type).ThenBy(e=>e.Recipe.Int("recipeTier",1)).ThenBy(e=>e.Recipe.Int("requiredProfessionLevel",1))
        .ThenBy(e=>e.Recipe.Str("name"),StringComparer.OrdinalIgnoreCase).ToArray();
    internal Entry[] Search(Filter f){
        var words=f.Query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        return Entries.Where(e=>(f.Type==""||e.Type==f.Type)&&(f.Tier==""||e.Tier==f.Tier)&&
            (f.Class==""||e.Classes.Contains(f.Class)||f.Class=="Shared"&&e.Classes.Length==0)&&
            (f.Ready==0||f.Ready==1==(e.Limit>0))&&words.All(w=>e.Keywords.Contains(w,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    internal JsonObject Request(Entry e,int quantity){
        if(!Entries.Any(x=>ReferenceEquals(x,e))||quantity<1||quantity>e.Limit||e.Recipe.Str("recipeDefinitionId")==""||
            data.Long("stationRowVersion")<0||data.Long("inventoryContentRevision")<0||e.Recipe.Long("recipeRowVersion")<0)
            throw new InvalidOperationException("Refresh this station before crafting.");
        return new JsonObject{
            ["instanceId"]=data.Str("instanceId"),["clientActionId"]=Guid.NewGuid().ToString(),["recipeDefinitionId"]=e.Recipe.Str("recipeDefinitionId"),
            ["quantity"]=quantity,["materialSource"]=Source,["expectedStationRowVersion"]=data.Long("stationRowVersion"),
            ["expectedRecipeRowVersion"]=e.Recipe.Long("recipeRowVersion"),["expectedInventoryContentRevision"]=data.Long("inventoryContentRevision"),
            ["expectedSharedStorageContentRevision"]=data.At("sharedStorageContentRevision")?.DeepClone()};
    }
}
