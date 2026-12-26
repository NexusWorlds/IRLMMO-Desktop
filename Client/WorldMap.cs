using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Input;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap : FrameworkElement, IDisposable
{
    private const int MaxContinuousHumanoidAnimations=8;
    private readonly UiCatalog catalog;
    private readonly FantasyMap terrain;
    internal System.Text.Json.Nodes.JsonObject RoadEvidence(GeoPoint point)=>terrain.VillageRoad(point);
    private readonly CreatureSprites creatures;
    private readonly ActorRadialMenu radial;
    private (string kind,string id)? selected;
    private int pressedAction=-1;
    private BitmapSource? activeQuestIcon;
    internal Action<WorldActor>? InspectPlayer;
    internal Func<WorldActor,IReadOnlyList<MapAction>>? PlayerActions;
    IReadOnlyList<MapAction> MapActions(WorldActor actor)=>actor.Kind=="resource"&&Site(actor.Id) is {} site?SiteActions(site):actor.Kind=="player"&&PlayerActions!=null?PlayerActions(actor):ActorRadialMenu.Actions(actor,Position);
    public Action<WorldActor,string>? ActorAction {get;set;}
    public bool HasSelection=>selected!=null;
    private readonly CompanionFollowers followers=new();
    private readonly string localActorId=Guid.NewGuid().ToString("N");
    private IReadOnlyList<WorldActor> presentedActors=[];
    public NearbyPlayers? Nearby {get;set;}
    public GeoPoint? HomeAnchor {get;set;}
    internal Action<HomeMarker>? HomeSelected;
    readonly List<(Rect Bounds,HomeMarker Marker)> homeTargets=[];
    public VillageOverlay? Village {get;set;}
    public VillageNpcRoster? VillageNpcs {get;set;}
    public Action<string>? InteractionNotice {get;set;}
    public IReadOnlyList<HomeMarker> VisitableHomes {get;set;}=[];
    public PetVisual? ActiveCompanion {get;set;}
    public PetVisual? ActiveClassPet {get;set;}
    internal bool Spectral {get;set;}
    internal bool Protected {get;set;}
    internal WorldActor[] Keepers {get;set;}=[];
    internal Task<bool> PrepareVeilAsync()=>creatures.PrepareVeilAsync();
    public IReadOnlyList<WorldActor> RadarActors=>Spectral?Keepers.Where(k=>Position.Distance(k.Point)<=500).OrderBy(k=>Position.Distance(k.Point)).Where((k,i)=>i<3||selected?.id==k.Id).ToArray():presentedActors.Where(a=>a.Kind is "player" or "npc" or "creature").ToArray();
    private readonly System.Windows.Threading.DispatcherTimer animationTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Dictionary<string, BitmapSource> frames = new();
    private readonly Dictionary<string,long> frameTimes = new();
    private readonly Dictionary<string,long> actorRetryAt = new();
    private readonly HashSet<string> pending = new();
    private readonly string avatarKey = Guid.NewGuid().ToString("N");
    private DateTime lastMoved, nextRetry;
    private bool ambientBatchActive;
    private const int AmbientBatchLimit=12;
    internal bool IsWalking=>DateTime.UtcNow-lastMoved<TimeSpan.FromSeconds(1);
    internal Func<string,Speaker>? SpeakerFor;
    private bool facingRight;
    public System.Text.Json.Nodes.JsonNode Appearance { get; set; } = new System.Text.Json.Nodes.JsonObject(); 
    private bool disposed;
    private DrawingGroup? groundDrawing,villageDrawing;
    internal SeasonScene? Season {get;private set;}
    internal void SetSeason(SeasonScene? scene){
        Season=scene;
        terrain.SetSnowCover(scene?.SnowCover("world")==true);
        groundDrawing=null;
        villageDrawing=null;
        InvalidateVisual();
    }
    private (Point camera,Point focus,double width,double height,int zoom,VillageOverlay? village,bool bramble,Rect? badge,int phase,bool subtle,bool bright) villageKey;
    long nextSkyRefresh;
    // TickCount64 on Windows can advance in ~16 ms jumps. Preserve a single
    // high-resolution clock for route sampling, even when the camera is idle.
    readonly long routeEpoch=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    readonly System.Diagnostics.Stopwatch routeClock=System.Diagnostics.Stopwatch.StartNew();
    internal bool PrivateVillage {get;set;}
    bool InVillagePhase=>PrivateVillage||(!Preview&&Village!=null&&Position.Distance(Village.Origin)<=60);
    internal void VillageFrame(long tick){
        if((VillageNpcs?.HasRoutes==true||assistantRows.Length!=0||assistantTracks.Count!=0||followers.Active)&&!disposed)RefreshActorPositions(tick);
    }
    private (Point camera, Point focus, double w, double h, int zoom) groundKey;
    private GeoPoint position = new(48.4284, -123.3656);
    private Point? cameraPixel;
    private Point dragPoint;
    private bool dragging;
    public bool Preview { get; }
    public int Zoom { get; private set; } = 18;
    internal NameplateDirectory? Plates {get;init;}
    public string Nameplate { get; set; } = "Adventurer";
    public IReadOnlyList<WorldActor> Actors { get=>liveActors; set=>ApplyActorRoster(value); }
    public GeoPoint Position
    {
        get => position;
        set
        {
            if(position==value&&walkDisplay==null)return;
            walkDisplay=null;
            var dx=Math.IEEERemainder(value.Longitude-position.Longitude,360);
            if(Math.Abs(dx)>1e-10)facingRight=dx>0;
            lastMoved=DateTime.UtcNow;position=value;InvalidateVisual();
        }
    }
    // Facing is a draw-time transform, never a queued Spine raster job.
    internal bool FacingRight => facingRight;
    internal void SetInputFacing(double east)
    {
        if(east!=0&&facingRight!=(east>0)){facingRight=east>0;InvalidateVisual();}
    }
    internal async Task PrimeTerrainAsync(double w,double h)
    {
        var focus=UiCatalog.Bounds(catalog.Node("WorldHud.editor.json","hud_mapFocus"),w,h,66,90);
        await terrain.WarmPreviewAsync(CameraPixel,new Point(focus.X+focus.Width/2,focus.Bottom),w,h,Zoom);
        groundDrawing=null;InvalidateVisual();
    }
    internal bool IsFollowingPlayer => cameraPixel == null;
    private GeoPoint? travelDisplay,walkDisplay;
    internal GeoPoint DisplayPosition=>travelDisplay??walkDisplay??position;
    // WorldMapAvatarController's separation of gameplay and visual coordinates.
    // Held keys supply a continuous target, so use a short response time instead
    // of accumulating a long trail behind Android's discrete joystick steps.
    internal void FollowWalk(GeoPoint target,double seconds){
        if(position==target&&walkDisplay==null)return;
        var visual=walkDisplay??position;
        position=target;
        double gap=visual.Distance(target);
        double scale=Math.Pow(2,18-Zoom);
        double step=Math.Min(16.8*scale*seconds,Math.Max(5.4*scale*seconds,gap*(1-Math.Exp(-seconds/.04))));
        walkDisplay=gap>=100||gap<=step?null:PartyTravel.Limit(visual,target,step);
        lastMoved=DateTime.UtcNow;
        InvalidateVisual();
    }
    internal void DisplayTravel(GeoPoint? value){
        if(value==travelDisplay)return;
        walkDisplay=null;
        if(value!=null)lastMoved=DateTime.UtcNow;
        travelDisplay=value;InvalidateVisual();
    }
    internal Point CameraPixel => cameraPixel ?? Pixel(DisplayPosition, Zoom);
    internal SnowCamera WeatherCamera => new(CameraPixel,MapFocus(),512*Math.Pow(2,Zoom));
    public WorldMap(UiCatalog catalog, bool preview)
    {
        this.catalog = catalog; Preview = preview; creatures=new CreatureSprites(InvalidateVisual); radial=new ActorRadialMenu(catalog);
        terrain = new FantasyMap(catalog, () => { groundDrawing=null; InvalidateVisual(); });
        animationTimer.Tick += (_, _) => RefreshAvatars();
        Loaded += (_, _) => { animationTimer.Start(); RefreshAvatars(); };
        Unloaded += (_, _) => animationTimer.Stop();
    }
    public void ChangeZoom(int amount)
    {
        if(dungeonZoom)return;
        var next = Math.Clamp(Zoom + amount, 18, 20);
        if (cameraPixel is { } anchor)
        { var scale = Math.Pow(2, next - Zoom); cameraPixel = new Point(anchor.X * scale, anchor.Y * scale); }
        Zoom = next; InvalidateVisual();
    }
    internal void ViewHome(GeoPoint point){cameraPixel=Pixel(point,Zoom);InvalidateVisual();}
    public void CenterCamera() { cameraPixel = null; InvalidateVisual(); }
    internal void PanBy(Vector delta)
    {
        if (!double.IsFinite(delta.X) || !double.IsFinite(delta.Y)) return;
        var p = CameraPixel; var scale = 512 * Math.Pow(2, Zoom);
        cameraPixel = new Point(((p.X - delta.X) % scale + scale) % scale, Math.Clamp(p.Y - delta.Y, 0, scale));
        InvalidateVisual();
    }
    private Point MapFocus()
    {
        var focus=UiCatalog.Bounds(catalog.Node("WorldHud.editor.json","hud_mapFocus"),ActualWidth,ActualHeight,66,90);
        return new(focus.X+focus.Width/2,focus.Bottom);
    }
    public WorldActor? FindActor(string kind,string id)=>kind=="resource"&&Site(id) is {} site?GatherMarker(site):presentedActors.FirstOrDefault(a=>a.Kind==kind&&a.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
    internal bool IsSelectedPlayer(string id)=>selected is {} key&&key.kind=="player"&&key.id==id;
    private WorldActor? Selection()
    {
        if(selected is not {} key)return null;
        var actor=FindActor(key.kind,key.id);
        if(actor==null||actor.Npc is {} n&&!n.InSelectionReach(actor,Position)){ClearSelection();return null;}
        return actor;
    }
    public void ClearSelection(){DetailsSite="";selected=null;pressedAction=-1;InvalidateVisual();}
    internal bool SelectActor(WorldActor actor)
    {
        if(actor.Kind=="resource"){
            if(Site(actor.Id)==null)return false;
            DetailsSite="";selected=(actor.Kind,actor.Id);InvalidateVisual();return true;
        }
        if((dungeonZoom||actor.Creature?.WorldEvent==true)&&actor.Kind=="creature"&&FindActor("creature",actor.Id)!=actor)return false;
        if(Spectral&&actor.Kind is "npc" or "creature" or "training"||Protected&&actor.Kind=="creature"||actor.Kind=="veilkeeper"&&!Spectral)return false;
        if(actor.Id.Length==0||actor.Kind!="training"&&actor.Kind!="veilkeeper"&&actor.Kind!="player"&&actor.Kind!="npc"&&actor.Kind!="creature"||actor.Npc is {} info&&!info.InSelectionReach(actor,Position))return false;
        if(actor.Kind=="npc"&&actor.Npc==null||actor.Kind=="creature"&&(actor.Creature is not {Selectable:true,LifeState:"alive"}||!dungeonZoom&&defeatedVersions.ContainsKey(actor.Id)))return false;
        selected=(actor.Kind,actor.Id);if(actor.Kind=="player")InspectPlayer?.Invoke(actor);InvalidateVisual();return true;
    }
    static double BrambleSize(WorldActor actor)=>Math.Round(88*Math.Clamp((actor.VillageNpc?.Scale??1.15)*1.10,.75,1.90));
    static Point ActorCenter(WorldActor actor,Point foot)=>actor.Kind=="resource"?foot:new(foot.X,foot.Y-(actor.Kind=="training"?28:actor.Kind=="veilkeeper"?42:actor.IsBramble?BrambleSize(actor)*.38:144*(.82-.5)));
    static string ActorLabel(WorldActor actor)=>actor.Kind=="player"&&!string.IsNullOrWhiteSpace(actor.GuildTag)?actor.Name+" ["+actor.GuildTag+"]":actor.Name;
    static double NameplateY(WorldActor actor,Point foot)=>foot.Y-(actor.IsBramble?BrambleSize(actor)*.88+42:actor.Kind=="player"?144*.82-54:144*.82-38);
    // Android NpcMapView and VillageStoryNpcActorView both use a 40dp
    // nameplate with the server's role on a distinct second line. Measure it
    // once, then use the same rectangle for drawing and hit-testing.
    internal sealed record NpcPlate(Rect Bounds,string Name,string Role,FormattedText Primary,FormattedText? Secondary);
    internal NpcPlate NpcNameplate(WorldActor actor,Point foot)
    {
        string name=actor.Name,role=actor.Npc?.Role??"";
        if(string.IsNullOrWhiteSpace(role)||role.Equals(name,StringComparison.OrdinalIgnoreCase))role="";
        double font=actor.IsBramble?11:10,maxWidth=actor.IsBramble?176:146;
        FormattedText Line(string text){var f=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Roboto, Arial"),font,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=maxWidth,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};return f;}
        var primary=Line(name);var secondary=role.Length>0?Line(role):null;
        double width=Math.Min(maxWidth,Math.Max(primary.Width,secondary?.Width??0))+14;
        return new(new Rect(foot.X-width/2,NameplateY(actor,foot),width,40),name,role,primary,secondary);
    }
    Rect LabelHit(WorldActor actor,Point p){if(actor.Kind=="npc")return NpcNameplate(actor,p).Bounds;if(actor.Kind=="creature")return creatures.CreaturePlate(actor,p,VisualTreeHelper.GetDpi(this).PixelsPerDip).Bounds;if(actor.Kind=="player")return PlayerPlateBounds(actor.Name,p,actor.Id);var f=new FormattedText(ActorLabel(actor),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);return new(p.X-f.Width/2-9,NameplateY(actor,p)-2,f.Width+18,26);}
    internal Point PlayerEffectPoint=>Project(DisplayPosition,MapFocus())-new Vector(0,144*(.82-.52));
    internal Point ActorScreenPoint(WorldActor actor)=>Project(DrawPosition(actor),MapFocus());
    internal Point RadialScreenCenter(WorldActor actor)=>ActorCenter(actor,ActorScreenPoint(actor));
    internal WorldActor? HitActor(Point point)
    {
        if(Spectral){
            var keeper=Keepers.Where(a=>{var p=ActorScreenPoint(a);return new Rect(p.X-46,p.Y-112*.82,92,112).Contains(point);})
                .OrderBy(a=>(point-RadialScreenCenter(a)).Length).FirstOrDefault();
            if(keeper!=null)return keeper;
        }
        var candidates=presentedActors.Where(a=>a.Kind is "training" or "npc" or "player" or "creature").Select(a=>{
            var p=ActorScreenPoint(a);var label=LabelHit(a,p);bool bramble=a.IsBramble;double size=bramble?BrambleSize(a):66;
            double scale=a.Creature?.EventScale??1;
            var body=a.Kind=="training"?new Rect(p.X-26,p.Y-57,52,60):a.Kind=="creature"?new Rect(p.X-48*scale,p.Y-90*scale,96*scale,96*scale):bramble?new Rect(p.X-size*.5,p.Y-size*.88,size,size):new Rect(p.X-32,p.Y-128,64,140);
            var quest=new Rect(p.X-16,NameplateY(a,p)-32,32,32);
            bool labelHit=label.Contains(point),questHit=a.Npc?.Quest is "quest" or "quest_active" or "quest_complete"&&quest.Contains(point);
            bool bodyHit=body.Contains(point);
            // A small desktop pointer margin, without letting transparent
            // padding on one actor steal a click on a neighbouring actor.
            if(a.Kind=="npc"){body.Inflate(6,4);label.Inflate(4,2);quest.Inflate(4,2);}
            bool paddedHit=a.Kind=="npc"&&(body.Contains(point)||label.Contains(point)||(a.Npc?.Quest is "quest" or "quest_active" or "quest_complete"&&quest.Contains(point)));
            return (Actor:a,Hit:labelHit||questHit||bodyHit||paddedHit,Priority:labelHit||questHit?0:bodyHit?1:2,Distance:(point-ActorCenter(a,p)).Length);
        }).Where(x=>x.Hit).OrderBy(x=>x.Priority).ThenBy(x=>x.Distance).ToArray();
        return HitSite(point)??candidates.FirstOrDefault().Actor;
    }
    private string pressedSite="";
    private string pressedId="";
    internal bool PressAt(Point point)
    {
        if(Selection() is {Kind: not "resource"} active){
            var center=ActorCenter(active,ActorScreenPoint(active));var actions=MapActions(active);
            int hit=radial.Hit(point,center,radial.Radius(center,ActualWidth,ActualHeight),actions.Count);
            if(hit>=0){pressedId=actions[hit].Enabled?actions[hit].Id:"";pressedAction=hit;InvalidateVisual();return true;}
        }
        pressedSite="";
        if(HitSite(point) is {} site&&SelectActor(site)){
            pressedSite=site.Id;
            return true;
        }
        if(!Spectral&&PetPoint is {} petPoint&&(point-petPoint).Length<=27&&PetClicked!=null){
            ClearSelection();PetClicked();return false;
        }
        if(HitEvent(point) is {} worldEvent){
            ClearSelection();pressedEvent=worldEvent.Str("id");return true;
        }
        if(HitEntrance(point) is {} entrance){
            ClearSelection();pressedEntrance=entrance.Str("dungeonSiteId");return true;
        }
        foreach(var (bounds,marker) in homeTargets.AsEnumerable().Reverse()){
            if(!bounds.Contains(point))continue;
            ClearSelection();HomeSelected?.Invoke(marker);return false;
        }
        var target=HitActor(point);
        if(target==null&&SelectMercenary(point))return false;
        if(target==null){ClearSelection();return false;}
        if(!SelectActor(target))ClearSelection();
        if(target.Npc is {} info&&!info.InReach(target,Position))InteractionNotice?.Invoke($"Move closer to {target.Name} ({Position.Distance(target.Point):0.0} m; reach {info.Reach:0.0} m)");
        return false;
    }
    internal void ReleaseAt(Point point)
    {
        if(pressedSite!=""){
            var id=pressedSite;pressedSite="";
            if(HitSite(point) is {} target&&target.Id==id&&SelectedSite is {} site&&site.Id==id){
                var action=SiteActions(site).Single(a=>a.Id is "gather" or "recover");
                if(action.Enabled)ActorAction?.Invoke(target,action.Id);
                else InteractionNotice?.Invoke(action.Label);
            }
            return;
        }
        if(pressedEvent!=""){
            string id=pressedEvent;pressedEvent="";
            if(HitEvent(point) is {} e&&e.Str("id")==id)SelectEvent?.Invoke(e);
            return;
        }
        if(pressedEntrance!=""){
            string id=pressedEntrance;pressedEntrance="";
            if(HitEntrance(point) is {} row&&row.Str("dungeonSiteId")==id)SelectEntrance?.Invoke(row);
            return;
        }
        if(pressedAction<0)return;int pressed=pressedAction;pressedAction=-1;
        if(Selection() is {Kind: not "resource"} active){
            var actions=MapActions(active);var center=ActorCenter(active,ActorScreenPoint(active));
            var hit=radial.Hit(point,center,radial.Radius(center,ActualWidth,ActualHeight),actions.Count);
            if(hit==pressed&&hit<actions.Count&&actions[hit].Id==pressedId&&actions[hit].Enabled){string id=actions[hit].Id;if(active.Kind!="resource"||id=="close")ClearSelection();if(id!="close")ActorAction?.Invoke(active,id);}
        }InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){if(PressAt(e.GetPosition(this)))CaptureMouse();e.Handled=true;}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if(FinishLeftPress(e.GetPosition(this)))e.Handled=true;
    }
    internal bool FinishLeftPress(Point point)
    {
        if(pressedSite==""&&pressedAction<0&&pressedEntrance==""&&pressedEvent=="")return false;
        try { ReleaseAt(point); }
        finally { if(IsMouseCaptured)ReleaseMouseCapture(); }
        return true;
    }
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    { base.OnMouseRightButtonDown(e); dragPoint = e.GetPosition(this); dragging = CaptureMouse(); if (dragging) Cursor = Cursors.SizeAll; e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging || e.RightButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this); PanBy(p - dragPoint); dragPoint = p; e.Handled = true;
    }
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    { base.OnMouseRightButtonUp(e); if (dragging) { dragging = false; ReleaseMouseCapture(); Cursor = Cursors.Arrow; e.Handled = true; } }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); dragging = false; pressedAction=-1;pressedSite="";pressedEntrance="";pressedEvent=""; Cursor = Cursors.Arrow; }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { base.OnMouseWheel(e); ChangeZoom(Math.Sign(e.Delta)); e.Handled = true; }
    internal static Point Pixel(GeoPoint p, int zoom)
    {
        var scale = 512 * Math.Pow(2, zoom);
        var lat = Math.Clamp(p.Latitude, -85, 85) * Math.PI / 180;
        return new((p.Longitude + 180) / 360 * scale, (1 - Math.Log(Math.Tan(lat) + 1 / Math.Cos(lat)) / Math.PI) / 2 * scale);
    }
    internal Point Project(GeoPoint point, Point focus)
    {
        var p = Pixel(point, Zoom); var camera = CameraPixel; var scale = 512 * Math.Pow(2, Zoom);
        return new Point(focus.X + Math.IEEERemainder(p.X - camera.X, scale), focus.Y + p.Y - camera.Y);
    }
    protected override HitTestResult? HitTestCore(PointHitTestParameters p)=>new Rect(0,0,ActualWidth,ActualHeight).Contains(p.HitPoint)?new PointHitTestResult(this,p.HitPoint):null;
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var w = ActualWidth; var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(40, 63, 47)), null, new Rect(0, 0, w, h));
        var p = CameraPixel;
        var focus = UiCatalog.Bounds(catalog.Node("WorldHud.editor.json", "hud_mapFocus"), w, h, 66, 90);
        var center = new Point(focus.X + focus.Width / 2, focus.Bottom);
        var keyForGround=(p,center,w,h,Zoom); if(groundDrawing==null||groundKey!=keyForGround){var drawing=new DrawingGroup();using(var context=drawing.Open())terrain.Draw(context,p,center,w,h,Zoom,Preview);groundDrawing=drawing;groundKey=keyForGround;}dc.DrawDrawing(groundDrawing);
        var minute=WorldLight.Minute;
        bool floorVisible=dungeonZoom&&DungeonDefinition!=null;
        var phase=floorVisible?SceneSun.Darkness(minute):SceneSun.Shade(dc,new Rect(0,0,w,h),minute);
        var homeBadge=HomeAnchor.HasValue?Village?.HomeBadgeBounds(g=>Project(g,center)):null;
        if(Village is {} village){
            var key=(p,center,w,h,Zoom,Village,village.ServerBrambleActive,homeBadge,(int)(phase*100),SceneSun.Subtle,SceneSun.Bright);
            if(villageDrawing==null||villageKey!=key){
                var drawing=new DrawingGroup();
                using(var context=drawing.Open())village.Draw(context,catalog,g=>Project(g,center),w,h,homeBadge,Season);
                villageDrawing=drawing;villageKey=key;
            }
            dc.DrawDrawing(villageDrawing);
        }
        if(!floorVisible)WorldLight.Personal(dc,Project(DisplayPosition,center),118);
        DrawHomeMarkers(dc,center,w,h,homeBadge);
        DrawWorldBoss(dc,center,w,h);
        DrawEventFog(dc,w,h);
        DrawDungeonFloor(dc,center);
        if(floorVisible){
            SceneSun.Shade(dc,new Rect(0,0,w,h),minute);
            WorldLight.Personal(dc,Project(DisplayPosition,center),118);
        }
        DrawSites(dc,center);
        var visible=dungeonZoom||deaths.Count==0?presentedActors:presentedActors.Concat(deaths.Values.Select(d=>d.Actor));
        var actors = visible.Select(a => (Actor:a,Point:Project(DrawPosition(a),center))).Where(a=>a.Point.X>-100&&a.Point.X<w+100&&a.Point.Y>-150&&a.Point.Y<h+150).ToList();
        var player = Project(DisplayPosition,center);
        creatures.PlayerLabels.Clear();
        if(actors.Any(a=>a.Actor.Kind is "class_pet" or "companion")){
            if(Plates?.Visible("")!=false)creatures.PlayerLabels.Add(PlayerPlateBounds(Nameplate,player,""));
            foreach(var (peer,foot) in actors)
                if(peer.Kind=="player")creatures.PlayerLabels.Add(PlayerPlateBounds(peer.Name,foot,peer.Id));
        }
        var sorted=actors.Select(a=>(Actor:(WorldActor?)a.Actor, a.Point)).Append((Actor:(WorldActor?)null,Point:player)).OrderBy(a=>a.Point.Y);
        foreach(var a in sorted)
        {
            var q=a.Point;
            if(a.Actor is {Kind:"training"} dummy){
                TrainingDummy.Draw(dc,new Rect(q.X-26,q.Y-57,52,60));
                NameplateText(dc,dummy.Name,q.X,NameplateY(dummy,q),null);continue;
            }
            if(a.Actor?.Keeper is {} keeper){
                creatures.DrawKeeper(dc,q,selected?.kind=="veilkeeper"&&selected?.id==a.Actor.Id);
                DrawQuestIndicator(dc,keeper.Quest,new Point(q.X,q.Y-112*.82+110));
                continue;
            }
            if(a.Actor is {Kind:"creature"} enemy&&!dungeonZoom&&DeathFor(enemy.Id) is {} death){
                creatures.Draw(dc,enemy,q,death);
                continue;
            }
            bool ghost=a.Actor?.Ghost??Spectral;
            if(ghost)dc.PushOpacity(.56);
            bool creatureDrawn=DrawActorVisual(dc,a.Actor,q);
            if(ghost)dc.Pop();
            if(a.Actor?.Kind=="player"){
                NameplateText(dc,(a.Actor.Ghost?"◈ ":"")+a.Actor.Name,q.X,q.Y-144*.82+54,a.Actor.Id);
                if(a.Actor.InCombat)Text(dc,"In combat",q.X,q.Y-144*.82+32-PlateExtra(a.Actor.Id),10,Brushes.Orange);
            }
            else if(a.Actor?.Kind=="assistant"){
                var placement=assistantTracks[a.Actor.Id].Placement;
                if(placement.Visible)DrawAssistantBadges(dc,a.Actor.Name,a.Actor.Level,AssistantMember(a.Actor).Str("assistantRoleKey","AI"),q,placement.Overhead);
            }
            else if(a.Actor?.Kind is "companion" or "class_pet")
            { if(creatureDrawn)creatures.DrawPetNameplate(dc,a.Actor,q,VisualTreeHelper.GetDpi(this).PixelsPerDip); }
            else if(a.Actor?.Kind!="creature"){
                if(a.Actor is {Kind:"npc"} resident){DrawNpcNameplate(dc,resident,q);if(resident.Npc is {} npc)DrawQuestIndicator(dc,npc.Quest,new Point(q.X,NameplateY(resident,q)+80));}
                else NameplateText(dc,a.Actor?.Name??Nameplate,q.X,a.Actor==null?q.Y-144*.82+54:NameplateY(a.Actor,q),a.Actor==null?"":null);
            }
            else creatures.DrawCreaturePlate(dc,a.Actor,q,VisualTreeHelper.GetDpi(this).PixelsPerDip,selected is {} key&&key.kind==a.Actor.Kind&&key.id==a.Actor.Id);
        }
        DrawEntrances(dc);DrawDungeonStatus(dc,center);
        if(bubbles.Count>0){
            DrawBubble(dc,"",player,player.Y-144*.82+54);
            foreach(var item in actors)if(item.Actor.Kind=="player")DrawBubble(dc,item.Actor.Id,item.Point,item.Point.Y-144*.82+54);
            foreach(var b in bubbles)if(b.Value.End<=Environment.TickCount64)bubbles.Remove(b.Key);
        }
        if(Selection() is {Kind: not "resource"} selectedActor)
        {
            var anchor=ActorCenter(selectedActor,Project(DrawPosition(selectedActor),center));
            if(anchor.X>=0&&anchor.X<=w&&anchor.Y>=0&&anchor.Y<=h)radial.Draw(dc,anchor,radial.Radius(anchor,w,h),MapActions(selectedActor),pressedAction,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        if (!IsFollowingPlayer) Text(dc, "Map detached — Home to recenter",w/2,15,12,Brushes.Wheat);
        if (!Preview) Text(dc,"© OpenStreetMap contributors · OpenFreeMap",w-180,h-100,11,Brushes.White);
        if(terrain.Status is {} status)Text(dc,status,w/2,35,13,Brushes.Wheat); else if(terrain.PreparingVisibleTerrain)Text(dc,"Loading terrain…",w/2,35,13,Brushes.Wheat);
        if(!frames.ContainsKey(avatarKey)&&SpineAvatar.Error!=null)Text(dc,"Avatar renderer unavailable",player.X,player.Y-50,12,Brushes.Wheat);
        dc.Pop();
    }
    // Selection/interaction eligibility is independent of the actor's renderer.
    // Only dressed characters use the humanoid Spine worker. Creatures and pets
    // always use the Android visual-asset catalogue, even if an old avatar
    // cache entry exists or their sprite sheet has not finished loading.
    private static bool UsesCreatureSprite(WorldActor a)=>a.IsBramble||a.Kind is "creature" or "companion" or "class_pet";
    private static bool UsesHumanoidAvatar(WorldActor a)=>!UsesCreatureSprite(a)&&a.Kind is "npc" or "player" or "assistant";
    internal bool DrawActorVisual(DrawingContext dc,WorldActor? actor,Point q)
    {
        if(actor!=null&&UsesCreatureSprite(actor)){
            bool drawn=creatures.Draw(dc,actor,q);
            if(!drawn&&actor.Kind=="creature")dc.DrawEllipse(Brushes.IndianRed,new Pen(Brushes.Black,1),q,6,6);
            return drawn;
        }
        if(actor!=null&&!UsesHumanoidAvatar(actor))return false;
        if(!frames.TryGetValue(actor==null?avatarKey:ActorKey(actor),out var frame))return false;
        bool flip=actor==null?facingRight:actor.FacingRight;
        if(flip)dc.PushTransform(new ScaleTransform(-1,1,q.X,q.Y));
        dc.DrawImage(frame,new Rect(q.X-80,q.Y-144*.82,160,144));
        if(flip)dc.Pop();
        return true;
    }
    string ActorKey(WorldActor actor)=>avatarKey+":"+actor.Kind+":"+(actor.Id.Length>0?actor.Id:actor.Name);
    string Idle => ((long)(DateTime.UtcNow-DateTime.UnixEpoch).TotalSeconds/6)%2==0?"Idle":"Idle2";
    internal async Task PrimeAsync()
    {
        UpdatePresentedActors();await RequestAvatar(avatarKey,Appearance,"Idle",facingRight,false);
        if(Preview){foreach(var actor in presentedActors.Where(UsesHumanoidAvatar).Take(3))await RequestAvatar(ActorKey(actor),actor.Appearance??new System.Text.Json.Nodes.JsonObject(),"Idle",false,true);foreach(var actor in presentedActors.Where(UsesCreatureSprite).Take(6))await creatures.PrimeAsync(actor.IsBramble?"pet.titan":actor.VisualAssetKey);}
    }
    void RefreshAvatars()
    {
        if(disposed)return;
        if(Environment.TickCount64>nextSkyRefresh){nextSkyRefresh=Environment.TickCount64+1000;InvalidateVisual();}
        if(VillageNpcs?.HasRoutes!=true)UpdatePresentedActors(); if(DateTime.UtcNow>=terrain.RetryAt){groundDrawing=null;InvalidateVisual();} if(DateTime.UtcNow<nextRetry)return;
        _=RequestAvatar(avatarKey,Appearance,MagicUntil>Environment.TickCount64?"Attack_Magic":DateTime.UtcNow-lastMoved<TimeSpan.FromMilliseconds(100)?"Run":Idle,false,false);
        // Give visible moving players their own cadence. A village full of NPCs
        // should never starve the remote walk cycle. Bound the shared renderer queue.
        var now=Environment.TickCount64;
        foreach(var actor in presentedActors.Where(a=>(a.Kind is "player" or "assistant")&&a.Moving)
            .OrderBy(a=>frameTimes.GetValueOrDefault(ActorKey(a)))){
            if(pending.Count>=4)break;
            string key=ActorKey(actor);
            var point=ActorScreenPoint(actor);
            if(point.X< -100||point.X>ActualWidth+100||point.Y< -100||point.Y>ActualHeight+150||pending.Contains(key)||now<actorRetryAt.GetValueOrDefault(key)||now-frameTimes.GetValueOrDefault(key)<42)continue;
            _=RequestAvatar(key,actor.Appearance??new System.Text.Json.Nodes.JsonObject(),actor.Running?"Run":"Walk",false,true);
        }
        _=RefreshAmbientAvatarAsync(now);
    }
    // Match Android's selected/moving/nearby priority. Serve first poses and
    // overdue residents in order, sending only one job at a time to Spine.
    // The local player and moving visitors can still get in between jobs.
    private static int PoseInterval(WorldActor actor,bool selected,int index)
    {
        if(actor.Moving||selected)return 33;
        if(actor.Kind=="npc")return index<MaxContinuousHumanoidAnimations?50:75;
        return index<MaxContinuousHumanoidAnimations?350:1800;
    }
    internal async Task<bool> RefreshAmbientAvatarAsync(long now)
    {
        if(disposed||ambientBatchActive||pending.Count>=4)return false;
        var center=MapFocus();
        var visible=presentedActors.Where(UsesHumanoidAvatar).Where(a=>!pending.Contains(ActorKey(a)))
            .Select(a=>(Actor:a,Point:Project(DrawPosition(a),center),Key:ActorKey(a),Selected:selected is {} s&&s.kind==a.Kind&&s.id==a.Id))
            .Where(a=>a.Point.X>-100&&a.Point.X<ActualWidth+100&&a.Point.Y>-150&&a.Point.Y<ActualHeight+150)
            .OrderByDescending(a=>a.Selected).ThenByDescending(a=>a.Actor.Moving)
            .ThenBy(a=>(a.Point-new Point(ActualWidth/2,ActualHeight/2)).LengthSquared).ThenBy(a=>a.Key,StringComparer.Ordinal).ToArray();
        if(visible.Length==0)return false;
        var due=visible.Select((a,i)=>(a.Actor,a.Key,Due:frameTimes.TryGetValue(a.Key,out var last)
                ? last+PoseInterval(a.Actor,a.Selected,i) : long.MinValue))
            .Where(a=>a.Due<=now&&now>=actorRetryAt.GetValueOrDefault(a.Key))
            .OrderBy(a=>a.Due).Take(AmbientBatchLimit).ToArray();
        if(frames.Count>64){
            var retain=visible.Select(a=>a.Key).Append(avatarKey).ToHashSet();
            foreach(var key in frames.Keys.Where(k=>!retain.Contains(k)&&now-frameTimes.GetValueOrDefault(k)>20000).ToArray()){frames.Remove(key);frameTimes.Remove(key);actorRetryAt.Remove(key);}
        }
        if(due.Length==0)return false;
        ambientBatchActive=true;
        bool rendered=false;
        try{
            foreach(var (actor,key,_) in due){
                if(disposed||pending.Count>=4)break;
                if(pending.Contains(key))continue;
                var pose=actor.Moving?(actor.Running?"Run":"Walk"):actor.Kind=="assistant"?FollowerPlacement.Idle(actor.Id,now):Idle;
                await RequestAvatar(key,actor.Appearance??new System.Text.Json.Nodes.JsonObject(),pose,false,true,now);
                rendered|=frames.ContainsKey(key);
            }
            return rendered;
        }finally{ambientBatchActive=false;}
    }
    internal BitmapSource? ActorFrame(WorldActor actor)=>frames.GetValueOrDefault(ActorKey(actor));
    async Task RequestAvatar(string key,System.Text.Json.Nodes.JsonNode appearance,string anim,bool facing,bool npc,long? tick=null)
    {
        if(disposed||!pending.Add(key))return;
        try{var frame=await SpineAvatar.FrameAsync(key,appearance,anim,false,160,144,npc:npc);if(disposed)return;if(frame!=null){frames[key]=frame;frameTimes[key]=tick??Environment.TickCount64;actorRetryAt.Remove(key);InvalidateVisual();}else{if(npc)actorRetryAt[key]=Environment.TickCount64+4000;else nextRetry=DateTime.UtcNow.AddSeconds(4);InvalidateVisual();}}
        finally{pending.Remove(key);}
    }
    void UpdatePresentedActors()=>RefreshActorPositions(Environment.TickCount64);
    internal void RefreshActorPositions(long now)
    {
        bool hadActors=presentedActors.Count>0||deaths.Count>0;
        foreach(var (id,death) in deaths)if(death.Expired(now))deaths.Remove(id);
        var remote=Nearby?.Actors(Position,now)??[];
        var pairs=(Nearby?.Pets(Position,now)??Enumerable.Empty<(WorldActor owner,PetVisual pet)>()).ToList();
        var local=new WorldActor(Nameplate,DisplayPosition,"player",localActorId,FacingRight:facingRight,Moving:IsWalking,Ghost:Spectral);
        if(ActiveCompanion!=null)pairs.Add((local,ActiveCompanion));
        if(!Spectral&&ActiveClassPet!=null)pairs.Add((local,ActiveClassPet));
        var privateNpcs=VillageNpcs?.Actors(routeEpoch+routeClock.ElapsedMilliseconds)??[];
        // DungeonController.creaturesForMap keeps an empty dungeon separate
        // from the outdoor roster even while progression is loading.
        var outdoor=InVillagePhase?Enumerable.Empty<WorldActor>():ProjectedRoster(now).Where(a=>
            (!dungeonZoom||a.Kind!="creature")&&!privateNpcs.Any(v=>v.Id==a.Id));
        var pets=followers.Sample(pairs,Zoom,now).Select(p=>PresentPet(p,p.Id==localActorId+":"+ActiveClassPet?.Id)).ToArray();
        presentedActors=outdoor.Concat(dungeonZoom?dungeonActors:[]).Concat(privateNpcs).Concat(!dungeonZoom&&!Spectral&&VillageNpcs?.Dummy is {} dummy&&dummy.Id==Village?.Id?new[]{dummy}:Array.Empty<WorldActor>()).Concat(Keepers).Concat(remote).Concat(AssistantActors(local,remote,pets,now)).Concat(pets).ToArray();
        // Independent of local input, network sends and the Spine renderer. Also
        // clear the last actor on disappearance, even on a completely empty map.
        if(hadActors||presentedActors.Count>0||bubbles.Count>0||FieldEvents.Length>0)InvalidateVisual();
    }
    void DrawHomeMarkers(DrawingContext dc,Point focus,double w,double h,Rect? homeBadge)
    {
        homeTargets.Clear();
        var visitors=InVillagePhase?Array.Empty<HomeMarker>():VisitableHomes;
        var homes=HomeAnchor is {} anchor?visitors.Append(new HomeMarker("own","Home",anchor,true)):visitors;
        var icon=catalog.Art("hud_gui_home");
        foreach(var marker in homes)
        {
            var p=Project(marker.Point,focus);
            double width=marker.Own?56:120,height=marker.Own?74:76;
            var rect=marker.Own&&homeBadge is {} badge?badge:new Rect(p.X-width/2,p.Y-height*.88,width,height);
            if(!rect.IntersectsWith(new Rect(0,0,w,h)))continue;
            homeTargets.Add((rect,marker));
            p.X=rect.X+rect.Width/2;
            var fill=new SolidColorBrush(marker.Own?Color.FromArgb(224,28,24,20):Color.FromArgb(232,34,29,43));var stroke=new SolidColorBrush(marker.Own?Color.FromRgb(224,171,79):Color.FromRgb(160,132,224));
            dc.DrawRoundedRectangle(fill,new Pen(stroke,2),rect,12,12);
            if(icon!=null){double size=marker.Own?46:40;dc.DrawImage(icon,new Rect(p.X-size/2,rect.Top+4,size,size));}
            var label=marker.Own?"Home":marker.Name+(marker.Full?" · Full":" · Home");
            var f=new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),marker.Own?11:10,Brushes.White,1){MaxTextWidth=width-10,MaxLineCount=2,Trimming=TextTrimming.CharacterEllipsis};
            dc.DrawText(f,new Point(p.X-f.Width/2,rect.Bottom-f.Height-5));
        }
    }
    internal void DrawQuestIndicator(DrawingContext dc,string state,Point foot)
    {
        BitmapSource? icon=state switch
        {
            "quest" or "quest_active"=>catalog.Art("hud_gui_objective"),
            "quest_complete"=>catalog.Art("hud_gui_quest_complete"),_=>null
        };
        if(icon==null)return;
        if(state=="quest_active"){
            if(activeQuestIcon==null){
                var converted=new FormatConvertedBitmap(icon,PixelFormats.Bgra32,null,0);
                var pixels=new byte[converted.PixelWidth*converted.PixelHeight*4];
                converted.CopyPixels(pixels,converted.PixelWidth*4,0);
                for(int i=0;i<pixels.Length;i+=4){byte gray=(byte)(pixels[i]*.0722+pixels[i+1]*.7152+pixels[i+2]*.2126);pixels[i]=pixels[i+1]=pixels[i+2]=gray;}
                activeQuestIcon=BitmapSource.Create(converted.PixelWidth,converted.PixelHeight,96,96,PixelFormats.Bgra32,null,pixels,converted.PixelWidth*4);activeQuestIcon.Freeze();
            }icon=activeQuestIcon;dc.PushOpacity(235d/255);
        }
        dc.DrawImage(icon,new Rect(foot.X-14,foot.Y-110,28,28));if(state=="quest_active")dc.Pop();
    }
    FormattedText PlayerLabel(string name)=>new FormattedText(name,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Roboto, Arial"),10,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=146,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
    internal double PlateExtra(string id)=>Plates?.Visible(id)!=false && Plates?.Get(id).Title.Length>0?12:0;
    internal Rect PlayerPlateBounds(string name,Point foot,string id){
        var details=Plates?.Get(id)??PlateInfo.Empty;
        var width=Math.Max(PlayerLabel(details.Caption(name)).Width,TitleLine(details.Title)?.Width??0)+14;
        double lift=details.Title.Length>0?12:0;
        return new Rect(foot.X-width/2,foot.Y-144*.82+54-lift,width,22+lift);
    }
    FormattedText? TitleLine(string title){
        if(title.Length==0)return null;
        var line=PlayerLabel(title);
        line.SetFontSize(9.25);
        line.SetForegroundBrush(new SolidColorBrush(Color.FromRgb(232,205,145)));
        return line;
    }
    internal void NameplateText(DrawingContext dc,string name,double x,double y,string? player=null,bool below=false)
    {
        if(string.IsNullOrWhiteSpace(name))return;
        if(Plates?.Visible(player)==false){
            if(SpeakerFor?.Invoke("") is {} voice)DrawVoiceIcon(dc,new Point(x,y+11),voice);
            return;
        }
        var details=Plates?.Get(player)??PlateInfo.Empty;
        var caption=details.Caption(name);
        var f=PlayerLabel(caption);
        if(caption.Length>name.Length)f.SetForegroundBrush(new SolidColorBrush(Color.FromRgb(255,207,100)),name.Length,caption.Length-name.Length);
        var title=TitleLine(details.Title);
        var width=Math.Max(f.Width,title?.Width??0);
        double extra=title==null?0:12;
        if(!below)y-=extra;
        var r=new Rect(x-width/2-7,y,width+14,22+extra);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(205,24,35,29)),new Pen(new SolidColorBrush(Color.FromArgb(210,188,216,176)),1),r,9,9);
        dc.DrawText(f,new Point(x-f.Width/2,y+(22-f.Height)/2-(title==null?0:1)));
        if(title!=null)dc.DrawText(title,new Point(x-title.Width/2,y+23-title.Height/2));
        if(player!=null&&SpeakerFor?.Invoke(player) is {} speaker)DrawVoiceIcon(dc,new Point(r.Right+14,y+r.Height/2),speaker);
    }
    static readonly Geometry SpeakerCone=Geometry.Parse("M6,11.5 L9.5,11.5 14,7.8 14,20.2 9.5,16.5 6,16.5 Z");
    static readonly Geometry SpeakerWaves=Geometry.Parse("M17.36,10.93 A4.25,4.5 0 0 1 17.36,17.07 M19.73,8.34 A7.75,8 0 0 1 19.73,19.66");
    internal static void DrawVoiceIcon(DrawingContext dc,Point center,Speaker state){
        if(state==Speaker.Hidden)return;
        bool waves=state==Speaker.Talking;
        var ink=new SolidColorBrush(state switch{
            Speaker.Muted=>Color.FromRgb(255,109,109),Speaker.Deafened=>Color.FromRgb(170,180,190),
            Speaker.Talking=>Color.FromRgb(89,255,171),_=>Color.FromRgb(255,204,95)});
        dc.PushTransform(new TranslateTransform(center.X-11,center.Y-11));
        dc.PushTransform(new ScaleTransform(22d/28,22d/28));
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(10,23,30)),null,new Point(14,14),13.7,13.7);
        dc.DrawEllipse(null,new Pen(ink,1.8),new Point(14,14),11.9,11.9);
        if(!waves)dc.PushTransform(new TranslateTransform(3.8,0));
        dc.DrawGeometry(waves?Brushes.White:ink,null,SpeakerCone);
        if(state is Speaker.Muted or Speaker.Deafened)dc.DrawLine(new Pen(ink,2),new Point(3.5,21),new Point(17,7));
        if(waves&&Environment.TickCount64/250%2==0)ink=new SolidColorBrush(Color.FromArgb(155,89,255,171));
        if(waves)dc.DrawGeometry(null,new Pen(ink,2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},SpeakerWaves);
        else dc.Pop();
        dc.Pop();dc.Pop();
    }
    internal void DrawNpcNameplate(DrawingContext dc,WorldActor actor,Point foot)
    {
        if(string.IsNullOrWhiteSpace(actor.Name))return;
        var plate=NpcNameplate(actor,foot);var r=plate.Bounds;
        bool active=selected is {} s&&s.kind==actor.Kind&&s.id.Equals(actor.Id,StringComparison.OrdinalIgnoreCase);
        var fill=actor.IsBramble?(active?Color.FromArgb(238,58,51,24):Color.FromArgb(218,27,46,25)):(active?Color.FromArgb(228,52,62,24):Color.FromArgb(210,25,48,30));
        var stroke=actor.IsBramble?(active?Color.FromRgb(255,226,111):Color.FromRgb(176,215,137)):(active?Color.FromRgb(209,238,133):Color.FromArgb(220,167,214,141));
        var path=r;double inset=active?1:.5;path.Inflate(-inset,-inset);
        dc.DrawRoundedRectangle(new SolidColorBrush(fill),new Pen(new SolidColorBrush(stroke),active?2:1),path,9,9);
        double total=plate.Primary.Height+(plate.Secondary?.Height??0),y=r.Top+(r.Height-total)/2;
        dc.PushClip(new RectangleGeometry(new Rect(r.X+6,r.Y+2,r.Width-12,r.Height-4)));
        dc.DrawText(plate.Primary,new Point(foot.X-plate.Primary.Width/2,y));
        if(plate.Secondary is {} role)dc.DrawText(role,new Point(foot.X-role.Width/2,y+plate.Primary.Height));
        dc.Pop();
    }
    private void Text(DrawingContext dc, string text, double x, double y, double size, Brush color)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var f = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var rect = new Rect(x - f.Width / 2 - 5, y - 2, f.Width + 10, f.Height + 4);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(175, 19, 22, 18)), null, rect, 4, 4);
        dc.DrawText(f, new Point(x - f.Width / 2, y));
    }
    public void Dispose() { disposed = true; animationTimer.Stop(); terrain.Dispose(); creatures.Dispose(); }
}






