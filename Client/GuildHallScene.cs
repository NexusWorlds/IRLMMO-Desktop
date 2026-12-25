using System.Globalization;
using IRLMMO.Placement;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class IndoorScene
{
    internal const string GuildPlan="guild.castle.v1";
    internal readonly string Zone,Name,Asset;
    internal readonly double Camera;
    internal readonly bool Hall;
    internal readonly Point Spawn;
    internal readonly Door[] Doors=[];
    internal readonly List<Furnishing> Furniture=[];
    static readonly JsonNode homeArt=JsonNode.Parse(ClientData.Text("HomeArt.json"))!;
    internal static JsonNode? ServiceArt(string key)=>homeArt.At(key);
    internal static string GuildAsset(string zone)=>zone switch{
        "front_yard"=>"guild_hall_courtyard_v1","interior"=>"guild_hall_great_hall_v1",
        "gallery" or "sun" or "moon" or "commons" or "treasury"=>"guild_hall_"+zone+"_v1",
        _=>throw new InvalidOperationException("Unsupported Guild Hall floor.")
    };
    internal sealed record Door(string Key,string Target,Point Anchor,int Radius,bool Exit){
        internal bool Near(Point p)=>(Anchor-p).Length<=Radius;
        internal static Door Parse(JsonNode n){
            var target=n.Str("targetZoneKey");bool exit=n.Str("transitionKind")=="exit_home";
            Require(n.Str("transitionKey")!=""&&n.Int("interactionRadiusCm")>0&&(exit||target!=""));
            if(!exit)_=GuildAsset(target);
            return new(n.Str("transitionKey"),target,new(n.Int("anchorXCm"),n.Int("anchorYCm")),n.Int("interactionRadiusCm"),exit);
        }
    }
    internal Door? Nearest(Point p)=>Doors.Where(x=>x.Near(p)).MinBy(x=>(p-x.Anchor).LengthSquared);
    internal sealed record Furnishing(string Id,string Name,string Asset,Point Anchor,double Width,double Height,double Angle,Rect Bounds){
        internal Adjustment Shift=new();
        internal PositionRules Rules=new();
        internal int Order=>Shift.Attached?5:Rules.Order;
        internal bool Obstructs(Point p)=>!Bounds.IsEmpty&&(p-new Point(Math.Clamp(p.X,Bounds.Left,Bounds.Right),Math.Clamp(p.Y,Bounds.Top,Bounds.Bottom))).LengthSquared<900;
    }
    internal void Furnish(JsonNode? snapshot){
        Furniture.Clear();
        var items=snapshot.Rows("furnishings").ToDictionary(n=>n.Str("furnishingId"));
        foreach(var row in snapshot.Rows("placements")){
            if(!row.Bool("isMaterialized")||row.Str("placementState")!="active"||row.Str("zoneKey")!=Zone||row.Str("floorId")!=Floor||
               !items.TryGetValue(row.Str("furnishingId"),out var item))continue;
            var key=item.Str("itemDefinitionId");var art=DecorArt(item);
            var p=IndoorMovement.Position(row);
            double angle=row.Int("rotationDegrees"),r=angle*Math.PI/180,c=Math.Abs(Math.Cos(r)),s=Math.Abs(Math.Sin(r));
            double w=item.Int("footprintWidthCm"),h=item.Int("footprintDepthCm"),x=(c*w+s*h)/2,y=(s*w+c*h)/2;
            var bounds=row.Str("layerType")=="furniture"?new Rect(new Point(Math.Floor(p.X-x),Math.Floor(p.Y-y)),new Point(Math.Ceiling(p.X+x),Math.Ceiling(p.Y+y))):Rect.Empty;
            bool vault=Hall&&(item.Str("fixtureKind")=="shared_storage_chest"||key=="item.home.fixture.shared_storage_chest");
            Furniture.Add(new(row.Str("furnishingId"),item.Str("displayName"),vault?"guild_hall_vault_v1":art.Str("key"),p,
                vault?205:art.Num("width",w),vault?205:art.Num("depth",h),angle,bounds){Shift=Adjustment.Read(row),Rules=Settings(item)});
        }
    }
}

