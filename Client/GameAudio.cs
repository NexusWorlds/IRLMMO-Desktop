using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal static class AndroidPresentation
{
    internal static readonly string Root=Path.Combine(ClientSettings.Installation, "Content");
    internal static readonly JsonNode Data=JsonNode.Parse(ClientData.Text("combat-presentation.json"))!;
}

internal sealed class GameAudio : IDisposable
{
    internal static readonly string[] Labels=["Master Volume","Game Sounds","Combat Effects","Background Music","Player Voice"];
    readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop","sound.json");
    readonly int[] levels=[100,100,70,35,100];
    readonly CueMixer mixer=new();
    readonly PackedMusic music=new();
    readonly bool enabled;
    bool active=true,disposed;
    string track="";
    public GameAudio(bool enabled){
        this.enabled=enabled;if(!enabled)return;
        try{if(JsonSerializer.Deserialize<int[]>(File.ReadAllText(file)) is {Length:5} saved)for(int i=0;i<5;i++)levels[i]=Math.Clamp(saved[i],0,100);}catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){}
        ApplyEffects();
    }
    internal int Level(int index)=>levels[index];
    internal void Set(int index,int value){levels[index]=Math.Clamp(value,0,100);if(!enabled)return;ApplyEffects();ApplyMusic();try{Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,JsonSerializer.Serialize(levels));}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}}
    // Windows output trim after Android's channel curves. Also applies to saved settings.
    internal const double EffectsTrim=.35,MusicTrim=.5;
    double Master=>levels[0]/100d;
    internal double Volume(CueBus bus)=>EffectsTrim*Master*(bus==CueBus.World?levels[1]/100d:Math.Sqrt(levels[bus==CueBus.Combat?2:1]/100d));
    internal static double CueGain(bool combat,double raw)=>Math.Clamp(raw*(combat?1.5:2),0,.9);
    void ApplyEffects(){
        mixer.SetVolume(CueBus.Ui,Volume(CueBus.Ui));
        mixer.SetVolume(CueBus.Combat,Volume(CueBus.Combat));
        mixer.SetVolume(CueBus.World,Volume(CueBus.World));
    }
    internal void Active(bool value){active=value;if(!active)mixer.Clear();ApplyMusic();}
    void ApplyMusic(){
        if(enabled&&!disposed)music.Set(track,active?MusicTrim*Master*Math.Sqrt(levels[3]/100d):0);
    }
    internal void Music(string name){
        if(!enabled||disposed||track==name)return;
        track=name;
        ApplyMusic();
    }
    long nextWildlife=Environment.TickCount64+9000;
    internal void Ambience(){
        long now=Environment.TickCount64;
        if(!enabled||disposed||!active||now<nextWildlife)return;
        nextWildlife=now+Random.Shared.Next(18000,36001);
        mixer.Play(SceneSun.Darkness(WorldLight.Minute)>=.5?"night_crickets":"day_birds",1,CueBus.World);
    }
    internal void WorldEffect(string key,int delay=0){
        if(!enabled||disposed||!active||key is not ("class_switch_warp" or "level_up" or "ritual_cinder_awakening" or "ritual_hollow_muster" or "gather_herb_swipe" or "gather_pickaxe_strike" or
            "blacksmith_hammer_strike" or "forge_bellows" or "forge_pour" or "alchemy_grinding" or "alchemy_reaction_pop" or
            "tailoring_cloth" or "tailoring_cut" or "leatherworking_leather" or "leatherworking_cut" or "gather_reward"))return;
        mixer.Play(key,1,CueBus.World,delay:delay);
    }
    internal void Play(string sound,bool combat=false,double scale=1,int priority=1,double pitch=1,int delay=0){
        if(!enabled||!active||disposed)return;
        var record=AndroidPresentation.Data.At("sounds").At(sound);
        bool note=sound.StartsWith("bard_note_");if(!note&&record==null)return;
        mixer.Play(note?sound:record.Str("key"),CueGain(combat,(note?.82:record.Num("gain"))*scale),combat?CueBus.Combat:CueBus.Ui,priority,pitch,delay);
    }
    internal static string BattleMusic(JsonNode session,bool worldEvent=false,bool boss=false,bool dungeon=false){
        if(CombatApi.Terminal(session))return session.Str("status")=="victory"?"music_battle_victory":"music_battle_failure";
        if(session.At("raidEnrageAt")!=null||session.Rows("participants").Any(p=>p.Str("raidGroupId").Length>0))return "music_battle_world_boss";
        boss|=session.Rows("participants").Any(p=>p.Str("team")=="enemies"&&Boss(p.Str("creatureRank")));
        if(dungeon||session.Str("dungeonRunId").Length>0||session.Str("dungeonInstanceId").Length>0)return boss?"music_battle_dungeon_boss":"music_battle_dungeon";
        return worldEvent&&boss?"music_battle_event_boss":"music_battle_regular";
    }
    internal static bool Boss(string rank)=>rank.Trim().ToLowerInvariant().Replace(' ','_').Replace('-','_') is "boss" or "world_boss" or "dungeon_boss" or "raid_boss" or "mini_boss" or "miniboss" or "event_boss" or "world_event_boss";
    public void Dispose(){disposed=true;music.Dispose();mixer.Dispose();}
}
