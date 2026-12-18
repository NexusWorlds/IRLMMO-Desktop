using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

internal sealed record WorldActor(string Name, GeoPoint Point, string Kind, string Id = "", JsonNode? Appearance = null, bool FacingRight = false, string VisualAssetKey = "", bool Moving = false, bool Running = false, bool Ghost = false, bool InCombat = false, string GuildTag = "", int Level = 0, NpcActorInfo? Npc = null, string AppearanceVersion = "", string EquipmentVersion = "", VillageNpcIdentity? VillageNpc=null, CreatureActorInfo? Creature=null, Veilkeeper? Keeper=null,bool PartyInvite=false,bool GuildInvite=false,bool PetDown=false,double DummyRadius=0)
{public bool IsBramble=>VillageNpc?.IsBramble==true||Npc?.DefinitionId=="npc.story.bramble.v1";}
internal sealed class WorldConnection(GameApi api, string characterId) : IAsyncDisposable
{
    private HubConnection? hub;
    private readonly OutdoorPositionStore positions=new(api.BaseUri,api.UserId,characterId);
    private GeoPoint? outdoorOrigin;

    internal void RememberOutdoor(GeoPoint position)
    {
        if(!disposed&&outdoorOrigin is {} origin)positions.Save(new OutdoorPosition(AnchorLabel,origin,position));
    }
    private readonly System.Windows.Threading.Dispatcher dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private CancellationTokenSource lifetime=new();
    private bool disposed,requestingNearby,pumpingVisuals,refreshingHomes,refreshingVillage;
    private long nextNearby;
    private GeoPoint publicPosition=new(double.NaN,double.NaN);
    public NearbyPlayers Nearby {get;}=new(characterId);
    public GeoPoint? HomeAnchor {get;private set;}
    public VillageOverlay? Village {get;private set;}
    internal VillageWalk? ResumedVillage {get;private set;}
    internal static JsonNode VillageState(JsonNode root)=>root.At("village").At("village")!=null?root.At("village")!:root;
    public VillageNpcRoster? VillageNpcs {get;private set;}
    public string? VillageWarning {get;private set;}
    public PetVisual? ActiveCompanion {get;private set;}
    public PetVisual? ActiveClassPet {get;private set;}
    public IReadOnlyList<HomeMarker> VisitableHomes {get;private set;}=[];
    private string? cellKey;
    private (double South, double West, double North, double East)? bounds;
    public string AnchorLabel { get; private set; } = "";
    public string ActiveEncounter {get;private set;}="";
    public JsonNode? WorldStatus {get;private set;}
    public string? MovementBlock { get; private set; } = "Checking server world state…";
    int stateEpoch;
    public int StateEpoch=>stateEpoch;
    public void BlockUntilWorldStateChecked(){
        stateEpoch++;
        MovementBlock="Checking server world state…";
    }
    public bool Connected => hub?.State == HubConnectionState.Connected;
    public async Task<Movement> EnterAsync(CancellationToken ct,JsonNode homeResponse)
    {
        var home = homeResponse.At("home");
        if (home?.At("activeInstance") is JsonObject) throw new InvalidOperationException("Leave your active indoor instance on Android before entering this early desktop build.");
        var hasHome = home.At("anchorLatitude") != null && home.At("anchorLongitude") != null;
        if(hasHome&&home.Bool("isPlaced")){var anchorPoint=new GeoPoint(home.Num("anchorLatitude"),home.Num("anchorLongitude"));if(anchorPoint.Valid)HomeAnchor=anchorPoint;}
        // Do not expose private village-local movement as shared world presence.
        if(hasHome){var villageResponse=await api.GetAsync("/api/game/village",ct);
        var villageSnapshot=VillageState(villageResponse);
        Village=VillageOverlay.Parse(villageSnapshot.At("village"));
        if(villageSnapshot.At("activeMovement") is JsonObject active)
            ResumedVillage=new VillageWalk(Village??throw new InvalidOperationException("Village map unavailable."),active,characterId);
        }
        hub = new HubConnectionBuilder().WithUrl(api.Resolve("/realtime/presence"), opts =>
        {
            opts.AccessTokenProvider = async () => await api.TokenAsync();
        }).Build();
        foreach(var eventName in new[]{"NearbyStateUpdated","PlayerAppeared","PlayerDisappeared"})
        {
            var name=eventName;
            hub.On<JsonNode>(name,payload=>dispatcher.BeginInvoke(new Action(()=>{
                if(disposed||!Connected||!publicPosition.Valid)return;
                Nearby.Accept(name,payload,publicPosition,Environment.TickCount64);_=PumpVisualsAsync();
            })));
        }
        hub.Closed+=_=>{dispatcher.BeginInvoke(new Action(()=>Nearby.Clear()));return Task.CompletedTask;};
        await hub.StartAsync(ct);
        if(ResumedVillage!=null){
            // Restore outdoor coordinates only into the dormant joystick.
            // Do not transition location mode or publish the private position.
            AnchorLabel="home";outdoorOrigin=HomeAnchor??throw new InvalidOperationException("Missing outdoor anchor.");
            if(positions.Read(HomeAnchor) is {} prior){
                outdoorOrigin=prior.Origin;AnchorLabel=prior.Anchor;return prior.CreateMovement();
            }
            return new Movement(HomeAnchor.Value,OutdoorPosition.RadiusMeters);
        }
        // As on Android, resume a joystick session through ordinary no-GPS
        // presence. TransitionLocationMode would put the character back at Home.
        if(positions.Read(HomeAnchor) is {} saved){
            try{
                await SendPresenceAsync(saved.Position,0,ct);
                AnchorLabel=saved.Anchor;
                outdoorOrigin=saved.Origin;
                return saved.CreateMovement();
            }catch(Microsoft.AspNetCore.SignalR.HubException ex) when (
                ex.Message.Contains("implausible_jump",StringComparison.OrdinalIgnoreCase)){
                // A more recent session elsewhere may have changed the accepted position.
                // Let the server choose a fresh anchor under its normal transition rules.
            }
        }
        // Existing Android server contract. Never supply synthetic GPS fixes.
        var anchor = hasHome ? "home" : "last_gps";
        JsonNode response;
        try { response = await Transition(anchor, ct); }
        catch (Exception ex) when (!hasHome && ex.Message.Contains("last_gps_unavailable", StringComparison.OrdinalIgnoreCase))
        { response = await Transition("home", ct); }
        if (!response.Bool("noGpsEnabled") || response.At("latitude") == null || response.At("longitude") == null)
            throw new InvalidOperationException(response.Str("message", "The server did not approve joystick mode."));
        var p = new GeoPoint(response.Num("latitude"), response.Num("longitude"));
        if (!p.Valid) throw new InvalidOperationException("The server did not return a valid starting location.");
        AnchorLabel = response.Str("anchorKind", anchor);publicPosition=p;
        outdoorOrigin=p;
        RememberOutdoor(p);
        return new Movement(p,OutdoorPosition.RadiusMeters);
    }
    private Task<JsonNode> Transition(string anchor, CancellationToken ct) =>
        hub!.InvokeAsync<JsonNode>("TransitionLocationMode", new { characterId, noGpsEnabled = true, joystickAnchor = anchor }, ct);
    readonly PresenceGate presenceGate=new();
    public Task<string> SendPresenceAsync(GeoPoint p,double heading,CancellationToken ct,bool boss=false)=>
        presenceGate.SendAsync(()=>WritePresenceAsync(p,heading,ct,boss),ct);
    async Task<string> WritePresenceAsync(GeoPoint p,double heading,CancellationToken ct,bool boss)
    {
        if (!Connected || !p.Valid) throw new InvalidOperationException("World connection lost.");
        await ResolveCellAsync(p,ct);
        await hub!.InvokeAsync("UpdatePresence", new
        {
            characterId, latitude = p.Latitude, longitude = p.Longitude,
            accuracyMeters = boss?10.0:20.0, speedMetersPerSecond = 0.0, headingDegrees = boss?0:heading,
            movementState = boss?"stationary":"no_gps", currentWorldCellId = cellKey, worldBossPresence = boss
        }, ct);
        if(!boss&&!ct.IsCancellationRequested)RememberOutdoor(p);
        return UpdateNearby(p);
    }
    // The tether endpoint owns this position. Never send a tether coordinate
    // through the outdoor joystick presence method.
    public async Task<string> TetherCellAsync(GeoPoint p,CancellationToken ct){
        await ResolveCellAsync(p,ct);
        return UpdateNearby(p);
    }
    private async Task ResolveCellAsync(GeoPoint p,CancellationToken ct){
        if (bounds is not { } b || p.Latitude < b.South || p.Latitude > b.North || p.Longitude < b.West || p.Longitude > b.East || cellKey == null)
        {
            var query = FormattableString.Invariant($"/api/world/cells/resolve?latitude={p.Latitude}&longitude={p.Longitude}&radiusMeters=250");
            var result = await api.GetAsync(query, ct);
            cellKey = result.Str("worldCellKey");
            var r = result.At("bounds");
            bounds = (r.Num("minLatitude"), r.Num("minLongitude"), r.Num("maxLatitude"), r.Num("maxLongitude"));
            if (string.IsNullOrWhiteSpace(cellKey)) throw new InvalidOperationException("The server did not resolve a world cell.");
        }
    }
    private string UpdateNearby(GeoPoint p){
        publicPosition=p;Nearby.Sweep(p,Environment.TickCount64);_=RequestNearbyAsync();_=PumpVisualsAsync();
        return cellKey!;
    }
    public async Task RefreshVillageNpcsAsync(CancellationToken ct)
    {
        if(disposed||refreshingVillage||Village==null||Village.Id.Length==0)return;refreshingVillage=true;
        try{var response=await api.GetAsync("/api/game/village/story",ct);var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();VillageNpcs=VillageNpcRoster.Parse(Village,response,now,VillageNpcs);Village.ServerBrambleActive=VillageNpcs.Actors(now).Any(a=>a.VillageNpc?.IsBramble==true);VillageWarning=null;}catch(OperationCanceledException){throw;}catch(Exception ex){VillageWarning="Village NPCs: "+ex.Message;}finally{refreshingVillage=false;}
    }
    void ApplyState(JsonNode response)
    {
        ActiveCompanion=PetVisual.Parse(response.At("activeCompanion"),false);ActiveClassPet=PetVisual.Parse(response.At("activeClassPet"),true);
        var status = response.At("worldState");WorldStatus=status;
        var state = status.Str("worldState", status.Str("state"));
        ActiveEncounter=response.At("activeEncounter").Str("encounterId",status.Str("activeEncounterId"));
        MovementBlock = ActiveEncounter.Length > 0 ||
            status.Str("activeEncounterId").Length > 0 || state is "in_combat" or "encounter_locked"
            ? "Active encounter or recovery detected." : null;
    }
    // Reconcile combat independently of NPC loading. Invalidate reads begun before the result.
    public async Task ReconcileAsync(string cell,CancellationToken ct)
    {
        var epoch=++stateEpoch;
        var response=await api.GetAsync($"/api/game/world/cells/{Uri.EscapeDataString(cell)}/creatures",ct);
        if(epoch==stateEpoch&&!disposed&&!ct.IsCancellationRequested)ApplyState(response);
    }
    public async Task<IReadOnlyList<WorldActor>> ActorsAsync(string cell, CancellationToken ct)
    {
        var epoch=stateEpoch;
        var key = Uri.EscapeDataString(cell);
        var npcs = api.GetAsync($"/api/game/world/cells/{key}/npcs", ct);
        var enemies = api.GetAsync($"/api/game/world/cells/{key}/creatures", ct);
        var results = await Task.WhenAll(npcs, enemies);
        if(epoch==stateEpoch)ApplyState(results[1]);
        return results.SelectMany((r, i) => r.Rows(i == 0 ? "npcs" : "creatures")
            .Where(a => a.At("latitude") != null && a.At("longitude") != null)
            .Select(a => new WorldActor(a.Str("displayName", a.Str("name")), new(a.Num("latitude"), a.Num("longitude")), i == 0 ? "npc" : "creature", a.Str("npcSpawnId",a.Str("creatureSpawnId",a.Str("spawnId"))), SpineAvatar.Appearance(a), ((a.Num("facingDegrees",270)%360+360)%360)<180, a.Str("visualAssetKey"),Moving:i==1&&a.Str("mapAnimationState")=="walk",Npc:i==0?NpcActorInfo.Parse(a):null,Level:i==1?Math.Max(1,a.Int("level",1)):a.Int("level"),Creature:i==1?CreatureActorInfo.Parse(a):null)))
            .Where(a => a.Point.Valid).ToArray();
    }
    async Task RequestNearbyAsync()
    {
        if(disposed||!Connected||requestingNearby||Environment.TickCount64<nextNearby)return;
        requestingNearby=true;nextNearby=Environment.TickCount64+20000;
        try{await hub!.InvokeAsync("RequestNearbyState",new{characterId,radiusMeters=350.0},lifetime.Token);}
        catch{ /* Nearby visibility is optional; never interrupt accepted movement. */ }
        finally{requestingNearby=false;}
    }
    async Task PumpVisualsAsync()
    {
        if(disposed||pumpingVisuals||!Connected)return;
        pumpingVisuals=true;
        try{
            while(!disposed&&Connected)
            {
                var requests=Nearby.BeginVisualRequests(Environment.TickCount64,3);if(requests.Count==0)break;
                await Task.WhenAll(requests.Select(async request=>{
                    JsonNode? result=null;try{result=await api.GetAsync(request.Path,lifetime.Token);}catch{}
                    if(!disposed)Nearby.CompleteVisual(request,result,Environment.TickCount64);
                }));
            }
        }finally{pumpingVisuals=false;}
    }
    public async Task RefreshVisitableHomesAsync(CancellationToken ct)
    {
        if(disposed||refreshingHomes)return;refreshingHomes=true;
        try{var response=await api.GetAsync("/api/game/home/visitable",ct);if(!disposed)VisitableHomes=HomeMarker.ParseList(response);}
        catch{VisitableHomes=[];}
        finally{refreshingHomes=false;}
    }
    public async ValueTask DisposeAsync()
    {
        disposed=true;lifetime.Cancel();Nearby.Clear();if (hub != null) { await hub.DisposeAsync(); hub = null; }lifetime.Dispose();
    }
}



