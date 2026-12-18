using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IRLMMO.Desktop;

// Practice state is a display projection of one signed response. Never send a
// CombatSession, inventory command, damage amount or local clock to training.
internal sealed class TrainingRound
{
    internal const string Player="practice_player",Dummy="practice_dummy",Pet="practice_pet";
    internal readonly JsonNode Data;
    internal readonly JsonNode[] Moves;
    internal readonly string Class;
    internal int Required=>Data.Int("requiredSlot",-1);
    internal bool Complete=>Data.Int("target")==0;
    internal int Health=>Data.Int("health");
    internal int Target=>Data.Int("target");
    internal bool Heavy=>Data.Bool("heavy");
    internal bool ToPet=>Heavy&&Required>=0&&Moves[Required].Str("id")=="warlock_lifepledge";
    internal bool Mana=>Moves.Any(m=>m.Int("cost")>0);
    internal string Pattern=>Data.Str("pattern");
    internal string Meter=>Data.Str("meter");
    internal string Companion=>Class switch{"hunter"=>"Wolf","necromancer"=>"Skeleton","warlock"=>"Bound Demon",_=>""};
    int grace,oath,shield;
    bool focused,verdict;
    string phrase="";
    internal TrainingRound(JsonNode data,TrainingRound? prior=null,int played=-1){
        Data=data;Moves=data.Rows("moves").ToArray();
        Class=LifetimeProgress.FieldText(data,"classId",data.Str("name").ToLowerInvariant().Replace(' ','_'));
        if(Moves.Length!=7||Moves.Any(m=>m.Str("id")=="")||Required>=7||data.Int("target",-1)<0||
            data.Int("health",-1)<0||Class==""||!Complete&&data.Str("token")=="")
            throw new InvalidDataException("This training layout needs a newer client.");
        if(prior==null)return;
        if(Class!=prior.Class)throw new InvalidDataException("Training class changed. Restart this lesson.");
        grace=prior.grace;oath=prior.oath;focused=prior.focused;verdict=prior.verdict;
        var id=prior.Moves[played].Str("id");
        switch(id){
            case "priest_guiding_spark" or "priest_searing_light" or "priest_smite":
                if(Target<prior.Target)grace=Math.Min(grace+1,3);break;
            case "priest_mend" when prior.Health!=100:grace=(grace+1)%4;break;
            case "paladin_valiant_strike" or "paladin_guardians_verdict" or "paladin_steady_strike":
                oath=Math.Min(3,oath+(id=="paladin_steady_strike"&&prior.Meter.StartsWith("Opening")?2:1));
                verdict=id=="paladin_guardians_verdict"&&prior.Meter.StartsWith("Opening");break;
            case "paladin_aegis_ward" or "paladin_renewing_light":if(oath==3)oath=0;verdict=false;break;
            case "warlock_lifepledge":shield=Math.Max(0,prior.Health-Health)*14/10;break;
            default:
                if(Focus(id)!="")focused=true;
                if(Class=="bard"&&prior.Pattern.Length==2&&BardCombatState.IsNote(id))
                    phrase=data.Str("feedback").Split('\u00b7').ElementAtOrDefault(2)?.Trim()??"";
                break;
        }
    }
    internal static string Focus(string id)=>id is "hunter_pet_commands" or "necromancer_command_undead" or "warlock_command_demon"?
        id.Split('_')[0]+"_focus_target":"";
    internal static bool ChooseAlly(string id,JsonNode? def)=>def.Str("targetRule") is {Length:>0} rule?rule=="ally_any":
        id is "priest_mend" or "priest_blessing_of_resolve" or "priest_faith_ward" or "chloromancer_green_mend" or
            "paladin_aegis_ward" or "paladin_blessing_of_courage" or "paladin_renewing_light" or "warrior_interpose";
    internal bool Available(int slot){
        if(slot<0||slot>=7||Complete||Required>=0&&Required!=slot||Data.Int("mana")<Moves[slot].Int("cost"))return false;
        return Moves[slot].Str("id") switch{
            "bard_phrasebook"=>false,"mage_knot_the_weave"=>Pattern.Length>=2,
            "mage_combust_the_braid"=>Data.Int("ticks")>0,_=>true};
    }
    internal bool Matches(string condition)=>condition switch{
        ""=>true,"mana"=>Mana,"focused"=>focused,"two_cinders"=>Pattern=="CC","not_two_cinders"=>Pattern!="CC",
        "dot"=>Data.Int("ticks")>0,"opening"=>Meter.StartsWith("Opening"),"grace_full"=>grace==3,"grace_not_full"=>grace!=3,
        "oath_full"=>oath==3,"oath_not_full"=>oath!=3,"heavy"=>Heavy,"heavy_pet"=>ToPet,"heavy_player"=>Heavy&&!ToPet,_=>false};
    internal string Expand(string text,JsonNode? move)=>Regex.Replace(text,@"\{([a-zA-Z]+)\}",m=>m.Groups[1].Value switch{
        "mentor"=>Data.Str("mentor"),"className"=>Data.Str("name"),"health"=>Health.ToString(),"principle"=>Data.Str("principle"),
        "companion"=>Companion.ToLowerInvariant(),"rewards"=>Data.Bool("questActive")?"Finish to earn EXP and 50 gold.":"Practice only. Your mentor offers First Lessons once per class.",
        "moveName"=>move.Str("id")=="training_tonic"?"Healing potion":move.Str("name"),
        "actionInstruction"=>LifetimeProgress.FieldText(Data,"instruction",move.Str("hint")),
        "potionIntro"=>$"You're at {Health}/100 HP. A healing potion restores lost health. In a real fight you need one in your bag, and healing potions share a cooldown.",
        "potionOpen"=>"Click Potion to open the potion tray. You'll choose what to drink next.",
        "potionDrink"=>"Click the healing potion to drink it. This practice tonic restores up to 30 HP and uses nothing from your bag.",
        _=>m.Value}).Replace("Tap ","Click ").Replace("tap ","click ");
    static JsonArray Strings(IEnumerable<string> values)=>new(values.Select(x=>(JsonNode)JsonValue.Create(x)!).ToArray());
    internal JsonObject Project(string owner,string name,int level,JsonNode appearance,JsonNode definitions,JsonNode? learned,int slot,out int duration){
        string Time(int ms)=>DateTimeOffset.UnixEpoch.AddMilliseconds(ms).ToString("O");
        int Counter(string key,int max)=>int.TryParse(Regex.Match(Meter,key+@" (\d+)/").Groups[1].Value,out var n)?Math.Clamp(n,0,max):0;
        int edge=Counter("Edge",3),corrupt=Counter("Corruption",100);
        JsonObject engine=Class switch{
            "warrior"=>new(){["edgeMarks"]=edge,["edge"]=edge==3?"perfect":edge==2?"keen":"balanced",["lastResolvedFamily"]=Pattern.ToLowerInvariant(),["warriorShieldEquipped"]=true},
            "mage"=>new(){["threads"]=Strings(Pattern.Where(x=>x is 'C' or 'R').Select(x=>x=='C'?"cinder":"rime"))},
            "priest"=>new(){["grace"]=grace},"hunter"=>new(){["fieldcraft"]=Meter.StartsWith("Opening")?"opening":"ready"},
            "paladin"=>new(){["paladinShieldEquipped"]=true,["oath"]=oath},
            "chloromancer"=>new(){["lifeweaveDamageRemainder"]=Math.Max(0,Data.Int("targetMax")-Target)%6},
            "dark_knight"=>new(){["corruption"]=corrupt},_=>new()};
        if(Class=="paladin"){
            if(Meter.StartsWith("Opening")){engine["exposedTargetId"]=Dummy;engine["exposedUntilMs"]=8000;}
            if(verdict)engine["verdictUntilMs"]=10000;
        }
        if(Class=="bard"){
            string[] Notes(string input)=>input.Where(c=>"135".Contains(c)).Select(c=>Moves["135".IndexOf(c)].Str("id")).ToArray();
            var prefix=Notes(Pattern);
            var routes=learned.Rows("phrasebook").Select(p=>GameplayActions.Strings(p,"noteAbilityIds").ToArray()).ToArray();
            if(routes.Length==0)routes=Regex.Matches(Moves[4].Str("hint"),@"\b[135]{3}\b").Select(m=>Notes(m.Value)).ToArray();
            var valid=routes.Where(r=>r.Length>prefix.Length&&r.Take(prefix.Length).SequenceEqual(prefix)).Select(r=>r[prefix.Length]).Distinct().ToArray();
            engine["bardMode"]=Meter.StartsWith("Concordant")?"concordant":"dissonant";
            engine["bardPhraseAbilityIds"]=Strings(prefix);engine["bardValidNextAbilityIds"]=Strings(valid.Length>0?valid:Notes("135"));
            if(phrase!=""){engine["bardLastPhraseDisplayName"]=phrase;engine["bardLastPhraseResolvedAt"]=Time(0);}
        }
        JsonObject Actor(string id,string kind,string title,string cls,int hp,int max)=>new(){
            ["participantId"]=id,["participantKind"]=kind,["displayName"]=title,["classId"]=cls,
            ["team"]=id==Dummy?"enemies":"players",["currentHealth"]=hp,["maximumHealth"]=max,
            ["actualLevel"]=id==Dummy?1:level,["effectiveLevel"]=id==Dummy?1:level,["state"]="ready"};
        var hero=Actor(Player,"character",name,Class,Health,100);
        hero["characterId"]=owner;hero["effectiveAppearance"]=appearance.DeepClone();hero["classEngineState"]=engine;
        hero["currentResource"]=Class=="dark_knight"?corrupt:Mana?Data.Int("mana"):0;hero["maximumResource"]=Mana||Class=="dark_knight"?100:0;
        hero["loadout"]=new JsonObject{["combatAbilityIds"]=Strings(Moves.Take(3).Select(m=>m.Str("id"))),
            ["utilityAbilityIds"]=Strings(Moves.Skip(3).Take(2).Select(m=>m.Str("id")).Where(id=>id!="bard_phrasebook")),["fallbackAbilityId"]=Moves[5].Str("id")};
        var dummy=Actor(Dummy,"enemy","Training Dummy","",Target,Math.Max(1,Data.Int("targetMax")));
        dummy["focusTargetParticipantId"]=ToPet?Pet:Player;
        var actors=new JsonArray(hero,dummy);var effects=new JsonArray();var actions=new JsonArray();var events=new JsonArray();
        void Effect(string id,string target,int ms,int period=0){
            effects.Add(new JsonObject{["statusEffectId"]="practice_"+id,["effectDefinitionId"]=id,["targetParticipantId"]=target,
                ["sourceParticipantId"]=Player,["stackCount"]=1,["appliedAt"]=Time(0),["expiresAt"]=Time(ms),["tickIntervalMilliseconds"]=period,
                ["payload"]=new JsonObject{["targetParticipantId"]=Dummy}});
        }
        if(Companion!=""){
            var (key,art,focus)=Class switch{
                "hunter"=>("hunter_wolf","enemy.wolf.gray","hunter_companion_focus_target"),
                "necromancer"=>("necromancer_skeleton_soldier","enemy.skeleton.soldier","necromancer_companion_focus_target"),
                _=>("warlock_bound_demon","enemy.alien.wizard","warlock_demon_focus_target")};
            var pet=Actor(Pet,"class_pet",Companion,key,100,100);
            pet["ownerParticipantId"]=Player;pet["visualAssetKey"]=art;pet["currentShield"]=shield;actors.Add(pet);
            if(focused||Class=="warlock"&&Meter.Contains("Focused"))Effect(focus,Pet,10000);
            if(shield>0)Effect("warlock_lifepledge_shield",Pet,6000);
        }
        if(Class=="hunter"&&Meter.StartsWith("Opening"))Effect("opening_exposed",Dummy,8000);
        var dot=Class switch{"mage"=>"weave_scorching_braid","necromancer"=>"necromancer_wither","chloromancer"=>"chloromancer_withering_seed",_=>""};
        if(dot!=""&&Data.Int("ticks")>0)Effect(dot,Dummy,Data.Int("ticks")*2000,2000);
        JsonNode? Def(string id)=>definitions.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id);
        void Cast(JsonNode actor,string recipient,string id,string label,int ms){
            if(ms<=0||Complete)return;
            string key=actor.Str("participantId")+"-"+id;
            actor["currentActionId"]=key;actor["state"]="committed";
            actions.Add(new JsonObject{["actionId"]=key,["actorParticipantId"]=actor.Str("participantId"),["targetParticipantId"]=recipient,
                ["status"]="committed",["abilityId"]=id,["committedAt"]=Time(0),["resolvesAt"]=Time(ms),
                ["result"]=id is "warlock_demons_tithe" or "warlock_dreadflow" or "warlock_veinburn"?
                    new JsonObject{["kind"]="warlock_committed_channel",["tickCount"]=3,["completedTicks"]=0}:null});
            events.Add(new JsonObject{["eventType"]="action_committed",["sequence"]=0,["actorParticipantId"]=actor.Str("participantId"),
                ["abilityId"]=id,["payload"]=new JsonObject{["actionId"]=key,["displayName"]=label,["reactionHint"]=Def(id).Str("tacticalHint"),
                ["canBeInterrupted"]=Def(id).Bool("canBeInterrupted",id=="enemy_heavy_tell")}});
        }
        string swing=Heavy?"enemy_heavy_tell":"enemy_basic_strike";
        int swingMs=Def(swing).Int("commitmentMilliseconds");if(swingMs<=0)swingMs=Heavy?2400:1100;
        Cast(dummy,ToPet?Pet:Player,swing,Def(swing).Str("displayName",Heavy?"Heavy Tell":"Basic Strike"),swingMs);
        duration=0;
        if(slot>=0){
            var move=Moves[slot];string raw=move.Str("id"),id=Focus(raw) is {Length:>0} cmd?cmd:raw;
            var def=Def(id);int ms=slot==6?0:def.Int("commitmentMilliseconds",850);
            Cast(hero,id=="warlock_lifepledge"?Pet:ChooseAlly(id,def)||def.Str("targetRule")=="self"?Player:Dummy,id,def.Str("displayName",move.Str("name")),ms);
            duration=Math.Max(ms,swingMs);
        }
        return new(){["combatSessionId"]="training",["status"]="active",["stateVersion"]=Data.Int("step"),["participants"]=actors,
            ["actions"]=actions,["statusEffects"]=effects,["recentEvents"]=events,["serverTimeUtc"]=Time(0)};
    }
}
