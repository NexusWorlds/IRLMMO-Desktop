using System.IO;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// DungeonPresentationProjectionPolicy.joinExact and DungeonEnemyPopulation.
// A snapshot is committed only after the entire placement join succeeds.
internal sealed class DungeonPopulation
{
    const string Socket="dungeonLayoutPlacementSocketId", Region="dungeonLayoutRegionId",
        Binding="dungeonThemedLayoutSocketBindingId";
    readonly Dictionary<string,int> defeated=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,int> latest=new(StringComparer.OrdinalIgnoreCase);
    internal WorldActor[] Actors {get;private set;}=[];
    internal void Reset(){defeated.Clear();latest.Clear();Actors=[];}
    internal void Hide()=>Actors=[];
    internal void Defeat(string id,int cycle){
        if(cycle<0)return;
        defeated[id]=Math.Max(cycle,defeated.GetValueOrDefault(id,-1));
        Actors=Actors.Where(a=>!Same(a.Id,id)||a.Creature!.DungeonCycle>cycle).ToArray();
    }
    static bool Same(string a,string b)=>a.Trim().Equals(b.Trim(),StringComparison.OrdinalIgnoreCase);
    static void Require(bool ok){
        if(!ok)throw new InvalidDataException("Dungeon progression does not match the published encounters.");
    }
    static void Match(JsonNode s,JsonNode p){
        var b=s.At("binding");
        Require(s.Str(Region)!=""&&Same(s.Str(Region),p.Str(Region))&&b.Str(Binding)!=""&&Same(b.Str(Binding),p.Str(Binding)));
        foreach(string k in new[]{"stableOrdinal","socketType","pathClassification","branchKey","isRequiredForFinalBoss"}){
            Require((k=="branchKey"||s.At(k)!=null)&&JsonNode.DeepEquals(s.At(k),p.At(k))&&JsonNode.DeepEquals(s.At(k),b.At(k)));
        }
        foreach(string k in new[]{"socketKey","progressionOrder"})Require(s.At(k)!=null&&JsonNode.DeepEquals(s.At(k),p.At(k)));
        foreach(string k in new[]{"prerequisiteSocketId","legalPredecessorRegionId"})Require(Same(s.Str(k),p.Str(k)));
        foreach(string k in new[]{"contentDisplayName","visualAssetKey"})Require(b.At(k)!=null&&JsonNode.DeepEquals(b.At(k),p.At(k)));
    }
    internal void Update(JsonNode definition,JsonNode progress){
        Require(definition.At("sockets") is JsonArray&&progress.At("content") is JsonArray);
        var bySocket=new Dictionary<string,JsonNode>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in progress.Rows("content"))Require(p.Str(Socket).Trim()!=""&&bySocket.TryAdd(p.Str(Socket).Trim(),p));
        var counts=bySocket.Values.Select(p=>p.At("creature")).Where(e=>Same(e.Str("lifeState"),"alive"))
            .CountBy(e=>e.Str("creatureSpawnId").Trim(),StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var next=new List<(WorldActor Actor,double Distance)>();
        var cycles=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(var s in definition.Rows("sockets").OrderBy(s=>s.Int("stableOrdinal")).ThenBy(s=>s.Str("socketKey"))){
            Require(bySocket.Remove(s.Str(Socket).Trim(),out var row));
            var p=row!;Match(s,p);
            if(s.Str("socketType") is not ("elite_encounter" or "final_boss")||p.At("creature") is not {} e)continue;
            string id=e.Str("creatureSpawnId").Trim();
            int cycle=p.Int("sharedCycleNumber",-1);
            var point=new GeoPoint(s.At("anchor").Num("latitude",double.NaN),s.At("anchor").Num("longitude",double.NaN));
            if(id==""||counts.GetValueOrDefault(id)!=1||!Same(e.Str("lifeState"),"alive")||
                e.Str("creatureDefinitionId").Trim()==""||e.Bool("isWorldEventCreature")||e.Num("currentHealth")<=0||
                !Same(p.Str("sharedStatus"),"active")||e.Str("visualAssetKey")==""||e.Str("visualAssetKey")!=p.Str("visualAssetKey")||
                !point.Valid||!(Math.Abs(point.Latitude-e.Num("latitude",double.NaN))<1e-6&&
                    Math.Abs(point.Longitude-e.Num("longitude",double.NaN))<1e-6)||
                cycle<=defeated.GetValueOrDefault(id,-1))continue;
            Require(cycle>=latest.GetValueOrDefault(id,-1));
            cycles[id]=cycle;
            bool boss=s.Str("socketType")=="final_boss";
            bool ready=p.Bool("admissionPrerequisiteSatisfied")&&(!boss||progress.Bool("canChallengeFinalBoss"));
            bool selectable=ready&&e.Bool("isSelectable",true);
            double trigger=e.Num("encounterTriggerRadiusMeters",8),interaction=e.Num("interactionRadiusMeters",12);
            double reach=trigger>0&&interaction>0?Math.Min(trigger+2,interaction):0;
            var info=CreatureActorInfo.Parse(e) with {Reach=reach,Selectable=selectable,DungeonCycle=cycle,DungeonBoss=boss,
                ActiveEncounter=e.Str("activeEncounterId").Trim(),CanAssist=selectable&&e.Bool("canAssist")&&!string.IsNullOrWhiteSpace(e.Str("activeEncounterId"))};
            string label=(!ready?"Locked · ":boss?"Boss · ":"")+p.Str("contentDisplayName");
            next.Add((new WorldActor(label,point,"creature",id,FacingRight:((e.Num("facingDegrees")%360+360)%360)<180,
                VisualAssetKey:e.Str("visualAssetKey"),Moving:info.Animation=="walk",Level:Math.Max(1,e.Int("level",1)),Creature:info),
                e.Num("serverDistanceMeters")));
        }
        Require(bySocket.Count==0);
        foreach(var (id,cycle) in cycles)latest[id]=cycle;
        Actors=next.OrderBy(x=>x.Distance).Select(x=>x.Actor).ToArray();
    }
}

internal sealed partial class WorldMap
{
    WorldActor[] dungeonActors=[];
    internal void SetDungeonActors(WorldActor[] actors){
        dungeonActors=actors;
        RefreshActorPositions(Environment.TickCount64);
        if(selected is {kind:"creature"} key&&FindActor("creature",key.id)?.Creature?.Selectable!=true)ClearSelection();
        InvalidateVisual();
    }
}
