using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// The Windows port uses an xxhdpi phone as its reference for Android
// measurements expressed in physical pixels rather than dp.
internal static class AndroidDisplay
{
    internal const double ReferencePixelsPerDp=3;
}

// These are centimetres in the home server's Y-up coordinate system.
// Rect.Top is minY in room space. Only the renderer flips the Y axis.
internal sealed partial class IndoorScene
{
    internal const string Plan="public.tavern.v1",Shell="tavern_hall_v1";
    internal const double Scale=.18;
    // HomeSceneView uses physical pixels for homes and halls. The Tavern
    // supplies dp directly. Normalize once to match our dp-sized player frame.
    internal static double LogicalScale(string plan,double pixelsPerCm){
        return plan==Plan?Scale:pixelsPerCm/AndroidDisplay.ReferencePixelsPerDp;
    }
    internal readonly record struct Projection(Point Center,double Scale,double Width,double Height){
        internal Point Screen(Point p)=>new(Width/2+(p.X-Center.X)*Scale,Height/2+(Center.Y-p.Y)*Scale);
    }
    internal const double DungeonZoom = 1.2;
    // Only the label is counter-scaled. Its head anchor stays in world space.
    internal static System.Windows.Media.ScaleTransform LabelTransform(double zoom,double x,double bottom)=>
        new(1/zoom,1/zoom,x,bottom);
    internal double WorldZoom => Dungeon == null ? 1 : DungeonZoom;
    internal Projection WorldCamera(Point player,double w,double h){
        var camera=CameraAt(player,w/WorldZoom,h/WorldZoom);
        if(Dungeon?.StoryGoal==null||h<=0)return camera;
        // The guide sits above the tablet action bar. Keep the player and rear
        // followers above both at the entrance, using the same projection for taps.
        double foot=camera.Screen(player).Y*WorldZoom;
        double visible=Math.Clamp(foot,Math.Min(108,h*.46),h-Math.Min(248,h*.46));
        return camera with {Center=camera.Center+new Vector(0,(visible-foot)/(camera.Scale*WorldZoom))};
    }
    internal Point ToDisplay(Point p)=>new(p.X*WorldZoom,p.Y*WorldZoom);
    internal Point FromDisplay(Point p)=>new(p.X/WorldZoom,p.Y/WorldZoom);
    internal Projection CameraAt(Point player,double width,double height)=>ProjectRoom(Art,Camera,player,width,height);
    internal static Projection ProjectRoom(Rect art,double scale,Point player,double width,double height){
        // HomeSceneView.clampCamera centers each short axis independently.
        static double Center(double value,double min,double span,double extent)=>
            span<=extent?min+span/2:Math.Clamp(value,min+extent/2,min+span-extent/2);
        return new(new(Center(player.X,art.X,art.Width,width/scale),
            Center(player.Y,art.Y,art.Height,height/scale)),scale,width,height);
    }
    internal sealed record Fixture(string Key,Rect Bounds,bool Blocks,int Rise){
        internal Rect Fitted(int w,int h){
            double s=Math.Min(Bounds.Width/w,(Bounds.Height+Rise)/h);
            var width=Math.Round(w*s,MidpointRounding.AwayFromZero);
            return new(Bounds.X+Math.Floor((Bounds.Width-width)/2),Bounds.Y,width,Math.Round(h*s,MidpointRounding.AwayFromZero));
        }
    }
    internal readonly Rect Art;
    internal readonly List<Fixture> Fixtures=[];
    readonly Rect[] regions;
    static void Require(bool condition){if(!condition)throw new InvalidOperationException("Unsupported room layout. Update the game.");}
    static Rect Bounds(JsonNode? n){
        int x=n.Int("minX"),y=n.Int("minY"),u=n.Int("maxX"),v=n.Int("maxY");
        Require(x<u&&y<v);return new(x,y,(double)u-x,(double)v-y);
    }
    internal IndoorScene(JsonNode definition){
        Zone=definition.Str("zoneKey");Hall=definition.Str("floorPlanDefinitionKey")==GuildPlan;
        var plan=definition.Str("floorPlanDefinitionKey");
        Floor=FloorFor(plan,Zone);
        if(IsCottage(plan)){
            Name=definition.Str("displayName",Zone=="front_yard"?"Front Yard":"Interior");
            Asset=CottageAsset(plan,Zone);
            Camera=LogicalScale(plan,definition.Num("cameraPixelsPerCm"));
            (Art,regions,Spawn)=CottageGeometry(plan,definition);
            Doors=definition.Rows("transitions").Select(Door.Parse).ToArray();
            Require(Doors.Any(d=>d.Target==(Zone=="front_yard"?"interior":"front_yard"))&&
                (Zone!="front_yard"||Doors.Any(d=>d.Exit)));
            return;
        }
        Name=definition.Str("displayName",Hall?Zone:"Tavern");
        Asset=Hall?GuildAsset(Zone):Shell;
        Camera=LogicalScale(definition.Str("floorPlanDefinitionKey"),definition.Num("cameraPixelsPerCm"));
        Require((Hall||definition.Str("floorPlanDefinitionKey")==Plan&&Zone=="interior")&&definition.Str("assetKey")==Asset&&
            definition.Int("definitionVersion")==1&&definition.Int("artWidthPixels")==1448&&definition.Int("artHeightPixels")==1086&&
            definition.Num("cameraPixelsPerCm")>0&&definition.Rows("transitions").Any());
        var source=JsonNode.Parse(definition.Str("geometryJson"));
        var floor=source.At("floor");
        Art=Bounds(source.At("artBounds"));var walkable=Bounds(floor.At("walkableBounds"));
        regions=floor.Rows("walkableRegions").Select(Bounds).ToArray();
        Require(floor.Str("floorId")==Zone&&floor.Str("roomId")==Zone&&regions.Length>0&&regions.All(walkable.Contains)&&Art.Contains(walkable));
        Spawn=new(floor.Int("ownerSpawnXCm"),floor.Int("ownerSpawnYCm"));
        if(Hall){
            Require(definition.Str("environment")==(Zone=="front_yard"?"outdoor":"indoor"));
            Doors=definition.Rows("transitions").Select(Door.Parse).ToArray();
            return;
        }
        Require(source.At("fixtures") is JsonArray);
        var blocking=new List<Fixture>();
        foreach(var item in source.Rows("fixtures")){
            var b=Bounds(item.At("bounds"));Require(walkable.Contains(b));
            var x=Math.Truncate(b.X+b.Width/2);var y=Math.Truncate(b.Y+b.Height/2);
            string key=item.Str("assetKey");
            (string art,int rise)=key switch{
                "tavern_bar_v1"=>(key,270),
                "tavern_table_v1"=>(x>0)!=(y is >=-500 and <=-50)?("tavern_trestle_table_v1",20):(key,65),
                "tavern_stool_v1"=>(y>900||(x<0)==(y<0)?key:"tavern_wood_stool_v1",28),
                "tavern_hearth_v1"=>(key,275),
                "tavern_rug_v1" or "tavern_planter_v1" or "tavern_casks_v1"=>(key,0),
                _=>throw new InvalidOperationException("Unsupported Tavern fixture.")
            };
            bool blocks=item.Bool("blocksMovement");
            (blocks?blocking:Fixtures).Add(new(art,b,blocks,rise));
        }
        Fixtures.Add(new("tavern_back_bar_v1",new(-190,1705,820,475),false,0));
        Fixtures.AddRange(blocking.OrderByDescending(f=>f.Bounds.Y));
    }
    internal bool Allowed(Point p){
        if(Dungeon!=null)return Dungeon.Allowed(p);
        if(!regions.Any(r=>r.Contains(new Rect(p.X-30,p.Y-30,60,60))))return false;
        if(Furniture.Any(f=>f.Obstructs(p)))return false;
        foreach(var f in Fixtures){
            if(!f.Blocks)continue;var r=f.Bounds;
            if((p-new Point(Math.Clamp(p.X,r.Left,r.Right),Math.Clamp(p.Y,r.Top,r.Bottom))).LengthSquared<900)return false;
        }
        return true;
    }
    internal Point Step(Point p,Vector delta){
        if(Allowed(p+delta))return p+delta;
        var x=new Point(p.X+delta.X,p.Y);if(Allowed(x))return x;
        var y=new Point(p.X,p.Y+delta.Y);return Allowed(y)?y:p;
    }
}

