using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

internal sealed record CreatureActorInfo(bool Selectable,double Reach,string ActiveEncounter,bool CanAssist,string Disposition="neutral",double HealthRatio=1,string LifeState="alive",string Animation="idle",string Rank="standard",bool WorldEvent=false,long StateVersion=0,int DungeonCycle=-1,bool DungeonBoss=false,double EventScale=1)
{
    public static CreatureActorInfo Parse(JsonNode n)=>new(n.At("isSelectable")==null||n.Bool("isSelectable"),Math.Max(1,n.Num("interactionRadiusMeters",12)),n.Str("activeEncounterId"),n.Bool("canAssist"),n.Str("disposition").Trim().ToLowerInvariant() switch{"passive"=>"passive","hostile"=>"hostile",_=>"neutral"},Math.Clamp(n.Num("healthPercent",0)/100,0,1),n.Str("lifeState").Trim().ToLowerInvariant() switch{"defeated"=>"defeated","despawned"=>"despawned","respawning"=>"respawning",_=>"alive"},n.Str("mapAnimationState","idle").Trim().ToLowerInvariant(),n.Str("rank","standard"),n.Bool("isWorldEventCreature"),long.TryParse(n.Str("stateVersion"),out var version)?version:0);
    public bool CanFight(WorldActor a,GeoPoint local)=>Selectable&&Reach>0&&LifeState=="alive"&&local.Valid&&a.Point.Valid&&local.Distance(a.Point)<=Reach&&(ActiveEncounter.Length==0||CanAssist);
}
internal static class CombatApi
{
    public static JsonNode? Snapshot(JsonNode? n)=>n.At("combatSession")??n.At("session")??n.At("combat").At("session")??n.At("combatConsumable").At("session")??(n.Str("combatSessionId").Length>0?n:null);
    public static long EventSequence(JsonNode? n)=>long.TryParse(n.Str("sequence"),out var v)?v:0;
    public static long Version(JsonNode? n)=>long.TryParse(n.Str("stateVersion"),out var v)?v:0;
    public static JsonNode? Player(JsonNode? s,string character)=>s.Rows("participants").FirstOrDefault(p=>p.Str("participantKind")=="character"&&p.Str("characterId").Equals(character,StringComparison.OrdinalIgnoreCase));
    public static bool CanAccept(JsonNode? old,JsonNode? next,string character)=>next!=null&&next.Str("combatSessionId").Length>0&&Player(next,character)!=null&&(old==null||old.Str("combatSessionId")==next.Str("combatSessionId")&&(Version(next)>Version(old)||Version(next)==Version(old)&&
        (!long.TryParse(old.Str("simulationTick"),out var prior)||!long.TryParse(next.Str("simulationTick"),out var tick)||tick>=prior)));
    internal static IEnumerable<JsonNode> Enemies(JsonNode s)=>s.Rows("participants").Where(p=>p.Str("team")=="enemies")
        .OrderBy(p=>p.Str("displayName"),StringComparer.Ordinal).ThenBy(p=>p.Str("participantId"),StringComparer.Ordinal);
    public static bool Terminal(JsonNode? s)=>s.Str("status") is "victory" or "defeat" or "defeated" or "retreated" or "abandoned" or "withdrawn" or "closed";
    public static bool Living(JsonNode p)=>p.Num("currentHealth")>0&&p.Str("state") is not ("downed" or "incapacitated" or "withdrawn" or "retreated");
    public static bool IsCharacter(JsonNode? p)=>p.Str("participantKind") is "character" or "party_assistant";
    public static string DefaultLine(string cls)=>cls.ToLowerInvariant() is "mage" or "hunter" or "bard" or "necromancer" or "chloromancer" or "warlock"?"rear":"front";
    public static string Line(JsonNode p)=>p.Str("formationLine").ToLowerInvariant() is "rear" or "front" ? p.Str("formationLine").ToLowerInvariant():DefaultLine(p.Str("classId"));
    // Android CombatPresentationPolicy.requestedLine: the TARGET's line,
    // not the acting character's line. A rear-line Hunter can shoot a front-line creature.
    public static string RequestedLine(JsonNode player,JsonNode? target)=>target==null?DefaultLine(player.Str("classId")):Line(target);
    public static JsonNode? OwnedPet(JsonNode? session,JsonNode? owner)=>session.Rows("participants").FirstOrDefault(p=>p.Str("participantKind")=="class_pet"&&p.Str("ownerParticipantId").Equals(owner.Str("participantId"),StringComparison.OrdinalIgnoreCase)&&p.Str("team")==owner.Str("team")&&(owner.Str("classId") switch{"warlock"=>p.Str("classId") is "warlock_bound_demon" or "warlock_ascendant_demon","necromancer"=>p.Str("classId") is "necromancer_skeleton_soldier" or "necromancer_skeleton_warrior" or "necromancer_skeleton_warlord",_=>true}));
    public static bool PetMenu(string id)=>id is "hunter_pet_commands" or "necromancer_command_undead" or "warlock_command_demon";
    public static bool PetTarget(string id)=>id is "hunter_tend_companion" or "hunter_revive_companion" or "hunter_pack_ward" or "necromancer_mend_undead" or "necromancer_reanimate" or "necromancer_frenzied_dead" or "warlock_lifepledge" or "warlock_rebind_demon";
    public static bool NeedsAlly(JsonNode? a)=>!PetTarget(a.Str("id"))&&(a.Str("targetRule") is "ally_any" or "ally_downed"||a.Str("id")=="mage_stillglass_ward");
    public static JsonNode? Target(JsonNode s,JsonNode player,JsonNode? ability,string enemy,string ally,DateTimeOffset? at=null,JsonNode? definitions=null)
    {
        var all=s.Rows("participants");var friends=all.Where(p=>p.Str("team")==player.Str("team"));var foes=Enemies(s).Where(Living);var rule=ability.Str("targetRule","enemy").ToLowerInvariant();var id=ability.Str("id");
        if(PetTarget(id))return OwnedPet(s,player);
        if(rule=="self"||id=="mage_unravel")return player;
        if(id=="mage_stillglass_ward"&&ability!=null)return CombatClassPolicy.AllyTargets(s,player,ability,at??DateTimeOffset.UtcNow).FirstOrDefault(p=>p.Str("participantId")==ally);
        if(rule.StartsWith("ally")){
            if(rule=="ally_lowest_health")return friends.Where(Living).OrderBy(p=>p.Num("currentHealth")/Math.Max(1,p.Num("maximumHealth"))).FirstOrDefault();
            if(rule=="ally_downed")return friends.FirstOrDefault(p=>p.Str("participantId")==ally&&CombatClassPolicy.DownedAlly(player,p));
            var selected=ability==null?null:CombatClassPolicy.AllyTargets(s,player,ability,at??DateTimeOffset.UtcNow).FirstOrDefault(p=>p.Str("participantId")==ally);if(NeedsAlly(ability))return selected;
            return selected??friends.FirstOrDefault(p=>IsCharacter(p)&&Living(p))??friends.FirstOrDefault(Living)??player;
        }
        var selectedEnemy=foes.FirstOrDefault(p=>p.Str("participantId")==enemy)??foes.FirstOrDefault();
        if(id is "hunter_trick_shot" or "warrior_break_step" or "mage_still_the_loom"){
            var now=at??DateTimeOffset.UtcNow;var cast=CombatClassPolicy.Interrupt(s,definitions,enemy,now);
            return cast.Left>CombatTiming.LandsIn(s,player,ability,now)?cast.Target:null;
        }
        return selectedEnemy??(rule.StartsWith("enemy")||rule=="contextual"?null:player);
    }
    public static string[] PetCommands(JsonNode? session,JsonNode? player,JsonNode? learned)
    {
        var pet=OwnedPet(session,player);if(pet==null)return [];
        string cls=player.Str("classId");string[] ids=cls switch{
            "hunter"=>["hunter_tend_companion","hunter_revive_companion","hunter_focus_target","hunter_recall_companion","hunter_pack_ward"],
            "necromancer"=>["necromancer_mend_undead","necromancer_reanimate","necromancer_focus_target","necromancer_recall","necromancer_frenzied_dead","necromancer_risen_wrath"],
            "warlock"=>["warlock_focus_target","warlock_recall","warlock_rebind_demon","warlock_lifepledge"],_=>[]};
        bool down=!Living(pet);bool hasEnemy=session.Rows("participants").Any(p=>p.Str("team")=="enemies"&&Living(p));var utility=GameplayActions.Strings(player.At("loadout"),"utilityAbilityIds");
        if(cls=="necromancer"&&player.At("loadout")!=null&&!utility.Contains("necromancer_command_undead"))return [];
        return ids.Where(id=>{
            bool revive=id.Contains("revive")||id.Contains("reanimate")||id.Contains("rebind");
            if(down)return revive;
            if(revive)return false;
            if(id.Contains("tend")||id.Contains("mend"))return pet.Num("currentHealth")<pet.Num("maximumHealth");
            if((id.EndsWith("focus_target")||id.EndsWith("risen_wrath"))&&!hasEnemy)return false;
            if(id=="warlock_lifepledge")return utility.Contains(id);
            if(id is "necromancer_frenzied_dead" or "necromancer_risen_wrath"&&player.At("classEngineState").At("talentRules") is JsonObject)return CombatTiming.Talent(player,id.EndsWith("risen_wrath")?"necromancerRisenWrathUnlocked":"necromancerFrenziedDeadUnlocked")>0;
            if(id.EndsWith("ward")||id.EndsWith("frenzied_dead")||id.EndsWith("risen_wrath"))return learned.Rows("abilities").Any(a=>a.Str("id")==id&&a.Bool("isLearned"));
            return true;
        }).ToArray();
    }
    public static string EngineLabel(JsonNode? s,JsonNode? player)
    {
        if(player==null)return "";var state=player.At("classEngineState");string cls=player.Str("classId");
        if(cls is "hunter" or "necromancer" or "warlock"){
            var pet=OwnedPet(s,player);
            if(pet!=null){string name=pet.Str("displayName","Companion");if(!Living(pet))return name+" • Down";
                var action=s.Rows("actions").FirstOrDefault(a=>a.Str("actionId")==pet.Str("currentActionId")&&a.Str("status")=="committed");
                var target=s.Rows("participants").FirstOrDefault(p=>p.Str("participantId")==action.Str("targetParticipantId")&&p.Str("team")=="enemies");
                return $"{name} {Math.Clamp(pet.Num("currentHealth")/Math.Max(1,pet.Num("maximumHealth"))*100,0,100):0}% • Auto"+(target==null?"":" → "+target.Str("displayName"));
            }
            if(cls=="hunter")return "Fieldcraft: "+EquipmentRequirements.Humanize(state.Str("fieldcraft","ready"));
        }
        return cls switch{
            "warrior"=>$"Edge: {EquipmentRequirements.Humanize(state.Str("edge","unset"))} ({state.Int("edgeMarks")}/3)",
            "priest"=>$"Grace: {state.Int("grace")} / 3",
            "paladin"=>$"Oath: {state.Int("oath")} / 3",
            "bard"=>"Harmony: "+EquipmentRequirements.Humanize(state.Str("bardMode","dissonant")),
            "dark_knight"=>$"Corruption: {state.Num("corruption",player.Num("currentResource")):0}",
            "chloromancer"=>$"Lifeweave: {state.Num("lifeweaveDamageRemainder"):0.0}",
            _=>player.Num("maximumResource")>0?$"{EquipmentRequirements.Humanize(cls)}  {player.Num("currentResource"):0} / {player.Num("maximumResource"):0}":EquipmentRequirements.Humanize(cls)
        };
    }
    public static double CooldownRemaining(JsonNode? p,string id,DateTimeOffset now)
    {
        double remaining=0;foreach(var key in new[]{id,"combat_global"})if((key!="combat_global"||!PetMenu(id))&&DateTimeOffset.TryParse(p.At("cooldowns").Str(key),out var t))remaining=Math.Max(remaining,(t-now).TotalSeconds);return remaining;
    }
    public static JsonNode? Loadout(JsonNode? p,JsonNode? loaded=null)=>loaded!=null&&loaded.Str("classId").Equals(p.Str("classId"),StringComparison.OrdinalIgnoreCase)?loaded:p.At("loadout");
    // Compose the independently fetched Android combat loadout for presentation.
    // The revision, actions and every other gameplay field are server-owned.
    internal static bool TerminalError(string code)=>code.Trim().ToLowerInvariant() is
        "encounter_not_active" or "encounter_acknowledge_failed" or "active_combat_session_not_found" or "combat_session_not_found" or "combat_session_closed";

