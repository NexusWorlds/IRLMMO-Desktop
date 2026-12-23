using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
namespace IRLMMO.Desktop;

internal static class PresentationTests
{
    internal static async Task<string> VerifyAudioAsync(){
        // Even ten simultaneous full-amplitude samples at this test gain sum
        // to less than 0.001 PCM units and round to digital silence.
        using var mixer=new CueMixer();
        foreach(var key in StressCues)mixer.Play(key,1e-9,CueBus.Combat,pitch:.9);
        for(int i=0;i<250&&mixer.Submitted<240;i++)await Task.Delay(20);
        var log=new List<string>{"waveOut submitted buffers "+mixer.Submitted+", queue starvations "+mixer.Starvations};
        if(mixer.Submitted<240||mixer.Starvations!=0)throw new InvalidOperationException(log[0]);
        using var player=new PackedMusic();
        foreach(string track in Tracks()){
            int before=player.Submitted;
            player.Set(track,1e-9);
            for(int i=0;i<150&&player.Submitted<before+12;i++)await Task.Delay(20);
            if(player.Submitted<before+12)throw new InvalidOperationException(track+" failed to stream");
            log.Add(track+" ready");
        }
        return string.Join(Environment.NewLine,log);
    }
    static string[] Tracks() => MediaArchive.Keys.Where(k=>k.StartsWith("audio/music_")&&k.EndsWith("/0"))
        .Select(k=>k.Split('/')[1]).ToArray();

