using System.Text.Json.Nodes;
using System.Globalization;
using System.Windows;
namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    readonly Dictionary<string,(Point Center,double Radius)> auraBounds=new(StringComparer.OrdinalIgnoreCase);
    static JsonNode Data=>AndroidPresentation.Data;
    static bool Member(string name,string id)=>Data.At("sets").At(name) is JsonArray a&&a.Any(n=>n?.ToString()==id);
    static string MagicTint(JsonNode? actor)=>actor.Str("classId") switch{
        "chloromancer"=>"55D97A","necromancer"=>"CD5CFF","warlock"=>"C45CFF","priest" or "paladin"=>"FFE27D","bard"=>"EB80FF",_=>""};
    static string EnemyTint(JsonNode? actor)=>actor.Str("visualAssetKey")=="enemy.turtle.volcano"?"FF613B":"70B8FF";
    static bool Magic(string id)=>new[]{"mage_","priest_","necromancer_","chloromancer_","warlock_"}.Any(id.StartsWith)||
        new[]{"magic","spell","cinder","rime","steam","braid","bolt","weave","mantle","astral","radiant","smite","searing","mend","blessing","prayer","sanctuary","dawn","faith"}.Any(id.Contains);
    readonly Dictionary<string,AvatarMotion> oneShots=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,(string Pose,long Until)> reactions=new(StringComparer.OrdinalIgnoreCase);
    bool Reacting(JsonNode? p,string pose)=>reactions.TryGetValue(p.Str("participantId"),out var r)&&r.Pose==pose&&r.Until>Environment.TickCount64;
    internal (int Text,int Effects,long Sequence) FeedbackState=>(feedback.TextCount,feedback.Effects,lastEvent);
    string heldMeter="",heldItem="";
    double heldValue;
    internal void HoldConsumable(JsonNode item){
        heldItem=item.Str("itemDefinitionId");
        heldMeter=CombatBag.Group(item) switch{"consumable.healing_potion"=>"currentHealth","consumable.mana_potion"=>"currentResource",_=>""};
        heldValue=CombatApi.Player(snapshot,owner).Num(heldMeter);
    }
    internal void ReleaseConsumable(){heldMeter=heldItem="";heldValue=0;}
    internal (int Duration,string Sound) PlayConsumable(JsonNode result){
        var p=CombatApi.Player(snapshot,owner);
        if(!anchors.TryGetValue(p.Str("participantId"),out var at))return (0,"");
        var (key,tint)=CombatBag.Effect(result,heldItem);
        if(!CombatFeedback.Sheets.TryGetValue(key,out var sheet))return (0,"");
        feedback.Show(key,at,false,tint);
        return ((int)(sheet.Count*1000/sheet.Fps),key=="HEALING"?"HEAL":"BUFF");
    }
    readonly CastFeedback scrolling=new();
    void ReceiveEvents()
    {
        feedback.BeginSync();
        var now=clock();
        if(!CombatApi.Terminal(snapshot)){
            foreach(var actor in snapshot.Rows("participants")){
                var pid=actor.Str("participantId");
                if(!anchors.TryGetValue(pid,out var at))continue;
                if(CombatTiming.Cast(snapshot,actor,now) is {} cast&&(Definition(cast.Str("abilityId")).Num("commitmentMilliseconds")>0||cast.Str("abilityId").StartsWith("enemy_frostlight_")||cast.Str("abilityId") is "enemy_angel_shatter" or "enemy_angel_teal_lock" or "enemy_angel_bolt"))
                    Cues("action_committed",cast.Str("abilityId"),actor,ById(cast.Str("targetParticipantId")),null,null,cast.Str("actionId"),Remaining(cast)*1000);
                if(!CombatApi.Living(actor)||snapshot.At("defeatRelease").Bool("isPending"))continue;
                void Aura(string name,string tint)=>feedback.Show(name,at,false,tint,key:pid+name,persistent:true);
                var stun=CombatTiming.Stun(snapshot,actor,now);
                if(stun>0||actor.Num("currentShield")>0){
                    var bounds=auraBounds[pid];
                    double lifetime=stun*1000;
                    if(stun==0){
                        var wards=snapshot.Rows("statusEffects").Where(e=>e.Str("targetParticipantId")==pid&&
                            (e.Str("category")=="shielding"||e.Str("effectDefinitionId") is "paladin_aegis_ward" or "dark_knight_ward" or "bard_concordant_chorus_shield"||
                            definitions.Rows("effects").Any(d=>d.Str("id")==e.Str("effectDefinitionId")&&d.Str("effectType")=="shielding"))).ToArray();
                        if(wards.Length>0&&wards.All(e=>e.At("expiresAt")!=null)){
                            lifetime=wards.Max(e=>CombatTiming.Until(e,"expiresAt",now))*1000;
                            if(lifetime<=0)lifetime=-1;
                        }
                    }
                    if(lifetime>=0)feedback.Show("SHIELD",bounds.Center,false,stun>0?"13EDCF":"",key:pid+(stun>0?"stun":"ward"),duration:lifetime,persistent:true,radius:bounds.Radius);
                }
                if(actor.Str("classId")=="dark_knight"){
                    var value=actor.Num("currentResource");
                    if(value>=100)Aura("TIME_CHANNEL","FF3F52");
                    else if(value>=75)Aura("STAR_CHANNEL","D94A68");
                    else if(value>=50)Aura("CASTING_ORBIT","B54B91");
                    else if(value>=25)Aura("BUFF_RISING","8D4FC7");
                }
            }
            SyncMechanics(now);
        }
        feedback.EndSync();
        var events=snapshot.Rows("recentEvents");
        if(lastEvent<0){lastEvent=events.Select(CombatApi.EventSequence).DefaultIfEmpty(0).Max();return;}
        foreach(var ev in events.Where(e=>CombatApi.EventSequence(e)>lastEvent).OrderBy(CombatApi.EventSequence)){
            if(CombatApi.EventSequence(ev)<=lastEvent)continue;
            lastEvent=CombatApi.EventSequence(ev);
            string type=ev.Str("eventType").ToLowerInvariant(),id=ev.Str("abilityId").ToLowerInvariant();
            var actor=ById(ev.Str("actorParticipantId"));var target=ById(ev.Str("targetParticipantId"));
            var p=ev.At("payload");string effectId=p.Str("effectDefinitionId");if(effectId=="")effectId=id;
            var effect=definitions.Rows("effects").FirstOrDefault(e=>e.Str("id")==effectId);
            var def=Definition(id);
            var audioKey=type=="action_committed"?learned().Rows("abilities").FirstOrDefault(a=>a.Str("id")==id).Str("audioKey"):"";
            if(type=="healing_resolved"&&heldMeter=="currentHealth"&&id==heldItem&&target.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase))continue;
            if(type is "encounter_forbidden_target_resisted" or "encounter_forbidden_target_violated")
                ResolveHold(type=="encounter_forbidden_target_violated",actor,target,p);
            sounds.Handle(ev,type,id,actor,target,def,effect,audioKey);
            if(scrolling.Present(ev,events) is {} summary)
                ShowText(type,id,target??actor,summary.At("payload"),effect,effectId);
            if(type=="action_resolved"){
                TacticalFeedback(actor,id,p);
                if(id=="enemy_angel_shatter"&&actor.Str("visualAssetKey")=="enemy.boss.angel")
                    reactions[actor.Str("participantId")]=("skill",Environment.TickCount64+sprites.BattleDuration("enemy.boss.angel","skill"));
            }
            if(type=="bard_phrase_resolved"&&actor.Str("partyAssistantId")!=""&&actor.Str("classId")=="bard"){
                var phrase=p.Str("phraseDisplayName",p.Str("completedPhraseDisplayName","Bard Phrase"));
                feedback.Float(phrase.ToUpperInvariant(),"FFFFFF",false,actor,icon:catalog.AbilityGraphic(def.Str("iconKey"),id),anchor:anchors.GetValueOrDefault(actor.Str("participantId")),rim:p.Str("mode")=="concordant"?"5ADD9D":"FF7E67");
            }
            if(type=="action_committed"&&actor!=null){
                var actorId=actor.Str("participantId");
                long attackLength=actor.Str("participantKind")=="class_pet"?1170:sprites.BattleDuration(actor.Str("visualAssetKey"),"attack")+60;
                if(!Reacting(actor,"skill"))reactions[actorId]=("attack",Environment.TickCount64+attackLength);
                if(CombatApi.IsCharacter(actor)&&def.Num("commitmentMilliseconds")<=0)
                    oneShots[actorId]=new(AttackPose(actor,def),lastEvent.ToString(),false);
                if(actor.Str("team")=="enemies"||actor.Str("participantKind") is "party_assistant" or "class_pet"){
                    string name=p.Str("displayName");if(name=="")name=AbilityName(id);
                    bool pet=actor.Str("participantKind")=="class_pet";
                    if(pet)name=actor.Str("displayName")+" • "+name;
                    feedback.Float(name.ToUpperInvariant(),"FFFFFF",false,actor,icon:catalog.AbilityGraphic(def.Str("iconKey"),id),
                        anchor:actor.Str("participantKind")=="party_assistant"||actor.Str("visualAssetKey") is "enemy.boss.angel" or "enemy.angel.purple_orb" or "enemy.angel.teal_orb"?anchors.GetValueOrDefault(actor.Str("participantId")):null,rim:pet?"5ADD9D":"FFB84C");
                }
                if(def.Num("commitmentMilliseconds")>0&&ActiveAction(actor)?.Str("abilityId")==id)continue;
            }
            if(type is "damage_resolved" or "periodic_damage"&&target!=null&&p.Str("contactOutcome")!="avoided")
                {
                var targetId=target.Str("participantId");
                if(!Reacting(target,"skill"))reactions[targetId]=("hit",Environment.TickCount64+sprites.BattleDuration(target.Str("visualAssetKey"),"hit")+60);
                if(CombatApi.IsCharacter(target))oneShots[targetId]=new("Hit",lastEvent.ToString(),false);
            }
            if(type is "participant_downed" or "participant_revived" or "participant_recovered")oneShots.Remove((target??actor).Str("participantId"));
            if(type=="shield_applied"&&target.Num("currentShield")>0)continue;
            Cues(type,id,actor,target,p,effect);
        }
    }
    void ShowText(string type,string id,JsonNode? actor,JsonNode? p,JsonNode? effect,string effectId){
        const string gold="FFDC58",blue="73DAFF",green="75EE9A",salmon="FF9471";
        string damage=actor.Str("team")=="enemies"?"FF7065":salmon;
        static string Number(double n)=>n.ToString(Math.Abs(n-Math.Truncate(n))<.005?"0":"0.0",CultureInfo.InvariantCulture);
        double amount=p.Num("amount"),shield=p.Num("shieldAbsorbed");int count=p.Int("feedbackTargets");
        var n=Number(amount)+(count>1?$" ({count})":"");
        void Text(string label,string color,bool bold=false,int delay=0)=>feedback.Float(label,color,bold,actor,delay);
        switch(type){
            case "damage_resolved":case "periodic_damage":
                switch(p.Str("contactOutcome").ToLowerInvariant()){
                    case "avoided":Text("DODGE",blue,true);break;
                    case "critical":Text("CRIT  -"+n,gold,true);break;
                    case "graze":Text("GRAZE  -"+n,"FFB55B");break;
                    default:if(amount>0)Text("-"+n,damage);else Text(shield>0?"SHIELD  -"+Number(shield):"BLOCK",blue);break;
                }
                if(shield>0&&amount>0)Text("SHIELD  -"+Number(shield),blue,delay:120);
                break;
            case "dark_knight_consumed" when amount>0:Text("-"+n,damage);break;
            case "healing_resolved" when amount>0:Text("+"+n,green);break;
            case "shield_applied" when amount>0:Text("SHIELD  +"+n,blue);break;
            case "status_applied":
                var label=effect.Str("shortLabel");if(label=="")label=EquipmentRequirements.Humanize(effectId);
                var icon=catalog.EffectGraphic(effectId);
                if(count<=1||icon==null)feedback.Float(label,effect.Bool("isBeneficial")?green:salmon,false,actor,offset:count>1?-64:0);
                if(icon!=null)feedback.Float(label.ToUpperInvariant(),"FFFFFF",false,actor,icon:icon,rim:effect.Bool("isBeneficial")?"5ADD9D":"FF7E67",offset:count>1?-64:0);
                break;
            case "action_interrupted":Text("INTERRUPTED",gold,true);break;
            case "action_interrupt_avoided":Text((p.Str("outcome") switch{"dodged"=>"DODGED","parried"=>"PARRIED","resisted"=>"RESISTED",_=>"AVOIDED"})+" INTERRUPT",blue,true);break;
            case "participant_downed":Text("DOWNED",gold,true);break;
            case "enemy_incapacitated":Text("DEFEATED",gold,true);break;
        }
    }

    void Cues(string type,string id,JsonNode? actor,JsonNode? target,JsonNode? p,JsonNode? effect,string loop="",double duration=0){
        int index=0;bool enemySide=actor.Str("team")=="enemies",pet=actor.Str("participantKind") is "class_pet" or "companion";
        var ability=Definition(id);string family=ability.Str("actionFamily"),rule=ability.Str("targetRule");
        void Play(string key,string tint="",int delay=0,bool self=false,JsonNode? anchor=null){
            if(key=="SHIELD"&&(target??actor).Num("currentShield")>0)return;
            if(anchors.TryGetValue((anchor??(self?actor:target??actor)).Str("participantId"),out var at))
                feedback.Show(key,at,enemySide,tint,delay,loop==""?"":loop+":"+index++,duration);
        }
        bool Profile(string table,string? alternate=null){
            var rows=Data.At("profiles").At(table).Rows(alternate??id);bool found=false;
            foreach(var c in rows){Play(c.Str("key"),c.Str("tint"),c.Int("delay"),c.Str("role")=="actor");found=true;}
            return found;
        }
        switch(type){
            case "action_committed":
                if(Profile("commitmentProfiles"))break;
                var tint=id.StartsWith("enemy_frostlight_")?(id=="enemy_frostlight_chime"?"FFD766":"7EEAFF"):id switch{"enemy_angel_shatter"=>"6FE6FF","enemy_angel_bolt"=>"BA57FF","enemy_angel_teal_lock"=>"38DCC5","enemy_arcane_burst"=>EnemyTint(actor),_=>""};
                if(tint!="")Play("CASTING_ORBIT",tint,self:true);
                else if(Member("defensiveAbilities",id))Play("BARRIER",self:true);
                else if(Member("tacticalBuffAbilities",id))Play("BUFF",self:true);
                else if(family is "spell" or "support" or "performance"&&rule.StartsWith("ally"))Play("HEALING_BASE_RING",self:true);
                else if(family is "guard" or "protection"||id.Contains("shield"))Play("BARRIER",self:true);
                else if(family is "command" or "utility" or "fieldcraft" or "mode" or "pet_command"){
                    bool onTarget=family=="pet_command"?rule!="self":(rule.StartsWith("enemy")||rule=="contextual")&&target!=null;
                    Play(onTarget?"STAR_SIGIL":"BUFF_RISING",self:!onTarget);
                }else if(family is "spell" or "support" or "ritual" or "performance" or "note"||ability==null&&!pet&&Magic(id))Play("CASTING_ORBIT",self:true);
                break;
            case "damage_resolved":
                if(p.Str("contactOutcome").Equals("avoided",StringComparison.OrdinalIgnoreCase))break;
                if(id.StartsWith("enemy_frostlight_")){Play("TIME_NOVA","8FDDFF");break;}
                if(id=="enemy_angel_shatter"){Play("TIME_NOVA","6FE6FF");break;}
                if(id=="enemy_angel_bolt"){Play("STAR_NOVA","BA57FF");break;}
                if(id=="enemy_arcane_burst"){Play("STAR_NOVA",EnemyTint(actor));break;}
                if(id is "enemy_eruption" or "world_boss_eruption" or "volcanic_eruption"){Play("TIME_NOVA","FF613B");break;}
                if(!Profile("damageResolveProfiles")){
                    string kind=p.Str("damageType").ToLowerInvariant(),visual=actor.Str("visualAssetKey"),species=visual.Replace("enemy.","").Split('.')[0];
                    bool magic=Member("magicalDamageTypes",kind)||!Member("physicalDamageTypes",kind)&&(family is "spell" or "weave" or "note"||ability==null&&!pet&&!id.StartsWith("paladin_")&&Magic(id));
                    if(magic)Play("BOLT",enemySide?EnemyTint(actor):MagicTint(actor));
                    else if(id!="editor_enemy_boulder_hurl"&&(family=="ranged"||Member("rangedContacts",id)))Play("ARROW");
                    else if(id=="editor_enemy_boulder_hurl"||id.StartsWith("hunter_towerback_")||Member("bluntCreatures",species)||id.StartsWith("paladin_")){Play("IMPACT_HEAVY");break;}
                    else Play(species=="skeleton"||visual.StartsWith("world_event.bone_rising.skeleton")||id.StartsWith("necromancer_skeleton_")||id=="necromancer_risen_wrath"||!pet&&!enemySide?"SLASH_STRAIGHT":"SLASH_FRONTAL");
                }
                Play("IMPACT",delay:110);break;
            case "periodic_damage":Play("IMPACT",p.Str("sourceAbilityId") switch{"mage_knot_the_weave"=>"FF613B","warlock_veinburn"=>"E55353",_=>MagicTint(actor)});break;
            case "healing_resolved":if(!Profile("healingResolveProfiles"))Play("HEALING");break;
            case "shield_applied":Play("SHIELD");break;
            case "status_applied":
                string eid=effect.Str("id");
                if(id=="necromancer_wither")Play("STAR_SIGIL","CD5CFF");
                else if(id=="necromancer_miasma")Play("STAR_CHANNEL","CD5CFF");
                else if(id=="necromancer_pestilent_seed")Play("TIME_SIGIL","CD5CFF");
                else if(id=="chloromancer_withering_seed")Play("STAR_SIGIL","55D97A");
                else if(id=="chloromancer_overgrowth")Play("TIME_CHANNEL","55D97A");
                else if(eid=="chloromancer_heartwood_stand")Play("BARRIER","55D97A");
                else if(eid=="paladin_renewing_light")Profile("healingResolveProfiles",eid);
                else if(eid=="dark_knight_corrupting_strength_status")Play("BUFF_MAJOR","E55353");
                else if(eid is "dark_knight_ward" or "dark_knight_protection")Play("BARRIER","9A64E8");
                else if(eid=="dark_knight_consumed")Play("TIME_CHANNEL","E55353");
                else if(eid.Contains("shield")||eid.Contains("guard")||eid is "paladin_aegis_ward" or "paladin_self_protection"||Member("defensiveAbilities",id))Play("SHIELD");
                else Play(effect.Bool("isBeneficial")?"BUFF_MAJOR":"ASTRAL");
                break;
            case "action_interrupted":
                var source=p.Str("sourceAbilityId");if(source=="")source=id;
                Play(source switch{"hunter_trick_shot"=>"ARROW","warrior_break_step"=>"IMPACT_HEAVY","mage_still_the_loom"=>"CASTING_FLASH",_=>"IMPACT"},source=="mage_still_the_loom"?"70B8FF":"");break;
            case "raid_enrage_started":Play("BUFF_MAJOR","FF613B",self:true);break;
            case "participant_revived":case "participant_recovered":if(!Profile("revivalResolveProfiles")){Play("ASTRAL");Play("HEALING",delay:160);}break;
            case "encounter_reinforcement_wave_triggered":
                if(p.At("spawnedParticipantIds") is JsonArray ids)foreach(var pid in ids)
                    if(ById(pid?.ToString()??"") is {} summoned){Play("CASTING_ORBIT",anchor:summoned);Play("BUFF_RISING",delay:110,anchor:summoned);}
                break;
        }
    }
}
