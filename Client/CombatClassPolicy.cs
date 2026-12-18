using System.Text.Json.Nodes;
using System.Globalization;

namespace IRLMMO.Desktop;

// Server-projected state from Android's BardCombatPresentation and phrasebook controller.
internal sealed class BardCombatState(JsonNode session,JsonNode player,JsonNode? definitions,JsonNode? learned,string selected,DateTimeOffset now)
{
    readonly JsonNode? state=player.At("classEngineState");
    public static bool IsNote(string id)=>id is "bard_root_note" or "bard_third_note" or "bard_fifth_note";
    public static string Note(string id)=>EquipmentRequirements.Humanize(id.Replace("bard_","").Replace("_note",""));
    public string Harmony=>state.Str("bardMode","dissonant").Equals("concordant",StringComparison.OrdinalIgnoreCase)?"Concordant":"Dissonant";
    public string[] Prefix=>GameplayActions.Strings(state,"bardPhraseAbilityIds");
    public double? Left=>Prefix.Length>0&&DateTimeOffset.TryParse(state.Str("bardPhraseExpiresAt"),out var end)?(end-now).TotalSeconds:null;
    public bool Expired=>Left<=0;
    public string[] Valid=>Expired?[]:GameplayActions.Strings(state,"bardValidNextAbilityIds").Where(IsNote).Distinct().ToArray();
    public bool Waiting=>CombatTiming.QueueOccupied(player)||player.Str("currentActionId").Length>0||player.Str("state")=="committed"||CombatTiming.Until(player,"readyAt",now)>0;
    public JsonNode[] Phrases=>learned.Rows("phrasebook").ToArray();
    JsonNode[] Matching=>Phrases.Where(p=>Notes(p).Length>Prefix.Length&&Notes(p).Take(Prefix.Length).SequenceEqual(Prefix)).ToArray();
    static string[] Notes(JsonNode p)=>GameplayActions.Strings(p,"noteAbilityIds");
    JsonNode? Enemy=>CombatTiming.SelectedEnemy(session,selected);
    public JsonNode? Mode(JsonNode phrase)=>phrase.At(Harmony.ToLowerInvariant());
    public double? PhraseCooldown(JsonNode phrase){var map=state.At("bardPhraseCooldownEndsAt");return DateTimeOffset.TryParse(map.Str(phrase.Str("phraseId")),out var end)?Math.Max(0,(end-now).TotalSeconds):null;}
    internal JsonNode[] Routes(string id)=>Matching.Where(p=>PhraseCooldown(p)==null&&Notes(p)[Prefix.Length]==id&&Valid.Contains(id)).ToArray();
    bool TooLate(JsonNode? ability)=>Left is {} left&&CombatTiming.LandsIn(session,player,ability,now)>=left;
    public string[] Playable=>Valid.Where(id=>definitions.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id) is {} a&&!TooLate(a)).ToArray();
    public string Line(){if(Expired)return "Phrase expired";if(Prefix.Length>0)return string.Join(" → ",Prefix.Select(Note))+(Left is {} l?" • "+CombatTiming.Seconds(l):"");var last=state.Str("bardLastPhraseDisplayName");if(last.Length>0&&DateTimeOffset.TryParse(state.Str("bardLastPhraseResolvedAt"),out var at)&&(now-at).TotalSeconds is >=0 and <1.6)return "✓ "+last;if(Valid.Length==0){var ends=Phrases.Select(PhraseCooldown).OfType<double>().ToArray();return ends.Length>0&&ends.Min()>0?"Notes in "+CombatTiming.Seconds(ends.Min()):"Waiting for notes";}int count=Valid.Sum(id=>Routes(id).Length);return count==0?"Choose a note":count==1?"1 phrase ready":$"{count} phrases ready";}
    public string BookStatus(JsonNode phrase){var cooldown=PhraseCooldown(phrase);if(cooldown!=null)return cooldown>0?CombatTiming.Seconds(cooldown.Value)+" left":"Updating";if(Expired||Valid.Length==0)return "Updating";var notes=Notes(phrase);if(notes.Length<=Prefix.Length||!Routes(notes[Prefix.Length]).Contains(phrase))return Prefix.Length==0?"Unavailable":"Other phrase";return Prefix.Length==0?"Ready":Playable.Contains(notes[Prefix.Length])?"Next • "+Note(notes[Prefix.Length]):"Too late";}
    static string RoleBadge(string role)=>role switch{"Enemy-line pressure"=>"LINE","Damage + accuracy disruption"=>"AIM↓","Damage + tempo disruption"=>"DELAY","Enemy damage suppression"=>"DMG↓","Party offense"=>"DMG↑","Single-target burst"=>"BURST","Immediate party recovery"=>"HEAL","Party mitigation"=>"GUARD","Sustained party recovery"=>"REGEN","Party shielding"=>"WARD","Emergency single-target recovery"=>"SAVE",_=>""};
    public CombatCue Cue(JsonNode ability){string id=ability.Str("id");if(CombatClassPolicy.TargetsEnemy(ability)&&Enemy==null)return new("Select a living enemy.",Blocked:true);if(id=="bard_shift_the_harmony")return new("Switch to "+(Harmony=="Concordant"?"Dissonant":"Concordant")+(Prefix.Length>0&&!Expired?". Clears unfinished phrase.":""),Prefix.Length>0&&!Expired?"RESET":"");if(!IsNote(id))return new(ability.Str("summary"));
        if(Expired)return new("Phrase expired. Waiting for new opening notes.",Blocked:true);if(!Valid.Contains(id)){var active=Matching.Where(p=>Notes(p)[Prefix.Length]==id).Select(PhraseCooldown).OfType<double>().Where(x=>x>0).ToArray();return active.Length>0?new("Phrase on cooldown",CombatTiming.Seconds(active.Min()),Blocked:true):new(Valid.Length==0?"Waiting for available notes":"This note cannot continue the phrase",Blocked:true);}
        if(TooLate(ability))return new("This note would land after the phrase expires.",Blocked:true);var routes=Routes(id);var only=routes.Length==1?routes[0]:null;bool final=only!=null&&Notes(only).Length==Prefix.Length+1;var outcome=only==null?null:Mode(only);if(final&&outcome.Str("targetLine")=="One enemy"&&CombatClassPolicy.Forbidden(session,Enemy,now))return new("Target protected by encounter",Blocked:true);
        string label=(Prefix.Length==0?"Opening note":"Next note")+" • "+Harmony+" • "+string.Join("; ",routes.Select(p=>p.Str("displayName")+" — "+Mode(p).Str("role")));
        if(Waiting)return new(label+" — Wait for the current note",Blocked:true);if(Prefix.Length==0)return new(label);
        string badge=RoleBadge(outcome.Str("role"));if(final&&badge=="DELAY"&&CombatTiming.Until(CombatTiming.Cast(session,Enemy,now),"resolvesAt",now)<=CombatTiming.LandsIn(session,player,ability,now))badge="HIT";
        if(final&&outcome.Str("targetLine")=="Selected enemy line"&&session.Rows("participants").Any(p=>p.Str("team")=="enemies"&&CombatApi.Living(p)&&p.Str("formationLine")==Enemy.Str("formationLine")&&CombatClassPolicy.Forbidden(session,p,now)))return new(label+" — Protected enemy on this line","HOLD");
        return new(label,badge.Length>0?badge:"NEXT",Recommended:true);
    }
    public string Situation(){if(Expired)return "Waiting for notes";if(Waiting)return "";if(Enemy==null)return "Select a living enemy";if(Prefix.Length==0)return "";var playable=Playable;if(playable.Length==0)return "Too late to continue";if(playable.Length!=1)return "NEXT NOTE • "+string.Join(" / ",playable.Select(Note));var route=Routes(playable[0]);return "NEXT NOTE • "+Note(playable[0])+(route.Length==1?" • "+route[0].Str("displayName"):"");}
}

