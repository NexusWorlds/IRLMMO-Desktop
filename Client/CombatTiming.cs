using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Android authoritativeNow: anchor every accepted session to serverTimeUtc.
// A monotonic elapsed clock prevents Windows clock adjustments from jumping timers.
internal sealed class CombatClock
{
    DateTimeOffset? stamp;long observed;
    public DateTimeOffset Now=>stamp is {} at?at+Stopwatch.GetElapsedTime(observed):DateTimeOffset.UtcNow;
    public void Reset(){stamp=null;observed=0;}
    public void Observe(JsonNode? snapshot,TimeSpan elapsed=default){if(!DateTimeOffset.TryParse(snapshot.Str("serverTimeUtc"),out var at))return;at+=elapsed;if(stamp!=null&&at<=Now)return;stamp=at;observed=Stopwatch.GetTimestamp();}
}
// CombatProgressMonitor.kt counts simulation turns, even if state versions advance
// for queued actions. Polling a quiet hub must never cancel a committed action.
internal sealed class CombatProgress
{
    string? session;
    long tick=-1,lastProgress,nextCheck;
    internal void Observe(JsonNode value,long elapsed,bool fromPoll=false){
        var id=value.Str("combatSessionId");
        long.TryParse(value.Str("simulationTick"),out var current);
        if(session==id&&current<=tick)return;
        session=id;tick=current;lastProgress=elapsed;
        nextCheck=elapsed+(fromPoll?2000:8000);
    }
    internal bool Stalled(long elapsed)=>session!=null&&elapsed-lastProgress>=8000;
    internal bool ShouldPoll(JsonNode value,long elapsed){
        if(session!=value.Str("combatSessionId")||value.Str("status") is not ("preparing" or "active")||elapsed<nextCheck)return false;
        nextCheck=elapsed+5000;
        return true;
    }
    internal static string? Departure(JsonNode value,string character){
        if(string.IsNullOrWhiteSpace(character)||value.Str("status") is not ("preparing" or "active"))return null;
        return CombatApi.Player(value,character).Str("state") switch{
            "retreated"=>"You retreated.","withdrawn"=>"You left the fight.",_=>null};
    }
}

internal readonly record struct CombatCooldown(double Ability,double AbilityTotal,double Global,double GlobalTotal)
{
    public double Remaining=>Math.Max(Ability,Global);
    public double Total=>Global>Ability?GlobalTotal:AbilityTotal;
    public bool IsGlobal=>Global>Ability;
}
internal readonly record struct CombatCue(string Label="",string Mark="",double Window=0,bool Blocked=false,bool Recommended=false);