    static void TestMusic(Action<bool,string> check){
        using var player=new PackedMusic();
        check(Tracks().Length==12,"all Android soundtracks are packaged");
        foreach(var name in Tracks()){
            var target=new short[882];
            player.Set(name,0,false);
            check(!player.Fill(target),name+" paused");
            player.Set(name,1,false);
            int blocks=0;
            bool audible=false;
            while(MediaArchive.Has("audio/"+name+"/"+blocks)){
                var bytes=MediaArchive.Read("audio/"+name+"/"+blocks++);
                var samples=new short[bytes.Length/2];
                if(!player.Fill(samples)||!System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()).SequenceEqual(bytes))
                    throw new InvalidDataException(name+" stream mismatch");
                audible|=samples.Any(s=>s!=0);
            }
            bool loop=name is not ("music_battle_failure" or "music_battle_victory");
            check(audible&&player.Fill(target)==loop,name+" streams every frame and respects completion mode");
        }
    }

    static readonly string[] StressCues=["sfx_fire_impact","sfx_heal","sfx_revive","sfx_shield","sfx_magic_impact",
        "sfx_creature_attack","sfx_debuff","sfx_fire_cast","sfx_melee_swing","sfx_heavy_impact"];
    static void TestMix(Action<bool,string> check){
        using var levels=new GameAudio(false);
        check(Math.Abs(levels.Volume(CueBus.Ui)*GameAudio.CueGain(false,.22)-.154)<1e-6&&levels.Volume(CueBus.Combat)*GameAudio.CueGain(true,1) is >.26 and <.27,"quieter desktop effects retain the Android category curves");
        levels.Set(1,0);
        check(levels.Volume(CueBus.Ui)==0&&levels.Volume(CueBus.World)==0&&levels.Volume(CueBus.Combat)>0,"Game Sounds mute leaves combat independent");
        levels.Set(0,0);
        check(levels.Volume(CueBus.Combat)==0,"master silence overrides combat volume");
        using var single=new CueMixer();
        TestMusic(check);
        var source=CueMixer.Read("bard_note_root");
        var note=new short[source.Length];
        single.Play("bard_note_root",1,CueBus.Combat,output:false);
        single.Mix(note);
        check(note.AsSpan(100,note.Length-500).SequenceEqual(source.AsSpan(100,source.Length-500)),"unpitched note preserves the original PCM between fades");
        check(note[0]==0&&Math.Abs(note[^1])<10,"note fades out without a discontinuous tail");
        using var batched=new CueMixer();
        using var once=new CueMixer();
        foreach(var m in new[]{batched,once})m.Play("bard_note_root",1,CueBus.Combat,pitch:.9,delay:75,output:false);
        var combined=new short[882*50];once.Mix(combined);
        var block=new short[882];bool same=true;
        for(int i=0;i<combined.Length;i+=block.Length){
            batched.Mix(block);same&=block.AsSpan().SequenceEqual(combined.AsSpan(i,block.Length));
        }
        int onset=(int)Math.Round(.075*44100);
        check(same&&combined.Take(onset*2).All(x=>x==0)&&combined.Skip(onset*2).Any(x=>x!=0),"delayed critical hit is sample-aligned across device buffers");
        int expected=(int)Math.Round((source[1800]*.1+source[1802]*.9));
        check(Math.Abs(combined[(onset+1001)*2]-expected)<=1,"critical pitch interpolates adjacent source frames");
        using var menu=new CueMixer();
        using var four=new CueMixer();
        foreach(var key in StressCues.Take(5))menu.Play(key,.3,CueBus.Ui,output:false);
        foreach(var key in StressCues.Skip(1).Take(4))four.Play(key,.3,CueBus.Ui,output:false);
        var reference=new short[882];
        menu.Mix(block);four.Mix(reference);
        check(block.Any(x=>x!=0)&&block.SequenceEqual(reference),"rapid menus keep Android's four most recent equal-priority cues");
        menu.SetVolume(CueBus.Ui,.5);
        menu.Mix(block);four.Mix(reference);
        menu.Mix(block);four.Mix(reference);
        check(reference.Any(x=>x!=0)&&block.Zip(reference,(a,b)=>Math.Abs(2*a-b)).Max()<=1,"live slider ramps already playing sounds to the new level");
        menu.SetVolume(CueBus.Ui,0);
        menu.Mix(block);
        check(block.Skip(352).All(x=>x==0)&&!menu.Mix(block),"muting fades active sounds and stops the queue");
        using var crowd=new CueMixer();
        foreach(var key in StressCues)crowd.Play(key,1,CueBus.Combat,output:false);
        int peak=0;
        for(int i=0;i<225;i++){
            crowd.Mix(block);
            foreach(int sample in block)peak=Math.Max(peak,Math.Abs(sample));
        }
        check(peak==CueMixer.Ceiling&&peak<short.MaxValue,"ten loud simultaneous cues trigger stereo limiting below clipping");
        check(block.All(x=>x==0),"overlapping cues drain to silence");
    }
    static void CheckCombatPack(Action<bool,string> check,JsonNode data)
    {
        var pack = CombatEffectPack.Installed;
        var keys = data["sheets"]!.AsObject().Select(p => p.Value!.Str("file")).Order(StringComparer.Ordinal).ToArray();
        check(pack.Count == 34 && keys.Distinct().Count() == pack.Count &&
            CombatFeedback.Sheets.Values.Sum(v => v.Count) == 1023, "34 packed Android sheets cover 1,023 frames");
        // Hash the original Android WebP files in logical path order, including their RIFF headers.
        using var rollup = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var key in keys)
        {
            using var image = pack.Open(key);
            using var copy = new MemoryStream();
            image.CopyTo(copy);
            rollup.AppendData(copy.GetBuffer(), 0, (int)copy.Length);
        }
        check(Convert.ToHexString(rollup.GetHashAndReset()) ==
            "51CA3C084DEF664ADAC913370354314BD3857535FA6B6D1B3F6F03D623297D64",
            "all combat sheets reproduce the original reviewed Android bytes");
        bool Rejected(Action probe)
        {
            try { probe(); return false; }
            catch (InvalidDataException) { return true; }
        }
        check(Rejected(() => pack.Open("../combat_vfx/arrow_orange.webp")), "effect lookup never accesses alternate disk paths");
        using var resource = CombatEffectPack.Resource("combat-vfx.irlpak");
        var bytes = new byte[checked((int)resource.Length)];
        resource.ReadExactly(bytes);
        var hash = SHA256.HashData(bytes);
        bytes[^1] ^= 1;
        check(Rejected(() => CombatEffectPack.Read(new MemoryStream(bytes), hash)), "changed pack rejected before decoding");
        bytes[^1] ^= 1;
        void RejectInvalid(string label, Action<byte[]> mutate)
        {
            var invalid = (byte[])bytes.Clone();
            mutate(invalid);
            check(Rejected(() => CombatEffectPack.Read(new MemoryStream(invalid), SHA256.HashData(invalid))),label);
        }
        RejectInvalid("unsupported effect pack version rejected", b => b[7] = 2);
        RejectInvalid("oversized sheet rejected", b => b[44] = 127);
        RejectInvalid("duplicate sheet ID rejected", b =>
            Array.Copy(b, 12, b, 48 + System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(44)), 32));
        check(!Directory.Exists(Path.Combine(AndroidPresentation.Root,"combat_vfx")) ||
            !Directory.EnumerateFiles(Path.Combine(AndroidPresentation.Root,"combat_vfx"),"*", SearchOption.AllDirectories).Any(),
            "no loose combat sheets in the Windows installation");
    }

    internal static async Task RunAsync(Action<bool,string> check,UiCatalog catalog){
        TestMix(check);
        var data=AndroidPresentation.Data;
        CheckCombatPack(check,data);
        check(CombatView.CastCountdown(1)=="0.1s"&&CombatView.CastCountdown(1001)=="1.1s"&&CombatView.CastCountdown(0)=="0.0s","cast countdown never displays zero before the deadline");
        foreach(var (key,s) in CombatFeedback.Sheets){
            var frames=(await s.Load()).Frames;
            check(frames.Length==s.Count&&frames.All(f=>f.IsFrozen)&&s.Fps>0&&s.End<=s.Count&&s.Start<s.End,"Android VFX frames and loop "+key);
        }
        check(CombatFeedback.Sheet.CachedBytes is >0 and <=CombatFeedback.Sheet.Budget,"effect cache remains within Android 24 MiB budget");
        var shield=CombatFeedback.Sheets["SHIELD"];
        var art=await shield.Load();
        check(ReferenceEquals(art,await shield.Load()),"shield effects and bubble crops share a single decoded sheet");
        var bubble=art.Bubbles;
        check(bubble.Length==30&&bubble.All(b=>b.IsFrozen&&b.PixelWidth==68&&b.PixelHeight==68),"shield crops decode on worker threads");
        check(data.At("sets").At("cast_charged") is JsonArray charged&&charged.Any(n=>n?.ToString()=="enemy_arcane_burst"),"Android charged-cast table imported");
        var profiles=data["profiles"]!.AsObject().SelectMany(group=>group.Value!.AsObject()).ToArray();
        check(profiles.Length==164&&profiles.All(k=>k.Value!.AsArray().All(row=>CombatFeedback.Sheets.ContainsKey(row.Str("key")))),"all 164 Android combat mappings have effect sheets");
        var clips=MediaArchive.Keys.Where(k=>k.StartsWith("audio/")&&!k.StartsWith("audio/music_")).Select(k=>k[6..]).ToHashSet();
        check(clips.Count==55&&clips.Contains("ritual_frostlight")&&data["sounds"]!.AsObject().All(pair=>clips.Contains(pair.Value.Str("key"))),"all Android cue mappings refer to imported samples");
        string[] feedback=["OPEN","SELECT","CLOSE","BAG","EQUIP_WEAPON","EQUIP_ARMOR","EQUIP_JEWELRY","MOVE_ITEM","USE_ITEM"];
        var sounds=data["sounds"]!.AsObject();
        check(feedback.All(name=>sounds[name].Str("key")=="sfx_button8"&&sounds[name].Num("gain")==.22)
            &&sounds.Count(pair=>pair.Value.Str("key")=="sfx_button8")==feedback.Length,
            "all menu, bag and inventory actions share Button8 at the Android gain");
        check(sounds["DRINK"].Str("key")=="sfx_potion_drink"&&sounds["TELEPORT"].Str("key")=="sfx_travel_teleport",
            "combat drinking and teleport arrival keep their gameplay sounds");
        using(var ui=new CueMixer()){
            ui.Play(sounds["OPEN"].Str("key"),GameAudio.CueGain(false,sounds["OPEN"].Num("gain")),CueBus.Ui,output:false);
            var click=new short[44100*2];
            ui.Mix(click);
            check(click.Any(v=>v!=0)&&click.Skip(44100*3/2).All(v=>v==0),"Button8 plays through the UI mixer and settles within 750 ms");
        }
        foreach(var key in clips){
            var samples=CueMixer.Read(key);
            check(samples.Length>0&&samples.Length%2==0&&samples.Any(v=>v!=0),"decoded stereo sample "+key);
        }
        foreach(string id in new[]{"warrior_measured_cut","hunter_loose_arrow","mage_draw_cinder","paladin_smite","priest_smite","bard_loose_strum",
            "chloromancer_seed_dart","necromancer_grave_bolt","warlock_dread_spark","dark_knight_dark_slash"}){
            var cls=id.StartsWith("dark_knight_")?"dark_knight":id.Split('_')[0];
            var session=CombatParityTests.Fight(cls);
            var def=CombatParityTests.Ability(id);
            var defs=new JsonObject{["abilities"]=new JsonArray(def)};
            using var view=new CombatView(catalog,"local-char",defs,_=>{},_=>{},()=>{},()=>SpineAvatar.PreviewAppearance,_=>{});
            void Update()=>view.Update(session,"enemy","","",true,false);
            var hit=new JsonObject{["eventType"]="damage_resolved",["sequence"]=1,["actorParticipantId"]="local",["targetParticipantId"]="enemy",
                ["abilityId"]=id,["payload"]=new JsonObject{["contactOutcome"]="critical",["amount"]=32}};
            session["recentEvents"]=new JsonArray(hit);Update();
            var baseline=view.FeedbackState;
            hit["sequence"]=2;Update();var after=view.FeedbackState;Update();
            check(baseline.Text==0&&after.Text==1&&after.Effects>baseline.Effects&&view.FeedbackState==after,cls+" renders impact once and skips historical events");
        }
        using var mixer=new CueMixer();var buffer=new short[16384];
        mixer.Play("bard_note_root",1,CueBus.Combat,output:false);mixer.Play("bard_note_third",.5,CueBus.Combat,output:false);
        mixer.Mix(buffer);check(buffer.Any(x=>x!=0),"overlapping lute notes mix into PCM");
        mixer.Clear();mixer.Mix(buffer);check(buffer.All(x=>x==0),"deactivation clears pending voices");
        check(CombatSound.Pick("action_committed","bard_fifth_note","note",null,null,false)=="bard_note_fifth"&&CombatSound.Pick("action_committed","hunter_loose_arrow","ranged",null,null,false)=="BOW","Bard and ranged commitment cues");
        check(CombatSound.Pick("damage_resolved","hunter_loose_arrow","ranged",null,new JsonObject{["contactOutcome"]="avoided"},false)=="AVOID","dodged arrows play avoidance");
        check(!LevelUpNotice.Awards(null).Any()&&!LevelUpNotice.Awards(new JsonObject{["newLevel"]=8}).Any()&&
            !LevelUpNotice.Awards(new JsonObject{["previousLevel"]=8,["newLevel"]=8}).Any(),"ignore missing, initial and unchanged levels");
        var rewards=LevelUpNotice.Awards(new JsonObject{["classId"]="hunter",["previousLevel"]=12,["newLevel"]=13,["progressionPointsAwarded"]=1,
            ["skinningProgression"]=new JsonObject{["professionName"]="Skinning",["previousLevel"]=3,["newLevel"]=4}}).ToArray();
        check(rewards.SequenceEqual([new LevelUpNotice.Award("Hunter",12,13,1),new LevelUpNotice.Award("Skinning",3,4,0){Profession=true}]),"class and skinning celebrations in server reward order");
        check(CombatBag.Effect(new JsonObject{["healthRestored"]=7})==("HEALING","")&&CombatBag.Effect(new JsonObject{["manaRestored"]=7})==("ASTRAL",""),"health and mana use their own sheets");
        check(CombatBag.Effect(new JsonObject(),"fortitude_elixir_v")==("BUFF_RISING","48CD70")&&
            CombatBag.Effect(new JsonObject(),"minor_offensive_elixir")==("BUFF_MAJOR","FFD240")&&
            CombatBag.Effect(new JsonObject(),"prowess_elixir_ii")==("BUFF_MAJOR","FFD240")&&
            CombatBag.Effect(new JsonObject(),"unknown_prowess_elixir")==("",""),"only Android elixir families receive their tinted effects");
        var now=DateTimeOffset.UtcNow;var clock=new CombatClock();
        clock.Observe(new JsonObject{["serverTimeUtc"]=now.ToString("O")},TimeSpan.FromSeconds(2));
        var observed=clock.Now;clock.Observe(new JsonObject{["serverTimeUtc"]=now.AddSeconds(1).ToString("O")});
        check(observed>=now.AddSeconds(2)&&clock.Now>=observed,"bootstrap time counts and stale broadcasts cannot rewind the combat clock");
        var hud=new JsonObject();
        var vitals=new JsonObject{["characterId"]="Local",["serverTimeUtc"]=now.ToString("O"),["vitals"]=new JsonObject{["health"]=new JsonObject{["current"]=32}}};
        check(!MainWindow.ApplyVitals(hud,vitals,"other")&&hud.Count==0,"reject other adventurers' vitals");
        check(MainWindow.ApplyVitals(hud,vitals,"local")&&hud.At("vitals").At("health").Int("current")==32,"world HUD adopts server health");
        vitals["serverTimeUtc"]=now.AddSeconds(-1).ToString("O");
        check(!MainWindow.ApplyVitals(hud,vitals,"Local"),"late world responses cannot rewind health");
        var won=CombatParityTests.Fight("priest");
        won.Rows("participants").Last()["creatureSpawnId"]="wild";
        check(MainWindow.VictorySpawn(won,"source")=="","keep active enemies on map");
        won["status"]="victory";
        check(MainWindow.VictorySpawn(won,"source")=="source"&&MainWindow.VictorySpawn(won,"")=="wild","remove the encounter spawn after victory with fallback for resumed fights");
        var progress=new CombatProgress();
        var fight=CombatParityTests.Fight("bard");fight["simulationTick"]=42;
        progress.Observe(fight,100);fight["stateVersion"]=23;progress.Observe(fight,7900);
        check(!progress.ShouldPoll(fight,8099)&&progress.ShouldPoll(fight,8100),"command versions cannot hide a stalled simulation");
        progress.Observe(fight,8200,true);
        check(progress.Stalled(8201)&&!progress.ShouldPoll(fight,13099)&&progress.ShouldPoll(fight,13100),"identical REST snapshot retains five-second stall retry");
        fight["simulationTick"]=60;progress.Observe(fight,13200,true);
        check(!progress.Stalled(13300)&&!progress.ShouldPoll(fight,15199)&&progress.ShouldPoll(fight,15200),"recovered REST turns trigger two-second checks");
        fight["simulationTick"]=64;progress.Observe(fight,15500);
        check(!progress.ShouldPoll(fight,22500),"live combat restores the normal silence threshold");
        var next=fight.DeepClone();next["combatSessionId"]="next";next["simulationTick"]=1;
        progress.Observe(next,23000);
        check(!progress.Stalled(23001)&&!progress.ShouldPoll(fight,34000)&&progress.ShouldPoll(next,34000),"new encounter starts an independent progress clock");
        var departing=CombatApi.Player(fight,"local-char")!;
        departing["state"]="retreated";
        check(CombatProgress.Departure(fight,"LOCAL-CHAR")=="You retreated."&&CombatProgress.Departure(fight,"another")==null,"only the explicitly departed party member returns to the map");
        departing["state"]="withdrawn";
        check(CombatProgress.Departure(fight,"local-char")=="You left the fight.","server withdrawal during a party fight");
        fight["status"]="victory";
        check(CombatProgress.Departure(fight,"local-char")==null,"terminal outcome takes precedence over individual departure");
        var defeat=CombatParityTests.Fight("bard");var downed=CombatApi.Player(defeat,"local-char")!;
        defeat["defeatRelease"]=new JsonObject{["isPending"]=true,["releaseAvailableAt"]=now.ToString("O")};
        check(!CombatApi.CanRelease(defeat,downed,now),"release hidden for a living player");
        downed["state"]="downed";
        check(!CombatApi.CanRelease(defeat,downed,now.AddMilliseconds(-1))&&CombatApi.CanRelease(defeat,downed,now),"downed players can release at the exact server deadline");
        defeat["status"]="defeat";check(!CombatApi.PendingRelease(defeat,downed),"terminal outcome replaces pending release");
        var priest=JsonNode.Parse("""{"classId":"priest","classEngineState":{"talentRules":{"priestPurifyCooldownReductionMilliseconds":750}}}""");
        var purify=JsonNode.Parse("""{"id":"priest_purify","cooldownMilliseconds":10000}""");
        check(CombatTiming.Cooldown(priest,purify,null,null,now).AbilityTotal==8.5,"priest talent fallback before ability values arrive");
        check(GameAudio.BattleMusic(new JsonObject{["status"]="victory"})=="music_battle_victory"&&GameAudio.BattleMusic(new JsonObject{["dungeonInstanceId"]="fixture"},boss:true)=="music_battle_dungeon_boss","victory and dungeon boss music selection");
        check(CombatTiming.Bonus(1.41,"hunter")=="1.5s"&&CombatTiming.Bonus(1.41,"bard")=="2s","tactical countdown rounding");
    }
}