internal static class CombatClassPolicy
{
    public static bool TargetsEnemy(JsonNode? a)=>a.Str("targetRule").StartsWith("enemy",StringComparison.OrdinalIgnoreCase)||a.Str("targetRule")=="contextual";
    static double Effect(JsonNode s,JsonNode? target,string id,DateTimeOffset now,string source="")=>s.Rows("statusEffects").Where(e=>e.Str("effectDefinitionId")==id&&CombatTiming.ActiveEffect(e,target.Str("participantId"),now)&&(source.Length==0||e.Str("sourceParticipantId")==source)).Select(e=>CombatTiming.Until(e,"expiresAt",now)).DefaultIfEmpty(0).Max();
    static bool Own(JsonNode p,string id)=>CombatApi.Slots(p).Contains(id);
    static bool Ready(JsonNode p,JsonNode? a,JsonNode? learned,DateTimeOffset now)=>a!=null&&CombatTiming.Until(p.At("cooldowns"),a.Str("id"),now)<=0&&p.Num("currentResource")+.0001>=CombatTiming.Cost(p,a,learned);
    static JsonNode? Def(JsonNode? defs,string id)=>defs.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id);
    static string[] Threads(JsonNode p)=>GameplayActions.Strings(p.At("classEngineState"),"threads").TakeLast(2).Where(x=>x is "cinder" or "rime").ToArray();
    static string Weave(string[] threads)=>threads.Length!=2?"":threads[0]!=threads[1]?"STEAM":threads[0]=="cinder"?"BRAID":"MANTLE";
    public static bool DownedAlly(JsonNode p,JsonNode ally)=>ally.Str("team")==p.Str("team")&&ally.Str("participantKind")=="character"&&ally.Str("participantId")!=p.Str("participantId")&&ally.Str("characterId").Length>0&&ally.Str("state")=="downed";
    internal static (JsonNode? Wave,long End) HoldWindow(JsonNode s,DateTimeOffset now)
    {
        if(CombatApi.Terminal(s)||s.At("defeatRelease").Bool("isPending"))return default;
        JsonNode? wave=null;long end=long.MaxValue;
        foreach(var w in s.At("encounterMechanic").Rows("reinforcementWaves")){
            var delay=w.Int("telegraphDelayMilliseconds");
            if(w.Bool("triggered")||w.Bool("cancelled")||delay<=0||
                !DateTimeOffset.TryParse(w.Str("telegraphStartedAt"),out var start))continue;
            var due=start.ToUnixTimeMilliseconds()+delay;
            if(start<=now&&due>now.ToUnixTimeMilliseconds()&&due<end){wave=w;end=due;}
        }
        if(wave.At("terminalFailure")!=null||wave.At("concurrentTargetWindow")!=null||wave.At("forbiddenTargetWindow")==null)return default;
        return (wave,end);
    }

    internal static string HoldTarget(JsonNode s,JsonNode? wave){
        var slotKey=wave.At("forbiddenTargetWindow").Str("targetSlotKey");
        return slotKey==""?"":s.At("battlefield").Rows("slots").FirstOrDefault(slot=>
            slot.Str("slotKey").Equals(slotKey,StringComparison.OrdinalIgnoreCase)).Str("participantId");
    }

    public static bool Forbidden(JsonNode s,JsonNode? target,DateTimeOffset now)
    {
        var id=target.Str("participantId");
        return id!=""&&HoldTarget(s,HoldWindow(s,now).Wave).Equals(id,StringComparison.OrdinalIgnoreCase);
    }
    public static (JsonNode? Target,double Left) Interrupt(JsonNode s,JsonNode? defs,string selected,DateTimeOffset now)
    {
        var scripted=s.At("encounterMechanic").Rows("reinforcementWaves").Where(w=>w.Bool("interruptible")&&!w.Bool("triggered")&&!w.Bool("cancelled")&&w.Num("telegraphDelayMilliseconds")>0&&DateTimeOffset.TryParse(w.Str("telegraphStartedAt"),out _)).Select(w=>(Target:s.Rows("participants").FirstOrDefault(p=>p.Str("participantId")==w.Str("triggerParticipantId")&&p.Str("team")=="enemies"&&CombatApi.Living(p)),Left:(DateTimeOffset.Parse(w.Str("telegraphStartedAt")).AddMilliseconds(w.Num("telegraphDelayMilliseconds"))-now).TotalSeconds)).Where(x=>x.Target!=null&&x.Left>0).OrderBy(x=>x.Left).FirstOrDefault();if(scripted.Target!=null)return scripted;
        var enemy=CombatTiming.SelectedEnemy(s,selected);var cast=CombatTiming.Cast(s,enemy,now);return CombatTiming.Interruptible(s,cast,defs)?(enemy,CombatTiming.Until(cast,"resolvesAt",now)):(null,0);
    }
    static IEnumerable<(JsonNode? Target,double Left)> Casts(JsonNode s,JsonNode p,DateTimeOffset now)=>s.Rows("participants").Where(e=>e.Str("team")=="enemies"&&CombatApi.Living(e)).Select(e=>CombatTiming.Cast(s,e,now)).Where(a=>a!=null).Select(a=>(s.Rows("participants").FirstOrDefault(x=>x.Str("participantId")==a.Str("targetParticipantId")&&x.Str("team")==p.Str("team")&&CombatApi.Living(x)),CombatTiming.Until(a,"resolvesAt",now))).OrderBy(x=>x.Item2);
    public static CombatCue? Cue(JsonNode s,JsonNode p,JsonNode a,JsonNode? defs,string selected,DateTimeOffset now,JsonNode? learned)
    {
        string id=a.Str("id"),cls=p.Str("classId");var state=p.At("classEngineState");var enemy=CombatTiming.SelectedEnemy(s,selected);double land=CombatTiming.LandsIn(s,p,a,now),cast=CombatTiming.Until(CombatTiming.Cast(s,enemy,now),"resolvesAt",now);var pet=CombatApi.OwnedPet(s,p);bool petAlive=pet!=null&&CombatApi.Living(pet),petDown=pet!=null&&!petAlive;
        if(cls=="bard")return new BardCombatState(s,p,defs,learned,selected,now).Cue(a);
        if(TargetsEnemy(a)&&enemy==null)return new("Select a living enemy",Blocked:true);
        if(TargetsEnemy(a)&&Forbidden(s,enemy,now))return new("Target protected by encounter",Blocked:true);
        if(cls=="mage"){
            var threads=Threads(p);var weave=Weave(threads);string mark=id switch{"mage_draw_cinder" or "mage_searing_needle"=>"+C","mage_draw_rime" or "mage_stillglass_ward"=>"+R","mage_twin_draw"=>"C+R","mage_echo_the_thread" when threads.Length>0=>threads[^1]=="cinder"?"+C":"+R","mage_unravel" or "mage_release_the_pattern" when threads.Length>0=>"USE",_=>""};
            if(id=="mage_knot_the_weave")return weave.Length==0?new("Knot the Weave requires two Threads",Blocked:true):new(weave switch{"BRAID"=>"Scorching Braid • Burst + burn","STEAM"=>"Pale Steam • Damage + lower accuracy",_=>"Glass Mantle • Self shield"},weave,Recommended:true);
            if(id is "mage_echo_the_thread" or "mage_release_the_pattern" or "mage_unravel"&&threads.Length==0)return new("Build a Thread first",Blocked:true);
            if(id=="mage_combust_the_braid"){var left=Effect(s,enemy,"weave_scorching_braid",now);return left<=land?new(left==0?"Select an enemy with Scorching Braid":"Scorching Braid will expire before impact",Blocked:true):new("Consume Scorching Braid","USE",left,Recommended:true);}
            if(id=="mage_draw_rime"&&cast>land)return new("Delay the current cast",mark,cast,Recommended:true);
            return new(a.Str("summary"),mark);
        }
        if(cls is "priest" or "chloromancer")return Healer(s,p,a,defs,enemy,now,learned);
        if(cls=="dark_knight"){
            bool shield=state.Bool("darkKnightShieldEquipped");if(id is "dark_knight_dark_ward" or "dark_knight_umbral_ward"&&!shield)return new("Equip a shield to use this ward",Blocked:true);
            if(a.Str("formationReach")=="front"&&enemy.Str("formationLine")!="front"&&s.Rows("participants").Any(e=>e.Str("team")=="enemies"&&CombatApi.Living(e)&&e.Str("formationLine")=="front"))return new("A front-line enemy blocks this target",Blocked:true);
            double corruption=Math.Clamp(state.Num("corruption",p.Num("currentResource")),0,100);double delta=Delta(p,id);double next=Math.Clamp(corruption+delta,0,100);bool pending=CombatTiming.QueueOccupied(p)||p.Str("currentActionId").Length>0;string mark=!pending&&corruption<100&&next>=100?"100!":"";
            var relief=new[]{"dark_knight_contain","dark_knight_dark_ward","dark_knight_umbral_ward"};string? advised=null;double window=0;
            bool available(string x)=>Own(p,x)&&Ready(p,Def(defs,x),learned,now)&&(!x.EndsWith("ward")||shield);
            if(!pending&&shield){foreach(var hit in Casts(s,p,now).Where(x=>x.Target.Str("participantId")==p.Str("participantId"))){foreach(var guard in relief.Skip(1).Where(available)){var impact=CombatTiming.LandsIn(s,p,Def(defs,guard),now);double duration=(guard=="dark_knight_dark_ward"?7:8)+CombatTiming.Talent(p,"darkKnightWardDurationBonusMilliseconds")/1000;if(impact<hit.Left&&hit.Left<impact+duration&&(guard.EndsWith("dark_ward")?p.Num("currentShield")<=0:Effect(s,p,"dark_knight_protection",now)<hit.Left)){advised=guard;window=hit.Left;break;}}if(advised!=null)break;}}
            if(!pending&&advised==null){if(corruption>=100)advised=relief.FirstOrDefault(available);else if(p.Num("currentHealth")/Math.Max(1,p.Num("maximumHealth"))<.4)advised=new[]{"dark_knight_blackened_edge","dark_knight_sanguine_strike"}.FirstOrDefault(x=>available(x)&&corruption+Delta(p,x)<100);else if(corruption>=75&&available("dark_knight_sever")&&corruption+Delta(p,"dark_knight_sever")<100)advised="dark_knight_sever";}
            if(mark.Length==0){double buff=id switch{"dark_knight_corrupting_strength"=>Effect(s,p,"dark_knight_corrupting_strength_status",now),"dark_knight_dark_ward" when p.Num("currentShield")>0=>Effect(s,p,"dark_knight_ward",now),"dark_knight_umbral_ward"=>Effect(s,p,"dark_knight_protection",now),_=>0};if(buff>0)mark=CombatTiming.Seconds(buff);}
            return new(delta!=0?$"Corruption {delta:+0.##;-0.##;0} • {corruption:0.##} → {next:0.##}":a.Str("summary"),mark,advised==id?window:0,Recommended:advised==id);
        }
        if(cls=="necromancer"){
            bool unlocked(string cmd,string talent)=>state.At("talentRules") is JsonObject?CombatTiming.Talent(p,talent)>0:learned.Rows("abilities").Any(x=>x.Str("id")==cmd&&x.Bool("isLearned"));
            if(id=="necromancer_command_undead")return pet==null?new("No bound skeleton",Blocked:true):new(petDown?"Reanimate skeleton":"Command skeleton",petDown&&CombatTiming.Until(p.At("cooldowns"),"necromancer_reanimate",now)==0?"RAISE":"");
            if(id=="necromancer_reanimate")return !petDown?new("Reanimate requires your downed skeleton",Blocked:true):new("Restore skeleton","RAISE",Recommended:true);
            if(id=="necromancer_mend_undead"&&(!petAlive||pet.Num("currentHealth")>=pet.Num("maximumHealth"))||id is "necromancer_focus_target" or "necromancer_recall" or "necromancer_frenzied_dead" or "necromancer_risen_wrath"&&!petAlive)return new("Command Undead requires an eligible bound skeleton",Blocked:true);
            if(id=="necromancer_frenzied_dead"&&!unlocked(id,"necromancerFrenziedDeadUnlocked")||id=="necromancer_risen_wrath"&&!unlocked(id,"necromancerRisenWrathUnlocked"))return new("Requires matching active talent",Blocked:true);
            double wither=Effect(s,enemy,"necromancer_wither",now),frenzy=Effect(s,pet,"necromancer_companion_frenzy",now);bool execute=enemy!=null&&enemy.Num("currentHealth")*100<=enemy.Num("maximumHealth")*35;
            if(id=="necromancer_soul_spear"&&wither>land)return new("Wither empowers Soul Spear",$"+{18+Math.Round(100*CombatTiming.Talent(p,"necromancerSoulSpearBlightBonus"))}%",wither,Recommended:true);
            if(id=="necromancer_death_knell"&&execute)return new("Death Knell execute",$"+{30+Math.Round(100*CombatTiming.Talent(p,"necromancerDeathKnellExecuteBonus"))}%",Recommended:true);
            if(id=="necromancer_risen_wrath"&&frenzy>land)return new("Frenzy active","FRENZY",frenzy,Recommended:true);
            if(id=="necromancer_bone_ward"){double guard=p.Num("currentShield")>0?Effect(s,p,"guard_window",now):0;double hit=Casts(s,p,now).Where(x=>x.Target.Str("participantId")==p.Str("participantId")&&x.Left>land&&x.Left<land+6&&x.Left>=guard).Select(x=>x.Left).DefaultIfEmpty(0).First();if(hit>0)return new("Shield yourself","",hit,Recommended:true);}
            if(id is "necromancer_wither" or "necromancer_pestilent_seed"){double left=Effect(s,enemy,id,now,p.Str("participantId"));if(left>0)return new("Your effect is active",CombatTiming.Seconds(left));}
            if(id is "necromancer_grave_chill" or "necromancer_grave_nova" or "necromancer_miasma"){int count=s.Rows("participants").Count(e=>e.Str("team")=="enemies"&&CombatApi.Living(e)&&e.Str("formationLine")==enemy.Str("formationLine"));return new($"{enemy.Str("formationLine")} line • {count} targets",count>1?$"x{count}":"");}
        }
        if(cls=="warlock"){
            if(state.At("talentRules") is JsonObject&&CombatTiming.Talent(p,"warlockBoundDominionSelected")<1&&CombatTiming.Talent(p,"warlockCrimsonDoctrineSelected")<1)return new("Choose a Warlock doctrine",Blocked:true);
            if(id=="warlock_command_demon")return pet==null?new("No bound demon",Blocked:true):new(petDown?"Rebind demon":"Command demon",petDown&&CombatTiming.Until(p.At("cooldowns"),"warlock_rebind_demon",now)==0?"BIND":"");
            if(id=="warlock_rebind_demon")return !petDown?new("Rebind requires your downed demon",Blocked:true):new("Restore demon at 40% Health","BIND",Recommended:true);
            if(id is "warlock_focus_target" or "warlock_recall" or "warlock_lifepledge"&&!petAlive)return new("Your bound demon is unavailable",Blocked:true);
            if(id=="warlock_lifepledge"&&!GameplayActions.Strings(p.At("loadout"),"utilityAbilityIds").Contains(id))return new("Equip Lifepledge in a utility slot",Blocked:true);
            if(id=="warlock_demons_tithe"&&petAlive&&pet.Num("currentHealth")<pet.Num("maximumHealth")&&enemy!=null)return new("Heal demon from enemy Health removed","HEAL",Recommended:true);
            int percent=id switch{"warlock_veinburn"=>9,"warlock_ruinous_offering"=>15,"warlock_lifepledge"=>10,_=>0};if(percent>0){double hp=p.Num("currentHealth"),paid=Math.Round(Math.Max(0,Math.Min(hp-1,Math.Min(hp*percent/100,p.Num("maximumHealth")*(percent==10?.15:.20)))),2);string mark=paid<=0?"0 HP":hp-paid<=1?"1 left":$"{percent}% HP";
                if(id=="warlock_lifepledge"){double shield=paid*1.4*(1+CombatTiming.Talent(p,"warlockLifepledgeShieldBonus")),ward=pet.Num("currentShield")>0?Effect(s,pet,"warlock_lifepledge_shield",now):0;double hit=Casts(s,p,now).Where(x=>x.Target.Str("participantId")==pet.Str("participantId")&&x.Left>land&&x.Left<land+6&&(shield>pet.Num("currentShield")||ward>0&&ward<=land)).Select(x=>x.Left).DefaultIfEmpty(0).First();return new($"Pay {paid:0.##} HP for {shield:0.##} shield",mark,hit,Recommended:hit>0);}
                return new($"Up to {paid:0.##} HP across completed pulses",mark);}
        }
        return null;
    }
    static double Delta(JsonNode p,string id){double gain=id switch{"dark_knight_dark_slash"=>4,"dark_knight_sanguine_strike"=>10,"dark_knight_gloom_strike"=>14,"dark_knight_blackened_edge"=>15,"dark_knight_corrupting_strength"=>18,"dark_knight_sever"=>20,_=>0};return id switch{"dark_knight_contain"=>-Math.Max(0,25+Math.Round(CombatTiming.Talent(p,"darkKnightContainBonus"))),"dark_knight_dark_ward"=>-8,"dark_knight_umbral_ward"=>-15,_=>gain>0?Math.Max(0,gain+CombatTiming.Talent(p,"darkKnightCorruptionGainBonus")):0};}
    static bool PriestHeal(string id)=>id is "priest_mend" or "priest_guardian_prayer" or "priest_prayer_of_renewal" or "priest_sanctuary" or "priest_dawn_chorus";
    static bool PriestOffense(string id)=>id is "priest_smite" or "priest_searing_light" or "priest_radiant_rebuke" or "priest_lance_of_dawn" or "priest_dawn_chorus";
    static bool ChloroAttack(string id)=>id is "chloromancer_seed_dart" or "chloromancer_withering_seed" or "chloromancer_thorn_lance" or "chloromancer_verdant_torrent" or "chloromancer_briar_burst" or "chloromancer_overgrowth";
    static bool ChloroSupport(string id)=>id is "chloromancer_green_mend" or "chloromancer_quick_rekindle" or "chloromancer_canopy_pulse" or "chloromancer_heartwood_stand";
    public static double? ManaCost(JsonNode? p,JsonNode? a){if(p.At("classEngineState").At("talentRules") is not JsonObject)return null;string id=a.Str("id"),cls=p.Str("classId");double baseCost=a.Num("resourceCost");return cls switch{"priest"=>Math.Max(0,baseCost-(PriestHeal(id)||id=="priest_faith_ward"?CombatTiming.Talent(p,"priestHealingManaCostReduction"):0)-(PriestOffense(id)?CombatTiming.Talent(p,"priestOffensiveManaCostReduction"):0)),"chloromancer"=>Math.Max(0,baseCost-CombatTiming.Talent(p,ChloroAttack(id)?"chloromancerOffensiveManaCostReduction":ChloroSupport(id)?"chloromancerSupportManaCostReduction":"")),"necromancer"=>Math.Max(0,baseCost-(id is "necromancer_grave_bolt" or "necromancer_wither" or "necromancer_soul_spear" or "necromancer_grave_chill" or "necromancer_soul_siphon" or "necromancer_miasma" or "necromancer_death_knell" or "necromancer_pestilent_seed" or "necromancer_grave_nova"?CombatTiming.Talent(p,"necromancerManaCostReduction"):0)),_=>null};}
    public static JsonNode[] AllyTargets(JsonNode s,JsonNode p,JsonNode a,DateTimeOffset now)
    {
        if(a.Str("targetRule")=="ally_downed")return s.Rows("participants").Where(x=>DownedAlly(p,x)).ToArray();
        var living=s.Rows("participants").Where(x=>x.Str("team")==p.Str("team")&&CombatApi.Living(x));if(p.Str("classId") is "priest" or "chloromancer"||a.Str("id")=="mage_stillglass_ward")living=living.Where(CombatApi.IsCharacter);
        if(a.Str("id")=="priest_purify"){double land=CombatTiming.LandsIn(s,p,a,now);living=living.Where(x=>s.Rows("statusEffects").Any(e=>CombatTiming.ActiveEffect(e,x.Str("participantId"),now)&&CombatTiming.Until(e,"expiresAt",now)>land&&s.Rows("participants").Any(src=>src.Str("participantId")==e.Str("sourceParticipantId")&&src.Str("team")!=p.Str("team"))&&!s.At("encounterMechanic").Rows("reinforcementWaves").Any(w=>!w.Bool("triggered")&&!w.Bool("cancelled")&&w.At("directedFocus").Str("targetParticipantId")==x.Str("participantId")&&w.At("directedFocus").Str("effectDefinitionId")==e.Str("effectDefinitionId")&&CombatTiming.Until(w.At("directedFocus"),"expiresAt",now)>land)));}
        return living.ToArray();
    }
    static CombatCue Healer(JsonNode s,JsonNode p,JsonNode a,JsonNode? defs,JsonNode? enemy,DateTimeOffset now,JsonNode? learned)
    {
        bool priest=p.Str("classId")=="priest";string id=a.Str("id");if(a.Str("targetRule") is "ally_any" or "ally_downed"&&AllyTargets(s,p,a,now).Length==0)return new(id=="priest_purify"?"No removable hostile effect will last until Purify lands":a.Str("targetRule")=="ally_downed"?"Requires another downed party member":"No living ally available",Blocked:true);
        var living=s.Rows("participants").Where(x=>x.Str("team")==p.Str("team")&&CombatApi.IsCharacter(x)&&CombatApi.Living(x)).ToArray();var injured=living.Where(x=>x.Num("currentHealth")<x.Num("maximumHealth")).OrderBy(x=>x.Num("currentHealth")/Math.Max(1,x.Num("maximumHealth"))).ThenBy(x=>x.Str("participantId")).ToArray();var low=injured.FirstOrDefault();bool urgent=low!=null&&low.Num("currentHealth")*100<low.Num("maximumHealth")*40;
        bool ready(string x)=>Own(p,x)&&Ready(p,Def(defs,x),learned,now);string? choice=null;double window=0;
        string? Heal()=> (priest?(injured.Length>=2?new[]{"priest_prayer_of_renewal","priest_sanctuary","priest_dawn_chorus","priest_mend","priest_guardian_prayer"}:new[]{"priest_mend","priest_guardian_prayer","priest_prayer_of_renewal","priest_sanctuary","priest_dawn_chorus"}):(injured.Length>=2?new[]{"chloromancer_canopy_pulse","chloromancer_heartwood_stand","chloromancer_green_mend"}:new[]{"chloromancer_green_mend","chloromancer_canopy_pulse","chloromancer_heartwood_stand"})).FirstOrDefault(ready);
        if(priest&&urgent)choice=Heal();
        bool covers(string x,double duration,double left)=>ready(x)&&CombatTiming.LandsIn(s,p,Def(defs,x),now) is var land&&land<left&&left<land+duration;
        if(choice==null&&(priest||!urgent||low.Str("participantId")==p.Str("participantId")))foreach(var hit in Casts(s,p,now).Where(x=>x.Target!=null&&CombatApi.IsCharacter(x.Target))){var ally=hit.Target!;double left=hit.Left;double reduction=s.Rows("statusEffects").Where(e=>CombatTiming.ActiveEffect(e,ally.Str("participantId"),now)&&CombatTiming.Until(e,"expiresAt",now)>left&&e.Str("effectDefinitionId") is "steady_status" or "priest_guardian_prayer" or "priest_sanctuary" or "priest_blessing_resolve" or "chloromancer_heartwood_stand" or "dark_knight_protection").Select(e=>e.Num("strength",.15)).DefaultIfEmpty(0).Max();if(priest){if(ally.Num("currentHealth")<ally.Num("maximumHealth")&&reduction<.12&&covers("priest_guardian_prayer",6,left))choice="priest_guardian_prayer";else if(ally.Num("currentShield")<=0&&covers("priest_faith_ward",8,left))choice="priest_faith_ward";else if(reduction<Math.Clamp(.06+CombatTiming.Talent(p,"priestBlessingReductionBonus"),0,.5)&&covers("priest_blessing_of_resolve",20,left))choice="priest_blessing_of_resolve";}else if(ally.Str("participantId")==p.Str("participantId")&&injured.Length>0&&reduction<.12&&covers("chloromancer_heartwood_stand",8,left))choice="chloromancer_heartwood_stand";if(choice!=null){window=left;break;}}
        if(priest&&choice==null&&ready("priest_purify")&&Def(defs,"priest_purify") is {} purify&&AllyTargets(s,p,purify,now).Length>0)choice="priest_purify";
        int grace=p.At("classEngineState").Int("grace");if(choice==null&&low!=null&&(urgent||injured.Length>=2||priest&&grace>=3))choice=Heal();string mark="";
        if(priest){bool heal=PriestHeal(id),offense=PriestOffense(id)||id=="priest_guiding_spark";double bonus=100*CombatTiming.Talent(p,"priestFullGraceDamageBonus");mark=grace>=3?(heal?$"+{25+100*CombatTiming.Talent(p,"priestGraceHealingBonus"):0.#}%":offense&&bonus>0?$"+{bonus:0.#}%":""):id=="priest_radiant_rebuke"&&grace<2?"+2?":heal||offense?"+1?":"";}
        else{double effect=Effect(s,id=="chloromancer_heartwood_stand"?p:enemy,id,now,p.Str("participantId"));if(id is "chloromancer_withering_seed" or "chloromancer_overgrowth" or "chloromancer_heartwood_stand"&&effect>0)mark=CombatTiming.Seconds(effect);if(id=="chloromancer_verdant_torrent")mark="THREAT";if(id is "chloromancer_overgrowth" or "chloromancer_briar_burst"&&mark==""){int count=s.Rows("participants").Count(x=>x.Str("team")=="enemies"&&CombatApi.Living(x)&&x.Str("formationLine")==enemy.Str("formationLine"));if(count>1)mark=$"x{count}";}}
        return new(choice==id?(low!=null?$"{low.Str("displayName")} • {100*low.Num("currentHealth")/Math.Max(1,low.Num("maximumHealth")):0}% HP":a.Str("summary")):a.Str("summary"),mark,choice==id?window:0,Recommended:choice==id);
    }
    public static string Engine(JsonNode s,JsonNode p,JsonNode? defs,JsonNode? learned,string selected,DateTimeOffset now){var state=p.At("classEngineState");return p.Str("classId") switch{"bard"=>new BardCombatState(s,p,defs,learned,selected,now).Line(),"mage"=>"THREADS • "+string.Join(" / ",Threads(p).Select(EquipmentRequirements.Humanize).Concat(Enumerable.Repeat("Empty",2-Threads(p).Length)))+(Weave(Threads(p)) is {Length:>0} w?" • "+w:""),"chloromancer"=>$"Lifeweave {Math.Clamp(state.Num("lifeweaveDamageRemainder"),0,5.9999):0.####}/6 • {6-Math.Clamp(state.Num("lifeweaveDamageRemainder"),0,5.9999):0.####} damage to heal party","dark_knight"=>$"Corruption {state.Num("corruption",p.Num("currentResource")):0.##} • {Band(state.Num("corruption",p.Num("currentResource")))}",_=>CombatApi.EngineLabel(s,p)};}
    static string Band(double corruption)=>corruption>=100?"Consumed":corruption>=75?"Forsaken":corruption>=50?"Corrupted":corruption>=25?"Tainted":"Untainted";
}