internal sealed class IndoorMovement
{
    internal readonly string Id,Character,PlanKey,Role;
    internal bool Cottage=>IndoorScene.IsCottage(PlanKey);
    internal string Floor=>IndoorScene.FloorFor(PlanKey,Zone);
    internal readonly bool Hall;
    internal string Zone {get;private set;}
    internal int Speed=>Zone=="front_yard"?300:450;
    internal Point Location,Server;
    Point? visual;
    double visualSpeed;
    internal Point DisplayLocation=>visual??Location;
    internal bool Animating=>Walking||visual!=null;
    // Keep one short stride in front of the avatar. A small acceleration ramp
    // leaves enough travel to bridge jitter between 100 ms movement commands.
    internal bool AdvanceVisual(double seconds){
        if(visual is not {} from||seconds<=0)return false;
        var delta=Location-from;
        double distance=delta.Length;
        double dt=Math.Min(.05,seconds);
        visualSpeed=Math.Min(Speed,visualSpeed+Speed*dt/.07);
        double step=dt*(visualSpeed+Math.Max(0,distance-Speed*.16)*6);
        if(distance<=step||distance>Speed*.5){
            visual=null;
            if(!Walking)visualSpeed=0;
        }else visual=from+delta*(step/distance);
        return true;
    }
    void SnapVisual(){
        visual=null;visualSpeed=0;
    }
    // The hub can echo the same step through both the RPC and the broadcast.
    // Match late acknowledgements to that step, not to a newer predicted one.
    // Five queued dungeon inputs plus the in-flight post and the last acknowledgement.
    internal const int QueueLimit=5;
    readonly (long Sequence,Point Target)[] predictions=new (long,Point)[QueueLimit+2];

