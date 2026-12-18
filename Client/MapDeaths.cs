namespace IRLMMO.Desktop;

// A death is a visual left at the spawn's feet, separate from live map actors.
// The sheet can still be decoding on the first paint after combat.
internal sealed class MapDeath(WorldActor actor,long queuedAt,int durationMs)
{
    internal WorldActor Actor { get; }=actor;
    private long? started;
    internal bool Expired(long now)=>now-(started??queuedAt)>=durationMs;
    internal int Frame(long now,int count){
        if(Expired(now))return -1;
        started??=now;
        return (int)(Math.Max(0,now-started.Value)*count/durationMs);
    }
}

internal sealed partial class WorldMap
{
    private IReadOnlyList<WorldActor> liveActors=[];
    private readonly Dictionary<string,MapDeath> deaths=new(StringComparer.OrdinalIgnoreCase);
    // A completed animation must stay suppressed across repeated cell snapshots,
    // including a snapshot that temporarily omits this spawn.
    private readonly Dictionary<string,long> defeatedVersions=new(StringComparer.OrdinalIgnoreCase);
    internal MapDeath? DeathFor(string id)=>deaths.GetValueOrDefault(id);

    private void RecordDefeat(WorldActor actor,long now){
        long version=actor.Creature?.StateVersion??0;
        if(defeatedVersions.TryGetValue(actor.Id,out var seen)){
            defeatedVersions[actor.Id]=Math.Max(seen,version);
            return;
        }
        defeatedVersions.Add(actor.Id,version);
        if(selected is {kind:"creature"} key&&actor.Id.Equals(key.id,StringComparison.OrdinalIgnoreCase))ClearSelection();
        int duration=creatures.DeathDuration(actor.VisualAssetKey);
        if(duration>0)deaths[actor.Id]=new MapDeath(actor,now,duration);
    }

    internal void DefeatCreature(string id,long now){
        var actor=liveActors.FirstOrDefault(a=>a.Kind=="creature"&&a.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
        if(actor==null)return;
        RecordDefeat(actor,now);
        liveActors=liveActors.Where(a=>a!=actor).ToArray();
        RefreshActorPositions(now);
    }

    private void ApplyActorRoster(IReadOnlyList<WorldActor> roster){
        long now=Environment.TickCount64;
        var live=new List<WorldActor>(roster.Count);
        foreach(var actor in roster){
            if(actor.Kind=="creature"&&actor.Creature is {} info){
                if(info.LifeState=="defeated"){
                    if(actor.Id.Length>0&&(!info.WorldEvent||eventMembers.ContainsKey(actor.Id)))RecordDefeat(actor,now);
                    continue;
                }
                if(info.LifeState!="alive")continue;
                if(defeatedVersions.TryGetValue(actor.Id,out var version)){
                    if(version>0&&info.StateVersion>0&&info.StateVersion<=version)continue;
                    defeatedVersions.Remove(actor.Id);
                    deaths.Remove(actor.Id);
                }
            }
            live.Add(actor);
        }
        liveActors=live;
    }
}
