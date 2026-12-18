using System.Text.Json.Nodes;
using System.Globalization;

namespace IRLMMO.Desktop;

// The private roster and route epoch come from Android's village/story contract.
// This presentation never publishes village NPC positions or claims GPS evidence.
internal sealed record VillageNpcIdentity(string VillageId,string OwnerUserId,string DefinitionId,double Scale)
{
    public bool IsBramble=>DefinitionId=="npc.story.bramble.v1";
    public bool DirectService=>DefinitionId is "npc.vendor.furniture.v1" or "npc.vendor.pet.hilda_nadir.v1" or "village_auctioneer";
}
internal sealed class VillageNpcRoster
{
    private sealed record Waypoint(double X,double Y,double Idle);
    private sealed record Entry(WorldActor Actor,Waypoint[] Points,double[] Durations,double Cycle,long Start,int Facing);
    private readonly VillageOverlay village;
    private readonly Entry[] entries;
    private readonly long offset;
    internal WorldActor? Dummy {get;private init;}
    internal bool HasRoutes=>entries.Any(e=>e.Points.Length>1);
    internal long SampleOffset=>offset;
    private VillageNpcRoster(VillageOverlay village,Entry[] entries,long offset){this.village=village;this.entries=entries;this.offset=offset;}
    static long Epoch(JsonNode? n,string field,long fallback)=>DateTimeOffset.TryParse(n.Str(field),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var t)?t.ToUnixTimeMilliseconds():fallback;
    public static VillageNpcRoster Parse(VillageOverlay village,JsonNode response,long now,VillageNpcRoster? previous=null)
    {
        var story=response.At("story")??response;string owner=story.Str("ownerUserId"),id=story.Str("villageId");
        if(id.Length==0||id!=village.Id||owner.Length==0)throw new InvalidOperationException("Village NPC roster identity did not match your village.");
        long server=Epoch(story,"serverTimeUtc",now);var entries=new List<Entry>();
        foreach(var n in story.Rows("npcs")){
            string state=n.Str("npcStateId"),definition=n.Str("npcDefinitionId");
            // The enclosing story already has a verified village ID. Accept
            // compact rows which inherit it, but not a conflicting explicit ID.
            if(state.Length==0||definition.Length==0||n.Str("villageId",id)!=id||n.Str("presenceState","active")!="active")continue;
            double x=n.Num("localXCm",double.NaN),y=n.Num("localYCm",double.NaN);if(!double.IsFinite(x)||!double.IsFinite(y))continue;
            var identity=new VillageNpcIdentity(id,owner,definition,Math.Clamp(n.Num("presentationScale",1.15),.5,2.5));
            var actor=new WorldActor(n.Str("displayName","Village resident"),village.At(x,y),"npc",state,SpineAvatar.Appearance(n),VisualAssetKey:identity.IsBramble?n.Str("markerAssetKey","pet.titan"):"",Npc:new(n.Str("role","NPC"),n.Str("description"),Math.Max(1,n.Int("interactionRadiusCm",170))/100d,n.Bool("isInteractable"),false,story.Bool("isOwner")?n.Str("questIndicator","none"):"none"),VillageNpc:identity);
            JsonNode? route=null;try{route=n.At("routeDefinitionJson") is JsonObject o?o:JsonNode.Parse(n.Str("routeDefinitionJson","{}"));}catch{}
            double speed=route.Num("movementSpeedCmPerSecond");
            var points=route.Int("schemaVersion")==1&&speed>0?route.Rows("waypoints").Select(p=>new Waypoint(p.Num("xCm"),p.Num("yCm"),Math.Max(1,p.Num("idleMilliseconds",1200)))).ToArray():[];
            if(points.Length==0)points=[new(x,y,2000)];
            var durations=points.Select((p,i)=>p.Idle+Math.Max(1,Math.Sqrt(Math.Pow(points[(i+1)%points.Length].X-p.X,2)+Math.Pow(points[(i+1)%points.Length].Y-p.Y,2))/Math.Max(1,speed)*1000)).ToArray();
            entries.Add(new(actor,points,durations,durations.Sum(),Epoch(n,"routeStartedAt",server),n.Int("facingDegrees")));
        }
        // Preserve the established clock across story refreshes. Request latency
        // must not rewind a resident on the same route every eight seconds.
        long offset=server-now;
        if(previous?.village.Id==id&&Math.Abs(offset-previous.offset)<2000)offset=previous.offset;
        return new(village,entries.ToArray(),offset){
            Dummy=story.Bool("isOwner")&&village.Dummy is {} point?
                new("Training Dummy",point,"training",id,DummyRadius:story.Int("trainingDummyInteractionRadiusCm",1200)/100d):null};
    }
    public IReadOnlyList<WorldActor> Actors(long now)=>entries.Select(e=>{
        var p=e.Points[0];double x=p.X,y=p.Y;int facing=e.Facing;bool moving=false;
        if(e.Points.Length>1){double t=Math.Max(0,now+offset-e.Start)%e.Cycle;for(int i=0;i<e.Points.Length;i++){
            if(t>e.Durations[i]){t-=e.Durations[i];continue;}
            p=e.Points[i];var q=e.Points[(i+1)%e.Points.Length];double f=Math.Clamp((t-p.Idle)/Math.Max(1,e.Durations[i]-p.Idle),0,1);x=p.X+(q.X-p.X)*f;y=p.Y+(q.Y-p.Y)*f;moving=f>0;if(moving)facing=((int)Math.Round(Math.Atan2(q.X-p.X,p.Y-q.Y)*180/Math.PI)+360)%360;break;
        }}
        return e.Actor with{Point=village.At(x,y),Moving=moving,FacingRight=facing>0&&facing<180};
    }).ToArray();
}