    // Never charge time spent in a dialogue, reconnect or full queue to the next step.
    internal static int Sample(ref long last,long now,bool paused=false){
        var dt=now-last;
        if(paused||dt<0){last=now;return 0;}
        if(dt<100)return 0;
        last=now;
        return dt>250?100:(int)dt;
    }
    internal long Revision,Version,Sequence;
    long acknowledged;
    internal bool Walking,Left;
    internal static Point Position(JsonNode data)=>new(data.Int("positionXCm"),data.Int("positionYCm"));
    internal IndoorMovement(JsonNode instance,bool assigned=false){
        Id=instance.Str("instanceId");Character=instance.Str("characterId");
        PlanKey=instance.Str("activeFloorPlanDefinitionKey");Role=instance.Str("role");
        Hall=PlanKey==IndoorScene.GuildPlan;Zone=instance.Str("zoneKey");
        if(Hall)_=IndoorScene.GuildAsset(Zone);
        if(Id==""||Character==""||Cottage&&Role is not ("owner" or "guest")||!Hall&&!Cottage&&(PlanKey!=(assigned?DungeonMap.Plan:IndoorScene.Plan)||Zone!="interior")||!Accept(instance,true))
            throw new InvalidOperationException("Invalid room session.");
    }
    internal bool Accept(JsonNode data,bool exact=false,bool relocated=false){
        long seq=data.Long("movementSequence"),version=data.Long("stateVersion"),revision=data.Long("zoneRevision");
        if(data.Str("instanceId")!=Id||data.Str("characterId")!=Character||data.Str("zoneKey")!=Zone||data.Str("floorId")!=Floor||
           seq<acknowledged||version<Version||revision<Revision||revision<1||version<1||data.At("positionXCm")==null||data.At("positionYCm")==null)return false;
        bool sameFloor=revision==Revision;
        bool duplicate=seq==acknowledged&&version==Version&&sameFloor&&Position(data)==Server;
        acknowledged=seq;Sequence=Math.Max(Sequence,seq);Revision=revision;Version=version;
        Server=Position(data);var delta=Server-Location;
        bool correction=relocated||data.Bool("corrected");
        if(relocated)Walking=false;
        if(!correction&&duplicate&&(!exact||Walking))return true;
        var sent=predictions[seq%predictions.Length];
        if(sameFloor&&!correction&&seq>0&&sent.Sequence==seq&&(Server-sent.Target).Length<=1){
            if(seq<Sequence)return true;
            // A full room refresh can confirm a step while it is being drawn.
            // Keep its visual progress even when binding the exact centimetres.
            if(exact&&delta.Length<=1){Location=Server;return true;}
        }
        if(exact||correction||delta.Length>Speed*.14){
            Location=Server;SnapVisual();Array.Clear(predictions);
        }else{
            if(delta.Length>1)visual??=Location;
            Location+=delta*.35;
        }
        if(!Walking)Left=data.Int("facingDegrees") is >90 and <270;
        return true;
    }
    internal void Resume(JsonNode snapshot){
        if(!Hall&&!Cottage||snapshot.Str("instanceId")!=Id||snapshot.Str("characterId")!=Character)return;
        var zone=snapshot.Str("zoneKey");if(Hall)_=IndoorScene.GuildAsset(zone);else if(zone is not ("front_yard" or "interior"))return;
        var previous=Zone;Zone=zone;
        if(!Accept(snapshot,true))Zone=previous;
    }
    internal object Transition(IndoorScene.Door door)=>new{instanceId=Id,transitionKey=door.Key,expectedStateVersion=Version,expectedZoneKey=Zone,expectedZoneRevision=Revision};
    internal bool ChangeZone(JsonNode result,IReadOnlyDictionary<string,IndoorScene> rooms){
        string target=result.Str("zoneKey");
        if(!Hall&&!Cottage||result.Str("instanceId")!=Id||result.Str("characterId")!=Character||!rooms.TryGetValue(target,out var destination)||result.Str("floorId")!=destination.Floor||
           result.Long("stateVersion")<Version||result.Long("zoneRevision")<=Revision||
           result.At("positionXCm")==null||result.At("positionYCm")==null)return false;
        Zone=target;Version=result.Long("stateVersion");Revision=result.Long("zoneRevision");
        Location=Server=Position(result);Walking=false;Left=result.Int("facingDegrees") is >90 and <270;
        SnapVisual();Array.Clear(predictions);
        acknowledged=Math.Max(acknowledged,result.Long("movementSequence"));Sequence=Math.Max(Sequence,acknowledged);
        return true;
    }
    internal object? Move(IndoorScene scene,Vector direction,int milliseconds){
        bool pressed=direction.LengthSquared>0;
        if(!pressed&&!Walking)return null;
        Walking=pressed;
        int elapsed=pressed?Math.Clamp(milliseconds,1,250):0;
        if(pressed){
            direction.Normalize();
            Left=direction.X<0;
            var target=scene.Step(Location,direction*(Speed*.001*elapsed));
            if(target!=Location)visual??=Location;
            Location=target;
        }
        else if(visual==null)visualSpeed=0;
        Sequence++;
        predictions[Sequence%predictions.Length]=(Sequence,Location);
        return new{instanceId=Id,directionX=direction.X,directionY=direction.Y,isPressed=pressed,clientSequence=Sequence,
            elapsedInputMilliseconds=elapsed,expectedStateVersion=Version,expectedZoneKey=Zone,expectedZoneRevision=Revision};
    }
}
