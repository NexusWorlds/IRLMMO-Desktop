using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    internal string OwnerId {get;init;}="";
    internal void ApplyPetSheet(JsonNode? sheet){
        if(sheet is JsonObject obj&&obj.ContainsKey("activeClassPet"))
            ActiveClassPet=SheetPet(sheet);
    }
    internal Task<bool> PrimePet(string asset)=>creatures.PrimeIdleAsync(asset);
    internal bool DrawIndoorPet(DrawingContext dc,WorldActor actor,Point foot,double dpi,double zoom){
        if(!DrawActorVisual(dc,actor,foot))return false;
        creatures.DrawPetNameplate(dc,actor,foot,dpi,zoom);
        return true;
    }
}

internal sealed partial class IndoorView
{
    // Occupancy is authoritative when provided. Some room snapshots omit the
    // local player or pet fields, particularly during a floor transition.
    static PetVisual? RoomPet(JsonNode row,bool combat,PetVisual? fallback){
        var key=combat?"activeClassCompanion":"activeCosmeticCompanion";
        var alias=combat?"activeClassPet":"activeCompanion";
        if(row is not JsonObject obj)return fallback;
        if(obj.ContainsKey(key))return PetVisual.Parse(row.At(key),combat);
        return obj.ContainsKey(alias)?PetVisual.Parse(row.At(alias),combat):fallback;
    }
    sealed class Track(string key,bool combat){
        internal readonly CompanionFollowers.Motion Motion=new(key,combat);
        internal Point? Previous;
    }
    readonly Dictionary<string,Track> tracks=new();
    (string Zone,string Floor) petRoom;
    internal int DrawnPets {get;private set;}

    IEnumerable<(Guest Owner,PetVisual Pet)> RoomPets(){
        if(!Editing){
            if(labels.ActiveCompanion is {} cosmetic)yield return (player,cosmetic);
            if(labels.ActiveClassPet is {} combat)yield return (player,combat);
        }
        foreach(var guest in guests.Values){
            if(guest.Cosmetic is {} companion)yield return (guest,companion);
            if(guest.ClassPet is {} classPet)yield return (guest,classPet);
        }
    }
    async Task PrimePets(){
        foreach(var key in RoomPets().Select(p=>p.Pet.AssetKey).Distinct().ToArray())
            if(!await labels.PrimePet(key))throw new InvalidOperationException("Missing indoor pet frame "+key);
    }
    internal readonly List<Point> PetFeet=[];
    void DrawPets(DrawingContext dc,IndoorScene room,IndoorScene.Projection camera,long now,FollowerSpace space){
        PetFeet.Clear();PetPoint=null;
        DrawnPets=0;
        if(petRoom!=(Local.Zone,Local.Floor)){tracks.Clear();petRoom=(Local.Zone,Local.Floor);}
        var present=new HashSet<string>();
        foreach(var (owner,pet) in RoomPets()){
            var anchor=owner.At(now);
            var screen=camera.Screen(anchor);
            if(screen.X< -140||screen.X>ActualWidth+140||screen.Y< -100||screen.Y>ActualHeight+150)continue;
            string key=owner.Id+":"+(pet.ClassPet?"class:":"pet:")+pet.Id;
            present.Add(key);
            if(!tracks.TryGetValue(key,out var track))tracks[key]=track=new(key,pet.ClassPet);
            // Measure movement in the room, never from camera scrolling.
            var step=(anchor-(track.Previous??anchor))*camera.Scale;
            step.Y=-step.Y;
            track.Previous=anchor;
            var motion=track.Motion;
            var offset=motion.Step(step,owner==player?Local.Animating:now-owner.Changed<190,owner.Right,now);
            var foot=room.PetFoot(anchor,offset,space);
            PetFeet.Add(foot);
            space.Reserve(room.Logical(foot),pet.ClassPet?62:44,62);
            var actor=new WorldActor(pet.Name,default,pet.ClassPet?"class_pet":"companion",key,null,
                motion.Right,pet.AssetKey,motion.Walking(now));
            if(owner==player&&pet.ClassPet){
                PetPoint=room.ToDisplay(camera.Screen(foot)-new Vector(0,22));actor=labels.PresentPet(actor,true);
            }
            if(labels.DrawIndoorPet(dc,actor,camera.Screen(foot),VisualTreeHelper.GetDpi(this).PixelsPerDip,room.WorldZoom))DrawnPets++;
        }
        foreach(var key in tracks.Keys.Where(k=>!present.Contains(k)).ToArray())tracks.Remove(key);
    }
}

internal sealed partial class IndoorScene
{
    // Room-local logical pixels keep camera motion out of the shared follower simulation.
    internal Point Logical(Point p)=>new(p.X*Camera,-p.Y*Camera);
    internal Point ToRoom(Point p)=>new(p.X/Camera,-p.Y/Camera);
    internal bool ClearPath(Point from,Point to){
        int samples=Math.Max(1,(int)Math.Ceiling((to-from).Length/(Camera*18)));
        for(int i=samples;i>=1;i--)if(!Allowed(ToRoom(from+(to-from)*((double)i/samples))))return false;
        return true;
    }
    internal Point PetFoot(Point anchor,Vector offset,FollowerSpace space){
        var origin=Logical(anchor);
        int side=Math.Sign(offset.X);
        var best=origin;double score=double.PositiveInfinity;
        void Try(Vector v){
            var p=origin+v;
            double cost=(offset-v).LengthSquared+space.BodyPenalty(p)*4;
            if(side*v.X<=0)cost+=6000;
            if(v.Length<38)cost+=9000;
            if(cost>=score||!ClearPath(origin,p))return;
            score=cost;best=p;
        }
        Try(offset);
        if(score==0)return ToRoom(best);
        // Slide along the wall first. In a narrow doorway use different ends
        // of the corridor for the two pets before reducing their clearance.
        foreach(double x in new[]{side*48,side*35,side*30,side*16,0,-side*45}){
            Try(new(x,offset.Y));Try(new(x,35));Try(new(x,-side*52));Try(new(x,side*55));
            Try(new(x,-side*74));Try(new(x,side*74));
        }
        return ToRoom(best);
    }
}