    // Cross-group targets are display-only. Never add them to the ally selector.
    internal static JsonNode Scope(JsonNode session,string character){
        var group=Player(session,character).Str("raidGroupId");
        if(string.IsNullOrWhiteSpace(group))return session;
        var members=session.Rows("participants").Where(p=>IsCharacter(p)&&p.Str("raidGroupId")==group).Select(p=>p.Str("participantId")).Where(id=>id.Length>0).ToHashSet();
        var targets=session.Rows("participants").Where(p=>p.Str("team")=="enemies").Select(p=>p.Str("focusTargetParticipantId")).ToHashSet();
        var copy=session.DeepClone();var rows=(JsonArray)copy["participants"]!;var focus=new JsonArray();
        for(int i=rows.Count-1;i>=0;i--){
            if(rows[i] is not {} row||row.Str("team")=="enemies"||members.Contains(row.Str("participantId"))||members.Contains(row.Str("ownerParticipantId")))continue;
            rows.RemoveAt(i);
            if(targets.Contains(row.Str("participantId")))focus.Add(row);
        }
        copy["raidFocusTargets"]=focus;
        return copy;
    }
    internal static JsonNode? Focus(JsonNode session,JsonNode? enemy){
        var id=enemy.Str("focusTargetParticipantId");
        if(id=="")id=session.Rows("attention").Where(a=>a.Str("enemyParticipantId")==enemy.Str("participantId")).MaxBy(a=>a.Num("score")).Str("targetParticipantId");
        return id==""?null:session.Rows("participants").Concat(session.Rows("raidFocusTargets")).FirstOrDefault(p=>p.Str("participantId").Equals(id,StringComparison.OrdinalIgnoreCase));
    }
    public static JsonNode WithLoadout(JsonNode s,string character,JsonNode? loaded){s=Scope(s,character);var p=Player(s,character);if(p==null||loaded==null||!ReferenceEquals(Loadout(p,loaded),loaded))return s;var copy=s.DeepClone();Player(copy,character)!["loadout"]=loaded.DeepClone();return copy;}
    public static string[] Slots(JsonNode? p,JsonNode? loaded=null){var l=Loadout(p,loaded);var c=GameplayActions.Strings(l,"combatAbilityIds");var u=GameplayActions.Strings(l,"utilityAbilityIds");return [c.ElementAtOrDefault(0)??"",c.ElementAtOrDefault(1)??"",c.ElementAtOrDefault(2)??"",u.ElementAtOrDefault(0)??"",u.ElementAtOrDefault(1)??"",l.Str("fallbackAbilityId"),"combat_bag","retreat"];}
    public static object Action(JsonNode s,string ability,JsonNode? target,string line)=>new{clientActionId=Guid.NewGuid().ToString(),abilityId=ability,targetParticipantId=target.Str("participantId") is {Length:>0} id?id:null,requestedLine=line,knownStateVersion=Version(s)};
    public static object Consumable(JsonNode s,JsonNode item)=>new{clientActionId=Guid.NewGuid().ToString(),inventoryItemId=GameplayActions.Id(item,"inventoryItemId"),expectedInventoryItemRowVersion=GameplayActions.Version(item,"rowVersion"),knownStateVersion=Version(s)};
    public static bool PendingRelease(JsonNode s,JsonNode? player)=>!Terminal(s)&&s.At("defeatRelease").Bool("isPending")&&player.Str("state") is "downed" or "incapacitated";
    public static bool CanRelease(JsonNode s,JsonNode? player,DateTimeOffset now)=>PendingRelease(s,player)&&CombatTiming.Until(s.At("defeatRelease"),"releaseAvailableAt",now)<=0;
    public static object Command(JsonNode s)=>new{clientActionId=Guid.NewGuid().ToString(),knownStateVersion=Version(s)};
    public static string Path(string id)=>"/api/game/combat/sessions/"+Uri.EscapeDataString(id);
    public static Task<JsonNode> Mutation(GameApi api,string id,string action,object body,CancellationToken ct)=>api.SendAsync(HttpMethod.Post,Path(id)+"/"+action,body,ct:ct,acceptedStatus:HttpStatusCode.Conflict);
    public static async Task<HubConnection> Connect(GameApi api,string id,Action<JsonNode> receive,CancellationToken ct)
    {
        var hub=new HubConnectionBuilder().WithUrl(api.Resolve("/realtime/combat"),api.ConfigureHub).Build();
        hub.On<JsonNode>("CombatSessionSnapshot",n=>{ClientTraffic.Current.Mark(ClientTraffic.Item.Snapshot);receive(n);});
        hub.On<JsonNode>("CombatActionResult",n=>{ClientTraffic.Current.Mark(ClientTraffic.Item.ActionResult);receive(n);});
        try{await hub.StartAsync(ct);await hub.InvokeAsync("JoinCombatSession",Guid.Parse(id),ct);return hub;}
        catch{await hub.DisposeAsync();throw;}
    }
}



