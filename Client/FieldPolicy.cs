using System.Text.Json.Nodes;
namespace IRLMMO.Desktop;

// Same order as ClassWorldSupportPresentationPolicy and ClassActionRadialMenuFactory.
internal static class FieldPolicy
{
    internal const string Cancel="class_cancel_world_action",PetCancel="class_companion_cancel_world_action";
    internal static string[] Support(string key)=>key switch{
        "priest"=>["priest_mend","priest_blessing_of_resolve"],
        "paladin"=>["paladin_renewing_light","paladin_blessing_of_courage"],
        "bard"=>["bard_restorative_refrain","bard_steadying_refrain"],
        "chloromancer"=>["chloromancer_green_mend"],
        _=>[]
    };
    internal static string Caption(string ability)=>ability switch{
        "priest_mend"=>"Mend","priest_blessing_of_resolve"=>"Blessing of Resolve",
        "paladin_renewing_light"=>"Renewing Light","paladin_blessing_of_courage"=>"Blessing of Courage",
        "bard_restorative_refrain"=>"Restorative Refrain","bard_steadying_refrain"=>"Steadying Refrain",
        "chloromancer_green_mend"=>"Green Mend","hunter_tend_companion"=>"Tend","hunter_revive_companion"=>"Revive",
        "hunter_switch_companion"=>"Switch","necromancer_mend_undead"=>"Mend","necromancer_reanimate"=>"Reanimate",
        "warlock_rebind_demon"=>"Rebind",_=>ability.Replace('_',' ')
    };
    internal static bool CompanionClass(string key)=>key is "hunter" or "warlock" or "necromancer";
    internal static bool Same(PetVisual? a,PetVisual? b)=>a!=null&&b!=null&&a.Id.Equals(b.Id,StringComparison.OrdinalIgnoreCase)
        &&a.AssetKey.Equals(b.AssetKey,StringComparison.OrdinalIgnoreCase);
    internal static JsonNode? Selected(JsonNode? data,PetVisual? pet){
        var chosen=data.Rows("hunterCompanions").Where(x=>x.Bool("isSelected")).ToArray();
        return chosen.Length==1&&pet!=null&&chosen[0].Str("companionId")!=""&&
            chosen[0].Str("visualAssetKey").Equals(pet.AssetKey,StringComparison.OrdinalIgnoreCase)?chosen[0]:null;
    }
    internal static JsonNode? Active(JsonNode? data)=>data.At("activeAction") is {} a&&a.Str("clientActionId")!=""&&a.Str("abilityId")!=""?a:null;
    internal static long Remaining(JsonNode? data,string until,long elapsed){
        if(!DateTimeOffset.TryParse(until,out var end))return 0;
        var start=DateTimeOffset.TryParse(data.Str("serverTimeUtc"),out var time)?time:DateTimeOffset.UtcNow;
        return Math.Max(0,(long)(end-start).TotalMilliseconds-Math.Max(0,elapsed));
    }
    internal static List<MapAction> Commands(string key,JsonNode? data,PetVisual? pet,bool recovery,bool busy,long elapsed){
        if(!key.Equals(data.Str("classId"),StringComparison.OrdinalIgnoreCase))data=null;
        if(Active(data) is {} active)return [new(pet==null?Cancel:PetCancel,"Cancel "+Caption(active.Str("abilityId")),!busy)];
        bool Allowed(string id)=>!busy&&data.At("availableAbilityIds") is JsonArray ids&&ids.Any(x=>id.Equals(x?.ToString(),StringComparison.OrdinalIgnoreCase));
        if(pet==null)return Support(key).Select(id=>new MapAction(id,Caption(id),Allowed(id))).ToList();
        if(!CompanionClass(key))return [];
        var selected=Selected(data,pet);
        bool down=selected.Bool("isDowned");
        List<MapAction> actions=[];
        if(!recovery&&key!="warlock"){
            string care=key=="hunter"?"hunter_tend_companion":"necromancer_mend_undead";
            actions.Add(new(care,Caption(care),Allowed(care)&&!down&&selected.Num("currentHealth")<selected.Num("maximumHealth")));
        }
        string ability=key switch{"warlock"=>"warlock_rebind_demon","necromancer"=>"necromancer_reanimate",_=>"hunter_revive_companion"};
        long remaining=Remaining(data,data.Str("hunterReviveCooldownEndsAt"),elapsed);
        long seconds=(remaining+999)/1000;
        string cooldown=seconds>=60?$"{seconds/60}:{seconds%60:00}":seconds+"s";
        actions.Add(new(ability,Caption(ability)+(down&&remaining>0?" "+cooldown:""),
            Allowed(ability)&&pet.CombatCapable&&down&&selected.Bool("isEligible")&&remaining==0));
        if(recovery)return actions;
        if(key=="hunter"&&selected!=null&&data.At("availableAbilityIds") is JsonArray choices&&choices.Any(x=>x?.ToString()=="hunter_switch_companion")){
            foreach(var alt in data.Rows("hunterCompanions").Where(c=>c.Bool("isEligible")&&!c.Bool("isSelected")&&!c.Bool("isDowned")&&c.Str("companionId")!=""))
                actions.Add(new("hunter_switch_companion:"+alt.Str("companionId"),"Select "+alt.Str("displayName"),!busy));
        }
        if(selected!=null)actions.Add(new("class_companion_rename","Rename",!busy));
        return actions;
    }
}

// Map actor IDs survive some form changes. Never transfer health by name or actor ID alone.
internal sealed class PetHealth
{
    PetVisual? observed;
    DateTimeOffset timestamp;
    internal (int Current,int Max)? For(PetVisual? pet)=>FieldPolicy.Same(observed,pet)?value:null;
    (int Current,int Max)? value;
    internal void Update(PetVisual? pet,JsonNode? source,bool projection){
        if(pet is not {CombatCapable:true})return;
        bool dated=DateTimeOffset.TryParse(source.Str("serverTimeUtc"),out var at);
        if(projection&&!dated||at<timestamp)return;
        var row=projection?FieldPolicy.Selected(source,pet):source.At("vitals").At("classPet").At("health");
        int max=(int)Math.Round(row.Num(projection?"maximumHealth":"maximum"),MidpointRounding.AwayFromZero);
        string field=projection?"currentHealth":"current";
        if(max<=0||row.At(field)==null)return;
        int hp=(int)Math.Round(row.Num(field),MidpointRounding.AwayFromZero);
        value=(projection&&row.Bool("isDowned")?0:Math.Clamp(hp,projection?1:0,max),max);
        observed=pet;timestamp=at;
    }
}
