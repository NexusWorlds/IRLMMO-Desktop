using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed partial class IndoorView : FrameworkElement
{
    BitmapSource? snowSource,snowyYard;
    internal readonly IndoorMovement Local;
    internal Point ProjectPlayer(double rise){
        var room=Scene!;
        var foot=Local.DisplayLocation;
        return room.ToDisplay(room.WorldCamera(foot,ActualWidth,ActualHeight).Screen(foot)-new Vector(0,rise));
    }
    internal Point? SelfPoint=>Scene!=null&&!Editing&&Ready?ProjectPlayer(43.2):null;
    internal SnowCamera WeatherCamera => Scene is {} room
        ? new SnowCamera(default,room.WorldCamera(EditCenter??Local.DisplayLocation,ActualWidth,ActualHeight).Screen(default))
        : default;
    internal readonly string Home;
    internal IndoorScene? Scene;
    readonly UiCatalog catalog;
    readonly WorldMap labels;
    readonly Dictionary<string,Guest> guests=new();
    Guest player;
    readonly HashSet<string> namesBelow=[];
    internal void ApplyAppearance(JsonNode appearance){
        if(!JsonNode.DeepEquals(player.Appearance,appearance))player=new("",labels.Nameplate,appearance,Local.Location);
    }
    internal string Status="Connecting to Tavern...";
    internal bool Ready;
    internal string Caption=>Scene?.Dungeon!=null?$"{Place}   {1+guests.Count+followers.Count} here":Editing?EditCaption:Ready?$"{(Tavern?Place:Place+" - "+Scene?.Name)}   {(1+guests.Count)} here":Status;
    internal IndoorView(JsonNode instance,UiCatalog catalog,WorldMap labels,DungeonMap? dungeon=null){
        Local=new(instance,dungeon!=null);if(dungeon!=null){Scene=new(dungeon,Local.Location);Ready=true;}Home=instance.Str("homeId");this.catalog=catalog;this.labels=labels;
        ClipToBounds=true;Status="Connecting to "+Place+"...";
        if(Tavern)InitializeTavern(instance);
        MouseLeftButtonDown+=(_,e)=>{if(Editing)EditPress(e.GetPosition(this));else RoomClick(e.GetPosition(this));e.Handled=true;};
        MouseMove+=(_,e)=>{if(Editing&&IsMouseCaptured)EditDrag(e.GetPosition(this));};
        MouseLeftButtonUp+=(_,e)=>{if(Editing){ReleaseMouseCapture();EndDrag();}};
        MouseWheel+=(_,e)=>{if(Editing){RotateDraft(Math.Sign(e.Delta)*15);e.Handled=true;}};
        player=new("",labels.Nameplate,labels.Appearance,Local.Location);
    }
    internal sealed class Guest(string id,string name,JsonNode appearance,Point initial){
        internal bool IsFollower;
        internal readonly string Id=id,Name=name;
        internal string Key {get;private set;}=Guid.NewGuid().ToString("N");
        internal JsonNode Appearance {get;private set;}=appearance;
        internal void SetOutfit(JsonNode outfit){
            if(JsonNode.DeepEquals(Appearance,outfit))return;
            Appearance=outfit;
            Key=Guid.NewGuid().ToString("N");
            LastFrame=0;
            Frame=null;
        }
        internal Point From=initial,To=initial;
        internal long Changed,Seq,LastFrame;
        internal bool Right,Pending;
        internal PetVisual? Cosmetic,ClassPet;
        internal BitmapSource? Frame;
        internal Point At(long now)=>From+(To-From)*Math.Clamp((now-Changed)/110d,0,1);
        internal void Update(JsonNode row){
            long seq=row.Long("movementSequence");if(seq<Seq)return;
            Seq=seq;Right=row.Int("facingDegrees") is <90 or >270;
            var next=IndoorMovement.Position(row);
            if(To==next)return;
            From=At(Environment.TickCount64);To=next;Changed=Environment.TickCount64;
        }
        internal async Task Refresh(bool moving,bool casting=false){
            Pending=true;LastFrame=Environment.TickCount64;
            var key=Key;
            try{
                var next=await SpineAvatar.FrameAsync(key,Appearance,casting?"Attack_Magic":moving?"Walk":IsFollower?FollowerPlacement.Idle(Id,LastFrame):"Idle",false,160,144,skipIfBusy:Frame!=null&&Id!="",remote:Id!="");
                if(key==Key&&next!=null)Frame=next;
            }
            finally{Pending=false;}
        }
    }
    internal async Task PrimeAsync(){ProjectParty(Environment.TickCount64);await player.Refresh(false);if(Scene?.Dungeon is {} dungeon)await PrimeDungeon(dungeon);foreach(var peer in guests.Values.Concat(followers.Values).Concat(staff.Values).ToArray())await peer.Refresh(false);await PrimePets();}
    internal void Occupants(JsonNode snapshot){
        if(snapshot.Str("instanceId")!=Local.Id||snapshot.Str("homeId")!=Home)return;
        Roster=snapshot;
        SyncClock(snapshot,Environment.TickCount64);
        var present=new HashSet<string>();
        foreach(var row in snapshot.Rows("occupants")){
            string id=row.Str("characterId");
            if(id==""||row.Str("zoneKey")!=Local.Zone||row.Str("floorId")!=Local.Floor||row.Str("connectionState")!="connected")continue;
            if(id==Local.Character){
                labels.ActiveCompanion=RoomPet(row,false,labels.ActiveCompanion);
                labels.ActiveClassPet=RoomPet(row,true,labels.ActiveClassPet);
                continue;
            }
            present.Add(id);
            var appearance=row.At("effectiveAppearance")??new JsonObject();
            if(!guests.TryGetValue(id,out var p)||!JsonNode.DeepEquals(p.Appearance,appearance))
                guests[id]=p=new(id,row.Str("displayName"),appearance,IndoorMovement.Position(row));
            p.Cosmetic=RoomPet(row,false,null);
            p.ClassPet=RoomPet(row,true,null);
            p.Update(row);
        }
        foreach(var id in guests.Keys.Except(present).ToArray())guests.Remove(id);
    }
    internal void Movement(JsonNode message){
        if(message.Str("instanceId")!=Local.Id||message.Str("floorId")!=Local.Floor||message.Str("zoneKey")!=Local.Zone)return;
        var id=message.Str("characterId");
        if(id==Local.Character)Local.Accept(message);
        else if(guests.TryGetValue(id,out var peer))peer.Update(message);
    }
    internal static int Hearing(double cm){
        if(cm<=300)return 100;if(cm>=1200)return 0;
        double t=(1200-cm)/900;
        return Math.Clamp((int)Math.Round(100*t*t*(3-2*t),MidpointRounding.AwayFromZero),1,100);
    }
    internal string VoiceName(string id)=>guests.TryGetValue(id,out var peer)?peer.Name:"";
    internal int Hearing(string id)=>Ready&&guests.TryGetValue(id,out var peer)?Hearing((peer.To-Local.Server).Length):0;
    internal void Reset(){Ready=false;Roster=Services=Furnishings=null;ServerTime=null;ListeningSince=NextRemark=0;Silence();guests.Clear();tracks.Clear();Local.Walking=false;Scene=null;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight;
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(16,21,20)),null,new Rect(0,0,w,h));
        if(Scene is not {} room||w<=0||h<=0)return;
        var camera=room.WorldCamera(EditCenter??Local.DisplayLocation,w,h);
        w=camera.Width;h=camera.Height;
        if(room.Dungeon!=null)dc.PushTransform(new ScaleTransform(room.WorldZoom,room.WorldZoom));
        Point Screen(Point p)=>camera.Screen(p);
        Rect Project(Rect r)=>new(Screen(r.BottomLeft),Screen(r.TopRight));
        if(room.Dungeon!=null)DrawDungeon(dc,room.Dungeon,camera);
        else {
            var alternate=room.Zone=="front_yard"?labels.Season?.Art.GetValueOrDefault(room.Asset):null;
            var shell=alternate??catalog.Art(room.Asset);
            var source=room.Zone=="front_yard"&&labels.Season?.SnowCover(room.Hall?"guild":"home")==true?shell:null;
            if(!ReferenceEquals(source,snowSource)){
                snowSource=source;
                snowyYard=source==null?null:WinterGround.Cover(source,true);
            }
            dc.DrawImage(snowyYard??shell,Project(room.Art));
            SceneSun.Shade(dc,new Rect(0,0,w,h),WorldLight.Minute,room.Zone=="front_yard"?null:new MapLighting{Mode="Indoor"});
        }
        if(Editing)DrawPlacementGrid(dc,room,camera);
        if(!Tavern&&room.Dungeon==null)DrawHall(dc,room,Screen,camera.Scale,camera);
        void Draw(IndoorScene.Fixture f){
            if(catalog.Art(f.Key) is {} art)dc.DrawImage(art,Project(f.Fitted(art.PixelWidth,art.PixelHeight)));
        }
        IndoorScene.Fixture? bar=null;
        foreach(var f in room.Fixtures)if(f.Key=="tavern_bar_v1")bar=f;else Draw(f);
        var now=Environment.TickCount64;
        if(room.Dungeon==null)WorldLight.Personal(dc,Screen(Local.DisplayLocation),camera.Scale*350);
        if(Tavern)DrawBoard(dc,Screen);
        player.From=player.To=Local.DisplayLocation;player.Right=!Local.Left;
        var space=new FollowerSpace();
        namesBelow.Clear();
        var plates=new List<Rect>();
        labels.IndoorPlayerLabels.Clear();
        void ReservePlayer(Guest actor){
            var foot=room.Logical(actor.At(now));
            space.Reserve(foot,48,44);
            if(labels.Plates?.Visible(actor.Id)==false)return;
            var plate=labels.PlayerPlateBounds(actor.Name,foot,actor.Id);
            if(plates.Any(plate.IntersectsWith)){
                plate.Y=foot.Y+5;
                namesBelow.Add(actor.Id);
            }
            plates.Add(plate);space.ReserveLabel(plate);
            var screen=labels.PlayerPlateBounds(actor.Name,Screen(actor.At(now)),actor.Id);
            if(namesBelow.Contains(actor.Id))screen.Y=Screen(actor.At(now)).Y+5;
            labels.IndoorPlayerLabels.Add(screen);
        }
        ReservePlayer(player);
        foreach(var guest in guests.Values)ReservePlayer(guest);
        foreach(var other in staff.Values)space.Reserve(room.Logical(other.At(now)),88,78);
        foreach(var npc in dungeonNpcs.Values)space.Reserve(room.Logical(npc.To),82,110);
        if(room.Dungeon is {} dungeon)
            foreach(var spawn in dungeon.Objects.Where(o=>o.Int("kind")==0&&!dungeon.Defeated.Contains(o.Str("id")))){
                var enemy=room.Logical(dungeon.Anchor(spawn));
                space.Reserve(enemy,60,58);
                space.ReserveLabel(new Rect(enemy.X-60,enemy.Y-74,120,24));
            }
        DrawPets(dc,room,camera,now,space);
        ProjectParty(now,space);
        var visible=guests.Values.Concat(followers.Values).Concat(staff.Values).Prepend(player).Where(g=>!Editing||g!=player).Select(g=>(g,foot:Screen(g.At(now)))).Where(p=>p.foot.X>=-80&&p.foot.X<=w+80&&p.foot.Y>=-40&&p.foot.Y<=h+120).ToArray();
        int capacity=4-visible.Count(p=>p.g.Pending);
        foreach(var (g,_) in visible.OrderBy(p=>p.g==player?long.MinValue:p.g.LastFrame)){
            if(capacity<=0)break;
            bool moving=g==player?Local.Animating:now-g.Changed<190;
            if(!g.Pending&&now-g.LastFrame>=(moving?(g==player?30:42):g==player?95:500)){_=g.Refresh(moving,g==player&&labels.MagicUntil>now);capacity--;}
        }
        foreach(var (g,q) in visible.OrderBy(p=>p.foot.Y)){
            if(bar!=null&&q.Y>Screen(bar.Bounds.TopLeft).Y){Draw(bar);bar=null;}
            if(g.Frame==null)continue;
            if(g.Right)dc.PushTransform(new ScaleTransform(-1,1,q.X,q.Y));
            dc.DrawImage(g.Frame,new Rect(q.X-80,q.Y-144*.82,160,144));
            if(g.Right)dc.Pop();
        }
        if(bar!=null)Draw(bar);
        DrawPartyNames(dc,visible,now);
        if(room.Dungeon!=null)dc.Pop();
        if(room.Dungeon is {} village)village.Project.Ceremony(dc,ActualWidth,ActualHeight,village,camera.Screen(default),village.Tile*camera.Scale,room.WorldZoom,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        room.Dungeon?.Radar(dc,catalog,ActualWidth,ActualHeight,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