// Read-only presentation policies ported from CombatPresentationPolicy,
// CombatReactionTiming, HunterCombatPresentation and CombatTacticalPresentation.
// The server still validates every submitted action, including queued actions.
internal static class CombatTiming
{
    public static string Bonus(double seconds,string cls)=>seconds<2&&cls is not ("bard" or "paladin")?(Math.Ceiling(seconds*10)/10).ToString("0.0",CultureInfo.InvariantCulture)+"s":Math.Ceiling(seconds)+"s";
    public static double Until(JsonNode? node,string key,DateTimeOffset now)=>DateTimeOffset.TryParse(node.Str(key),out var t)?Math.Max(0,t.ToUnixTimeMilliseconds()-now.ToUnixTimeMilliseconds())/1000d:0;
    public static double Global(JsonNode? player,DateTimeOffset now)=>Until(player.At("cooldowns"),"combat_global",now);
    public static double Talent(JsonNode? p,string key)=>p.At("classEngineState").At("talentRules").Num(key);
    static JsonNode? AbilityValues(JsonNode? learned,string id)=>learned.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id).At("currentValues");
    public static CombatCooldown Cooldown(JsonNode? p,JsonNode? ability,JsonNode? defs,JsonNode? learned,DateTimeOffset now)
    {
        string id=ability.Str("id");double own=Until(p.At("cooldowns"),id,now),global=CombatApi.PetMenu(id)?0:Global(p,now);
        var values=AbilityValues(learned,id);double duration=ability.Num("cooldownMilliseconds")/1000;
        if(p.Str("classId") is "priest" or "chloromancer" or "necromancer"){
            string rule=id switch{"priest_purify"=>"priestPurifyCooldownReductionMilliseconds","priest_searing_light"=>"priestSearingLightCooldownReductionMilliseconds","chloromancer_withering_seed"=>"chloromancerWitheringSeedCooldownReductionMilliseconds",_=>""};
            if(rule!="")duration=Math.Max(id=="chloromancer_withering_seed"?2:0,duration-2*Math.Round(Talent(p,rule))/1000);
            duration=values.Num("cooldownMilliseconds",duration*1000)/1000;
        }
        return new(own,Math.Max(own,duration),global,Math.Max(global,defs.Num("globalCooldownMilliseconds")/1000));
    }
    public static bool QueueOccupied(JsonNode? p)=>p.At("queuedAction") switch{null=>false,JsonObject o=>o.Count>0,JsonValue v=>v.ToString() is not ("" or "{}" or "null"),_=>true};
    public static bool ActiveEffect(JsonNode e,string target,DateTimeOffset now)=>e.Str("targetParticipantId").Equals(target,StringComparison.OrdinalIgnoreCase)&&Until(e,"startedAt",now)==0&&Until(e,"expiresAt",now)>0;
    static double Effect(JsonNode s,JsonNode? p,string id,DateTimeOffset now)=>s.Rows("statusEffects").Where(e=>e.Str("effectDefinitionId")==id&&ActiveEffect(e,p.Str("participantId"),now)).Select(e=>Until(e,"expiresAt",now)).DefaultIfEmpty(0).Max();
    public static double Stun(JsonNode s,JsonNode? p,DateTimeOffset now)=>Math.Max(Effect(s,p,"enemy_stun",now),Effect(s,p,"angel_teal_lock",now));
    public static bool CanAct(JsonNode s,JsonNode? p,DateTimeOffset now)=>p!=null&&CombatApi.Living(p)&&!CombatApi.Terminal(s)&&!s.At("defeatRelease").Bool("isPending")&&Stun(s,p,now)<=0;
    public static double Cost(JsonNode? player,JsonNode? ability,JsonNode? learned)
    {
        if(CombatClassPolicy.ManaCost(player,ability) is {} effective)return effective;
        double cost=ability.Num("resourceCost");string cls=player.Str("classId");
        if(cls is "priest" or "chloromancer" or "necromancer")cost=AbilityValues(learned,ability.Str("id")).Num("resourceCost",cost);
        if(ability.Str("id")=="mage_draw_cinder")cost-=Talent(player,"drawCinderManaCostReduction");
        if(ability.Str("id")=="mage_draw_rime")cost-=Talent(player,"drawRimeManaCostReduction");
        return Math.Max(0,cost);
    }
    public static double LandsIn(JsonNode s,JsonNode p,JsonNode? ability,DateTimeOffset now)
    {
        string id=ability.Str("id");double start=Math.Max(Until(p,"readyAt",now),Math.Max(Global(p,now),Until(p.At("cooldowns"),id,now)));
        return start+CastDuration(s,p,ability,now,start)/1000;
    }
    public static double CastDuration(JsonNode s,JsonNode p,JsonNode? ability,DateTimeOffset now,double start){
        string id=ability.Str("id");double ms=ability.Num("commitmentMilliseconds");
        if(id is "hunter_read_the_sign" or "hunter_take_the_gap" or "hunter_snareline" or "hunter_pin_the_trail" or "hunter_scattershot" or "hunter_driving_shot" or "hunter_parting_shot" or "hunter_no_gap_wasted" or "hunter_loose_arrow")ms-=Talent(p,"hunterRangedTimingReductionMilliseconds");
        if(id=="chloromancer_verdant_torrent")ms=Math.Max(1000,ms-Talent(p,"chloromancerVerdantTorrentCommitmentReductionMilliseconds"));
        if(id=="mage_draw_rime")ms-=Talent(p,"drawRimeCommitmentReductionMilliseconds");
        double delay=Effect(s,p,"snareline_status",now)>start?1.35:1;
        return Math.Max(100,Math.Round(ms*(1-p.At("derivedValues").Num("commitment_speed_modifier"))*delay));
    }
    public static JsonNode? SelectedEnemy(JsonNode s,string selected)=>s.Rows("participants").FirstOrDefault(p=>p.Str("team")=="enemies"&&CombatApi.Living(p)&&p.Str("participantId")==selected)??CombatApi.Enemies(s).FirstOrDefault(CombatApi.Living);
    public static JsonNode? Cast(JsonNode s,JsonNode? actor,DateTimeOffset now)=>s.Rows("actions").FirstOrDefault(a=>a.Str("actionId")==actor.Str("currentActionId")&&a.Str("status")=="committed"&&Until(a,"resolvesAt",now)>0);
    public static bool Interruptible(JsonNode s,JsonNode? cast,JsonNode? defs)
    {
        if(cast==null)return false;
        var definition=defs.Rows("abilities").FirstOrDefault(a=>a.Str("id")==cast.Str("abilityId"));
        if(definition.At("canBeInterrupted")!=null)return definition.Bool("canBeInterrupted");
        return s.Rows("recentEvents").LastOrDefault(e=>e.Str("eventType")=="action_committed"&&e.At("payload").Str("actionId")==cast.Str("actionId")).At("payload").Bool("canBeInterrupted");
    }
    public static (double Left,double Window) Opening(JsonNode s,JsonNode p,JsonNode? enemy,DateTimeOffset now)
    {
        var active=s.Rows("statusEffects").Where(e=>e.Str("effectDefinitionId").StartsWith("opening_")&&ActiveEffect(e,enemy.Str("participantId"),now)).Select(e=>Until(e,"expiresAt",now)).Order().ToArray();
        if(active.Length==0)return (0,0);
        double left=active[^1];int index=0;
        var claims=s.Rows("actions").Where(a=>a.Str("abilityId")=="hunter_take_the_gap"&&a.Str("status")=="committed"&&a.Str("targetParticipantId")==enemy.Str("participantId")&&s.Rows("participants").Any(x=>x.Str("participantId")==a.Str("actorParticipantId")&&x.Str("classId")=="hunter"&&x.Str("team")==p.Str("team")&&CombatApi.Living(x)&&x.Str("currentActionId")==a.Str("actionId"))).Select(a=>Until(a,"resolvesAt",now)).Where(x=>x>0&&x<left).Order();
        foreach(double claim in claims){while(index<active.Length&&active[index]<=claim)index++;if(++index>=active.Length)return(left,claim);}
        return(left,left);
    }
    public static CombatCue Cue(JsonNode s,JsonNode p,JsonNode? ability,JsonNode? defs,string selected,DateTimeOffset now,JsonNode? learned=null)
    {
        string id=ability.Str("id");var enemy=SelectedEnemy(s,selected);double land=LandsIn(s,p,ability,now);var cast=Cast(s,enemy,now);double castLeft=Until(cast,"resolvesAt",now);
        if(id is "hunter_trick_shot" or "warrior_break_step" or "mage_still_the_loom"){var interrupt=CombatClassPolicy.Interrupt(s,defs,selected,now);return interrupt.Target==null?new("No interruptible action",Blocked:true):land>=interrupt.Left?new("Too late",Blocked:true):new("INTERRUPT NOW","CAST",interrupt.Left,Recommended:true);}
        if(ability!=null&&CombatClassPolicy.Cue(s,p,ability,defs,selected,now,learned) is {} classCue)return classCue;
        if(p.Str("classId")=="hunter"){
            var pet=CombatApi.OwnedPet(s,p);bool living=pet!=null&&CombatApi.Living(pet);bool down=pet!=null&&!living;
            var (left,window)=Opening(s,p,enemy,now);double boost=Math.Max(Effect(s,pet,"hunter_focused_companion",now),Effect(s,pet,"hunter_bear_focus",now));
            var ward=defs.Rows("abilities").FirstOrDefault(a=>a.Str("id")=="hunter_pack_ward");bool wardLearned=Talent(p,"hunterPackWardUnlocked")>0&&learned.Rows("abilities").Any(a=>a.Str("id")=="hunter_pack_ward"&&a.Bool("isLearned"));double wardCast=0;
            if(living&&ward!=null&&wardLearned){double wardLand=LandsIn(s,p,ward,now),wardFor=pet.Num("currentShield")>0?Effect(s,pet,"hunter_pack_ward",now):0;wardCast=s.Rows("participants").Where(e=>e.Str("team")=="enemies"&&CombatApi.Living(e)).Select(e=>Cast(s,e,now)).Where(a=>a!=null&&a.Str("targetParticipantId")==pet.Str("participantId")).Select(a=>Until(a,"resolvesAt",now)).Where(x=>x>wardFor&&x>wardLand&&x<wardLand+12).DefaultIfEmpty(0).Min();}
            if(id=="hunter_pet_commands")return pet==null?new("No eligible companion",Blocked:true):new(down?"Revive companion":"Command companion",down?"REVIVE":wardCast>0?"WARD":"",wardCast,Recommended:wardCast>0);
            if(id=="hunter_tend_companion"&&(!living||pet.Num("currentHealth")>=pet.Num("maximumHealth"))||id=="hunter_revive_companion"&&!down||id is "hunter_focus_target" or "hunter_recall_companion" or "hunter_pack_ward"&&!living)return new("Command unavailable",Blocked:true);
            if(id=="hunter_read_the_sign"&&window>land&&(!living||boost>land))return new("Opening already active",Blocked:true);
            if(id is "hunter_take_the_gap" or "hunter_driving_shot" or "hunter_no_gap_wasted"){
                if(left<=land)return id switch{"hunter_no_gap_wasted"=>new("Opening required",Blocked:true),"hunter_take_the_gap"=>new("No Opening at impact","-25%"),_=>new("Normal damage")};
                if(window<=land)return new("Another Hunter is taking the Gap");
                return new("Opening ready",id=="hunter_take_the_gap"?"USE":id=="hunter_driving_shot"?"KEEP":"RENEW",window,Recommended:true);
            }
            if(id=="hunter_snareline"&&Effect(s,enemy,"snareline_status",now)>land)return new("Snareline active",Blocked:true);
            if(id=="hunter_pin_the_trail"&&castLeft>land)return new("Delay cast by 0.3s","",castLeft,Recommended:true);
            if(id=="hunter_pack_ward")return !wardLearned?new("Command unavailable",Blocked:true):new("Shield companion","",wardCast,Recommended:wardCast>0);
        }
        if(p.Str("classId")=="paladin"){
            var state=p.At("classEngineState");double remaining(string prefix,bool target)=>!target||state.Str(prefix+"TargetId")==enemy.Str("participantId")?Math.Max(0,(state.Num(prefix+"UntilMs")-now.ToUnixTimeMilliseconds())/1000):0;
            bool shield=state.At("paladinShieldEquipped")==null||state.Bool("paladinShieldEquipped");int oath=state.Int("oath");double window=id switch{"paladin_guardians_verdict" when shield=>remaining("exposed",true),"paladin_steady_strike" when oath<2=>remaining("exposed",true),"paladin_aegis_ward" when shield=>remaining("verdict",false),"paladin_valiant_strike"=>remaining("counter",true),_=>0};
            string mark=id switch{"paladin_radiant_brand"=>"+2","paladin_steady_strike"=>window>land?"+2":"+1","paladin_valiant_strike" or "paladin_guardians_verdict" or "paladin_consecrated_blow" or "paladin_hammer_of_conviction"=>"+1","paladin_judgment_of_dawn"=>oath>=3?"FULL":"+1","paladin_aegis_ward" or "paladin_renewing_light" or "paladin_rallying_aegis" or "paladin_sacred_bulwark"=>oath>=3?"FULL":"3?",_=>""};
            return new(window>land?"Bonus window":"",mark,window>land?window:0,Recommended:window>land);
        }
        if(p.Str("classId")=="warrior"){
            var engine=p.At("classEngineState");
            int marks=Math.Clamp(engine.Int("edgeMarks"),0,3);bool shield=engine.Bool("warriorShieldEquipped"),bastion=shield&&(Talent(p,"warriorPerfectGuardCoefficientBonus")>0||Talent(p,"warriorPerfectGuardDurationBonusMilliseconds")>0);var family=ability.Str("actionFamily");
            if(id=="warrior_decisive_measure"&&(marks<3||!engine.Bool("warriorTwoHanded")))return new("Perfect Edge and two-handed weapon required",Blocked:true);
            if(id=="warrior_measured_cut"&&engine.Int("edgeMarks")>=3)return new("Perfect — Open Guard","OPEN",Recommended:true);
            if(id=="warrior_edge_unbroken"&&!engine.Bool("warriorTwoHanded"))return new("Two-handed weapon required",Blocked:true);
            if(id is "warrior_interpose" or "warrior_hold_the_line"&&!engine.Bool("warriorShieldEquipped"))return new("Shield required",Blocked:true);
            string edge=defs.At("warriorTactics")==null?"":id is "warrior_break_step" or "warrior_edge_unbroken"?marks==3?"KEEP":"":family is "strike" or "command" or "guard"?marks==3?(family=="strike"||family=="guard"&&bastion?"SPEND":"KEEP"):id=="warrior_decisive_measure"?"":family=="guard"||family!=engine.Str("lastResolvedFamily")?"+1":marks>1&&Effect(s,p,"warrior_edge_unbroken",now)<=land?"-1":"":"";
            if(id is "warrior_iron_turn" or "warrior_interpose"){
                bool self=id=="warrior_iron_turn";double duration=(self?4.5:4)+(shield?Talent(p,"warriorShieldGuardDurationBonusMilliseconds")/1000:0)+(marks==3&&bastion?Talent(p,"warriorPerfectGuardDurationBonusMilliseconds")/1000:0);
                var hits=s.Rows("participants").Where(e=>e.Str("team")=="enemies"&&CombatApi.Living(e)).Select(e=>Cast(s,e,now)).Where(c=>c!=null&&s.Rows("participants").Any(x=>x.Str("team")==p.Str("team")&&CombatApi.Living(x)&&x.Str("participantId")==c.Str("targetParticipantId")&&(x.Str("participantId")==p.Str("participantId"))==self)).Select(c=>Until(c,"resolvesAt",now)).Where(x=>x>land&&x<land+duration).Order().ToArray();if(hits.Length>0)return new("Incoming hit",edge,hits[0],Recommended:true);
            }
            if(family=="strike"){
                var windows=new[]{Effect(s,enemy,"warrior_perfect_expose",now),Effect(s,p,"warrior_disruptive_force",now)}.Where(x=>x>land).ToArray();
                if(windows.Length>0)return new("Strike bonus available",edge,windows.Min(),Recommended:true);
            }
            return new(ability.Str("summary"),edge);
        }
        return new(ability.Str("summary"));
    }
    public static bool CanSubmit(JsonNode s,JsonNode? p,JsonNode? ability,JsonNode? defs,JsonNode? learned,string selected,DateTimeOffset now)=>ability!=null&&CanAct(s,p,now)&&!QueueOccupied(p)&&Cooldown(p,ability,defs,learned,now).Remaining<=0&&p.Num("currentResource")+.0001>=Cost(p,ability,learned)&&!Cue(s,p!,ability,defs,selected,now,learned).Blocked;
    public static string Seconds(double seconds)=>seconds.ToString("0.0",CultureInfo.InvariantCulture)+"s";
}