internal sealed partial class IndoorView
{
    internal bool Hall=>Local.Hall;
    internal bool Cottage=>Local.Cottage;
    internal bool Tavern=>Local.PlanKey==IndoorScene.Plan;
    internal bool Owner=>Cottage&&Local.Role=="owner";
    internal bool HallManager;
    internal long AccessDue;
    internal bool CanDecorate=>Owner||Hall&&HallManager;
    internal string Place=>Scene?.Dungeon?.Name??(Cottage?(Owner?"Home":"Visiting"):(Hall?"Guild Hall":"Tavern"));
    internal Dictionary<string,IndoorScene> Rooms=new();
    internal JsonNode? Roster,Furnishings,Services;
    internal Action<IndoorScene.Door>? UseDoor;
    internal Action<JsonNode>? UseService;
    internal Action<string>? Notice;
    readonly List<(Rect Rect,JsonNode Service)> serviceTargets=[];
    readonly List<(Point At,IndoorScene.Door Door)> doorTargets=[];
    internal int NearbyRings {get;private set;}
    void RoomText(DrawingContext dc,string value,double x,double baseline,double size,Brush ink){
        var line=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(line,new Point(x-line.Width/2,baseline-line.Baseline));
    }
    internal string DoorLabel(IndoorScene.Door? door)=>Cottage?door?.Key switch{"front_gate"=>Owner?"Exit Home":"Leave Visit","house_door"=>"Enter House","interior_exit_door"=>"Go to Yard",_=>"Walk to Door or Gate"}:door==null?"Find stairs or door":door.Exit?(Cottage?"Leave Home":"Leave Guild Hall"):Rooms.GetValueOrDefault(door.Target)?.Name??door.Key.Replace('_',' ');
    internal void LoadRooms(JsonNode source){
        var rooms=source.Rows("zones").Where(n=>n.Str("floorPlanDefinitionKey")==Local.PlanKey)
            .Select(n=>new IndoorScene(n)).ToDictionary(z=>z.Zone);
        if(!rooms.ContainsKey(Local.Zone)||rooms.Values.Any(z=>z.Doors.Any(d=>!d.Exit&&!rooms.ContainsKey(d.Target))))
            throw new InvalidOperationException("Missing room definition.");
        Rooms=rooms;Activate();
    }
    internal void Activate(){
        Scene=Rooms[Local.Zone];Ready=true;guests.Clear();doorTargets.Clear();serviceTargets.Clear();
        if(!Tavern)Scene.Furnish(Furnishings);
        if(Roster!=null)Occupants(Roster);
        InvalidateVisual();
    }
    // TestDungeonIndoorController.directTarget checks circular object areas first.
    // The NPC priority point is 31 dp above its foot, as in AuthoredDungeonActors.npcAt.
    internal static JsonNode? DungeonHit(Point point,IEnumerable<(Rect Area,JsonNode Spawn)> targets){
        JsonNode? best=null;
        int priority=0;
        double nearest=double.PositiveInfinity;
        foreach(var (area,spawn) in targets){
            if(!area.Contains(point))continue;
            int kind=spawn.Int("kind");
            bool marker=kind is 3 or 5 or (>=9 and <=11);
            int rank=spawn.Str("id").StartsWith("@gift:",StringComparison.Ordinal)?4:marker?3:kind==1?2:1;
            if(rank<priority)continue;
            var center=new Point(area.X+area.Width/2,kind==1?area.Bottom-36:area.Y+area.Height/2);
            double distance=(point-center).LengthSquared;
            if(marker&&distance>area.Width*area.Width/4)continue;
            if(rank==priority&&distance>=nearest)continue;
            best=spawn;priority=rank;nearest=distance;
        }
        return best;
    }
    internal void RoomClick(Point p){
        if(Hall&&Local.Zone=="front_yard"&&!Editing&&StarBox.Contains(p)){StarOpen?.Invoke();return;}
        if(Scene?.Dungeon is {Expanded:false}){
            var logical=Scene.FromDisplay(p);
            if(DungeonHit(logical,dungeonTargets) is {} target){SelectDungeon?.Invoke(target);return;}
        }
        if(PetPoint is {} pet&&(p-pet).Length<=27&&labels.PetClicked!=null){labels.PetClicked();return;}
        if(!Ready||Scene==null||Scene.Dungeon!=null)return;
        // An empty hit list is normal for staff, furnishings and the room floor.
        IndoorScene.Door? door=null;
        double best=38*38;
        foreach(var hit in doorTargets){
            double distance=(hit.At-p).LengthSquared;
            if(distance>best)continue;
            door=hit.Door;best=distance;
        }
        if(door!=null){UseDoor?.Invoke(door);return;}
        foreach(var (rect,service) in serviceTargets.OrderBy(t=>(p-new Point(t.Rect.X+t.Rect.Width/2,t.Rect.Y+t.Rect.Height/2)).LengthSquared)){
            if(!rect.Contains(p))continue;
            if(!CanReach(service)){Notice?.Invoke("Move closer to "+service.Str("displayName","the fixture")+".");return;}
            UseService?.Invoke(service);return;
        }
        if(Tavern)TavernClick(p);
    }
    internal bool CanReach(JsonNode s)=>Ready&&s.Str("zoneKey")==Local.Zone&&s.Str("floorId")==Local.Floor&&s.Bool("isMaterialized")&&s.At("positionXCm")!=null&&s.At("positionYCm")!=null&&
        (IndoorMovement.Position(s)-Local.Location).Length<=s.Int("interactionRadiusCm");
    internal static double DoorLabelTop(Point door,Point player){
        // The player plate begins 64 dp above the feet. Keep the 22 dp door
        // caption above it when approaching a stair, without moving the ring.
        double top=door.Y-51;
        if(Math.Abs(door.X-player.X)<160 && top+22>player.Y-68 && top<player.Y+6)
            return Math.Max(0,player.Y-90);
        return top;
    }
    void DrawHall(DrawingContext dc,IndoorScene room,Func<Point,Point> project,double scale,IndoorScene.Projection camera){
        serviceTargets.Clear();doorTargets.Clear();
        NearbyRings=0;
        var services=Services.Rows("services").Where(n=>n.At("positionXCm")!=null&&n.At("positionYCm")!=null&&n.Bool("isMaterialized")&&n.Str("floorId")==Local.Floor&&n.Str("zoneKey")==Local.Zone).ToList();
        int draftOrder=Draft?.Shift.Attached==true?5:Draft?.Rules.Order??6;
        bool drawDraft=Editing&&Draft!=null;
        foreach(var item in room.Furniture.OrderBy(x=>x.Order)){
            if(drawDraft&&draftOrder<item.Order){DrawDecoration(dc,room,camera);drawDraft=false;}
            if(item.Id==Draft?.Item.Str("furnishingId"))continue;
            var p=project(room.Positioned(item.Anchor,item.Shift,Draft));
            var rect=new Rect(p.X-item.Width*scale/2,p.Y-item.Height*scale/2,item.Width*scale,item.Height*scale);
            if(!FurnitureArt.Draw(dc,item.Asset,p,scale,item.Angle,FurnitureArt.Wall(room.Asset,FurnitureArt.Find(item.Asset),item.Anchor,item.Angle))){
                dc.PushTransform(new RotateTransform(-item.Angle,p.X,p.Y));
                if(catalog.Art(item.Asset) is {} art)dc.DrawImage(art,rect);
                dc.Pop();
            }
            if(services.Find(n=>n.Str("furnishingId")==item.Id) is {} service)serviceTargets.Add((rect,service));
        }
        if(drawDraft)DrawDecoration(dc,room,camera);
        if(Hall && Local.Zone=="front_yard" && !Editing)DrawStar(dc,project,scale);
        foreach(var service in services){
            var p=project(IndoorMovement.Position(service));
            if(Cottage&&service.Str("furnishingId")==""&&catalog.Art(service.Str("assetKey")) is {} art){
                var entry=IndoorScene.ServiceArt(service.Str("assetKey"));
                var size=new Size(entry.Num("width",185),entry.Num("depth",135));
                var r=new Rect(p.X-size.Width*scale/2,p.Y-size.Height*scale/2,size.Width*scale,size.Height*scale);
                dc.PushTransform(new RotateTransform(-service.Num("rotationDegrees"),p.X,p.Y));dc.DrawImage(art,r);dc.Pop();
                serviceTargets.Add((r,service));
            }
            serviceTargets.Add((new Rect(p.X-30,p.Y-30,60,60),service));
            if(CanReach(service)){
                NearbyRings++;
                dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromArgb(225,111,214,139)),3),p,31,31);
                RoomText(dc,service.Str("displayName"),p.X,p.Y-36,11,new SolidColorBrush(Color.FromRgb(240,232,208)));
            }
        }
        if(Editing)return;
        foreach(var d in room.Doors){
            var p=project(d.Anchor);doorTargets.Add((p,d));
            bool near=d.Near(Local.Location);
            var ink=new SolidColorBrush(near?Color.FromArgb(235,102,210,124):Color.FromArgb(160,235,209,145));
            dc.DrawEllipse(null,new Pen(ink,near?4:2),p,near?25:19,near?25:19);
            if(near)labels.NameplateText(dc,DoorLabel(d),p.X,DoorLabelTop(p,project(Local.DisplayLocation)));
        }
    }
}
