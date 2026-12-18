using System.Text.Json.Nodes;
namespace IRLMMO.Desktop;

internal sealed class CombatSound(GameAudio? output,string owner)
{
    readonly Dictionary<string,long> starts=[];
    readonly HashSet<string> results=[];
    internal static string Pick(string type,string id,string family,JsonNode? actor,JsonNode? payload,bool buff,string audioKey="")
    {
        bool Has(params string[] words)=>words.Any(id.Contains);
        bool fire=Has("fire","eruption","flame","ember"),ice=Has("ice","frost","freeze"),heavy=Has("heavy","hammer","slam","crush","boulder");
        bool ranged=family is "ranged" or "projectile" or "bow" or "shot"||Has("arrow","volley")||id.EndsWith("_shot");
        bool magic=family is "spell" or "weave" or "ritual" or "support" or "performance" or "note" or "channel" or "magic"||id.StartsWith("mage_")||id.StartsWith("priest_")||id.StartsWith("chloromancer_")||Has("arcane","spell");
        if(type=="action_committed"){
            var note=audioKey.Trim().ToLowerInvariant() switch{
                "audio.bard.note.root"=>"bard_note_root","audio.bard.note.third"=>"bard_note_third","audio.bard.note.fifth"=>"bard_note_fifth",
                _=>id switch{"bard_root_note"=>"bard_note_root","bard_third_note"=>"bard_note_third","bard_fifth_note"=>"bard_note_fifth",_=>""}};
            if(note!="")return note;
            if(id=="system_retreat")return "AVOID";
            if(family is "guard" or "protection" or "shield")return "SHIELD";
            if(family is "utility" or "fieldcraft" or "command" or "mode" or "pet_command")return "BUFF";
            bool creature=actor.Str("participantKind") is "class_pet" or "companion"||actor.Str("team")=="enemies"&&(Has("bite","claw","maul")||new[]{"wolf","bear","beast","spider","slime","boar"}.Any(actor.Str("visualAssetKey").Contains));
            return ranged?"BOW":fire?"FIRE_CAST":ice?"ICE_CAST":magic?"CAST":creature?"CREATURE":heavy?"HEAVY_SWING":"SWING";
        }
        var outcome=payload.Str(type=="action_interrupt_avoided"?"outcome":"contactOutcome",type=="action_resolved"?payload.Str("outcome"):"").ToLowerInvariant();
        var defense=outcome switch{
            "avoided" or "dodge" or "dodged" or "miss" or "missed" or "resist" or "resisted" or "immune"=>"AVOID",
            "parry" or "parried" or "block" or "blocked" or "absorb" or "absorbed"=>"BLOCK",_=>""};
        if(type is "damage_resolved" or "periodic_damage" or "dark_knight_consumed"){
            if(defense!="")return defense;
            if(payload.Num("amount",1)<=0)return "BLOCK";
            var damage=payload.Str("damageType").ToLowerInvariant().Replace("damage_","");
            if(damage=="fire"||damage!="physical"&&fire)return "FIRE_HIT";
            if(damage is "ice" or "frost"||damage!="physical"&&ice)return "ICE_HIT";
            if(damage is "arcane" or "astral" or "magic" or "magical" or "nature" or "shadow" or "holy" or "poison" or "lightning" or "light" or "dark" or "spirit" or "spell" or "blood")return "SPELL_HIT";
            return ranged?"ARROW_HIT":magic?"SPELL_HIT":outcome=="critical"||heavy?"HEAVY_HIT":"HIT";
        }
        return type switch{
            "healing_resolved" or "periodic_healing"=>"HEAL",
            "shield_applied" or "encounter_self_shield_applied"=>"SHIELD",
            "status_applied"=>buff?"BUFF":"DEBUFF",
            "action_interrupted" or "encounter_scripted_commitment_interrupted" or "encounter_self_shield_broken"=>"INTERRUPT",
            "action_interrupt_avoided"=>defense.Length>0?defense:"AVOID",
            "enemy_incapacitated"=>"ENEMY_DOWN","participant_downed"=>"ALLY_DOWN",
            "participant_revived" or "participant_recovered" or "hunter_companion_revived" or "necromancer_companion_reanimated" or "warlock_demon_rebound"=>"REVIVE",
            "combat_consumable_used"=>"DRINK",
            "class_pet_summoned" or "encounter_reinforcement_wave_triggered" or "raid_enrage_started" or "bard_phrase_resolved" or "formation_line_changed" or "encounter_terminal_countdown_averted"=>"BUFF",
            "encounter_reinforcement_wave_telegraphed" or "encounter_managed_resource_warning" or "encounter_terminal_countdown_started"=>"DEBUFF",
            "encounter_forbidden_target_resisted"=>"BLOCK",
            "encounter_managed_resource_rupture" or "encounter_terminal_failure"=>"SPELL_HIT",
            "retreat_completed"=>"AVOID","action_resolved"=>defense!=""?defense:buff?"BUFF":"DEBUFF",_=>""};
    }
    internal void Handle(JsonNode ev,string type,string id,JsonNode? actor,JsonNode? target,JsonNode? ability,JsonNode? effect,string audioKey){
        if(output==null||actor==null&&target==null)return;
        bool local=actor.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase);
        if(local&&type=="combat_consumable_used")return;
        int priority=local||target.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase)?3:actor.Str("team")=="enemies"?2:1;
        var payload=ev.At("payload");var action=payload.Str("actionId");var now=Environment.TickCount64;
        bool commit=type=="action_committed";
        if(commit){
            if(actor==null)return;
            if(action.Length>0)starts[action]=now;
            if(starts.Count>128)starts.Remove(starts.Keys.First());
        }else if(ev.Str("targetParticipantId")!=""&&target==null&&type!="action_interrupted"||actor==null&&target.Str("team")=="enemies")return;
        long start=starts.GetValueOrDefault(action,now-75);
        if(type=="action_resolved"){starts.Remove(action);if(results.Remove(action))return;}
        var family=commit?payload.Str("actionFamily"):"";
        bool beneficial=type=="action_resolved"?!(ability.Str("targetRule").StartsWith("enemy")||ability.Str("targetRule")=="contextual"):effect?.Bool("isBeneficial")??(ev.Str("actorParticipantId")==ev.Str("targetParticipantId"));
        var cue=Pick(type,id==""?payload.Str("sourceAbilityId"):id,family==""?ability.Str("actionFamily"):family,actor,payload,beneficial,audioKey);
        if(cue=="")return;
        if(!commit&&action!=""&&type!="action_resolved"){results.Add(action);if(results.Count>128)results.Remove(results.First());}
        bool critical=payload.Str("contactOutcome")=="critical";
        double scale=commit?1:type.StartsWith("periodic_")?.55:critical?1.25:payload.Str("contactOutcome")=="graze"?.68:1;
        output.Play(cue,true,scale,priority,critical?.9:1,commit?0:(int)Math.Max(0,start+75-now));
    }
}