public sealed partial class MainWindow
{
    private async Task ReplayFeedbackAsync(Action<string,int,int> render,Func<bool> releaseVisible){
        var s=combatSnapshot!;
        string player=CombatApi.Player(s,MyCharacterId).Str("participantId"),enemy=s.Rows("participants").First(p=>p.Str("team")=="enemies").Str("participantId");
        var before=combatView!.FeedbackState;
        long seq=before.Sequence;
        JsonObject Event(string type,string id,string target,double value)=>new(){
            ["eventType"]=type,["abilityId"]=id,["sequence"]=++seq,["actorParticipantId"]=player,["targetParticipantId"]=target,
            ["payload"]=new JsonObject{["amount"]=value,["contactOutcome"]="critical",["shieldAbsorbed"]=11}};
        s["recentEvents"]=new JsonArray(Event("damage_resolved","hunter_loose_arrow",enemy,125),Event("healing_resolved","priest_mend",player,86));
        CombatTick();var after=combatView.FeedbackState;CombatTick();
        if(after.Text!=3||after.Effects<3||after.Sequence!=seq||combatView.FeedbackState!=after)throw new InvalidOperationException("Missing or duplicated combat feedback "+after);
        await Task.Delay(360);render("smoke-combat-feedback.png",1440,900);
        await Task.Delay(1200);CombatTick();
        if(combatView.FeedbackState.Text!=0)throw new InvalidOperationException("Stale floating combat text");
        var chorus=new JsonArray();
        for(int i=0;i<5;i++){
            foreach(var type in new[]{"status_applied","shield_applied"}){
                var entry=Event(type,"bard_concordant_chorus",i==0?player:"ally"+i,159.6);
                entry["occurredAt"]="2026-12-18T01:00:00Z";
                entry["payload"]!["effectDefinitionId"]="bard_concordant_chorus_shield";
                chorus.Add(entry);
            }
        }
        s["recentEvents"]=chorus;
        CombatTick();CombatTick();
        if(combatView.FeedbackState.Text!=2)throw new InvalidOperationException("Chorus must display one status and one total.");
        await Task.Delay(690);render("smoke-combat-chorus.png",1440,900);
        var next=Event("shield_applied","bard_concordant_chorus",player,38);
        next["occurredAt"]="2026-12-18T01:00:01Z";
        next["payload"]!["effectDefinitionId"]="bard_concordant_chorus_shield";
        chorus.Add(next);CombatTick();
        if(combatView.FeedbackState.Text!=3)throw new InvalidOperationException("Next Chorus cast suppressed.");
        await Task.Delay(1300);CombatTick();
        combatView.Inspect("hunter_read_the_sign");
        if(!combatView.PromptOpen||combatView.TryUseHotkey(1))throw new InvalidOperationException("Inspection leaked input");
        render("smoke-combat-details.png",1440,900);combatView.CloseInspection();
        var multiple=s.DeepClone();
        var bird=multiple.Rows("participants").First(p=>p.Str("team")=="enemies");
        var original=multiple.Rows("actions").First();
        original["resolvesAt"]=combatClock.Now.AddSeconds(7).ToString("O");
        for(int i=1;i<=2;i++){
            var other=bird.DeepClone();other["participantId"]="other"+i;other["currentActionId"]="extra"+i;multiple["participants"]!.AsArray().Add(other);
            var cast=original.DeepClone();cast["actionId"]="extra"+i;cast["actorParticipantId"]="other"+i;
            cast["abilityId"]=i==1?"enemy_arcane_burst":"enemy_support_pulse";
            cast["resolvesAt"]=combatClock.Now.AddSeconds(5-i).ToString("O");multiple["actions"]!.AsArray().Add(cast);
        }
        multiple["raidEnrageAt"]=combatClock.Now.AddSeconds(62).ToString("O");
        multiple.Rows("participants").First()["currentShield"]=50;
        multiple.Rows("statusEffects").First()["expiresAt"]=combatClock.Now.AddSeconds(13).ToString("O");
        combatSnapshot=multiple;CombatTick();await Task.Delay(260);
        if(!combatView.IncomingIds.SequenceEqual(new[]{"enemy_arcane_burst","enemy_basic_strike"}))throw new InvalidOperationException("Incoming casts must sort by deadline and exclude healing.");
        render("smoke-combat-multiple.png",1440,900);
        var crowded=multiple.DeepClone();
        var roster=crowded["participants"]!.AsArray();
        var me=CombatApi.Player(crowded,MyCharacterId)!;
        var column=new JsonArray();
        crowded["statusEffects"]=column;
        string[] icons=["consumable_fortitude_elixir","consumable_offensive_elixir","opening_exposed","enemy_stun","bard_concordant_chorus_shield"];
        void ApplyEffects(string targetId,int count){
            for(int i=0;i<count;i++)
                column.Add(new JsonObject{["targetParticipantId"]=targetId,["effectDefinitionId"]=icons[i],
                    ["stackCount"]=i==2?3:1,["strength"]=10,["expiresAt"]=combatClock.Now.AddSeconds(15+i).ToString("O")});
        }
        for(int n=roster.Count(CombatApi.IsCharacter);n<5;n++){
            var ally=me.DeepClone();
            ally["participantId"]="ally"+n;ally["characterId"]="fixture"+n;
            ally["displayName"]="AI Warrior "+n;ally["currentActionId"]=null;
            ally["activeCompanion"]=null;
            roster.Add(ally);
        }
        int visible=5;
        foreach(var member in crowded.Rows("participants").Where(CombatApi.IsCharacter))
            ApplyEffects(member.Str("participantId"),visible--);
        ApplyEffects(enemy,4);
        combatSnapshot=crowded;CombatTick();await Task.Delay(170);
        render("smoke-combat-buffs.png",1440,900);
        foreach(var effect in column)effect!["expiresAt"]=combatClock.Now.AddSeconds(-1).ToString("O");
        CombatTick();
        render("smoke-combat-buffs-expired.png",1440,900);
        combatSnapshot=multiple;CombatTick();
        var fallen=multiple.Rows("participants").First();
        fallen["state"]="downed";fallen["currentHealth"]=0;
        multiple["defeatRelease"]=new JsonObject{["isPending"]=true,["autoReleaseAt"]=combatClock.Now.AddSeconds(45).ToString("O")};
        CombatTick();render("smoke-combat-release.png",1440,900);
        if(!releaseVisible())throw new InvalidOperationException("Release is inaccessible in live combat");
        combatSnapshot=s;CombatTick();
        root.UpdateLayout();

    }
}
