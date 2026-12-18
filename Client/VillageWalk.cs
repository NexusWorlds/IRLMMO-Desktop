using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

// PlayerVillageCoordinatePolicy + VillageMovementController. Never write the
// predicted destination into the outdoor joystick or its saved position.
internal sealed class VillageWalk
{
    internal readonly VillageOverlay Site;
    readonly Point[] polygon;
    JsonNode occupant;
    internal Point Target {get;private set;}
    internal Point Accepted=>new(occupant.Int("localXCm"),occupant.Int("localYCm"));
    internal GeoPoint Position=>Site.At(Target.X,Target.Y);
    internal GeoPoint ServerPosition=>Site.At(Accepted.X,Accepted.Y);
    internal int Facing {get;private set;}
    internal bool Pending,Paused;
    internal long Next;
    internal bool Settled=>(Target-Accepted).Length<1&&!Pending&&!Paused;
    internal VillageWalk(VillageOverlay site,JsonNode state,string character){
        Site=site;polygon=site.Boundary.Select(site.Local).ToArray();
        Validate(state,character);
        occupant=state;Target=Accepted;Facing=state.Int("facingDegrees");
    }
    void Validate(JsonNode state,string character){
        if(state.Str("occupantId")==""||state.Str("characterId")!=character||state.Str("villageId")!=Site.Id||
           Site.HomeId!=""&&state.Str("homeId")!=Site.HomeId||state.Long("stateVersion")<0||state.Long("movementSequence")<0||
           state.At("localXCm")==null||state.At("localYCm")==null)throw new InvalidOperationException("Village movement identity or revision mismatch.");
    }
    internal static bool Contains(Point[] boundary,Point p){
        if(boundary.Length<3||!double.IsFinite(p.X)||!double.IsFinite(p.Y))return false;
        bool inside=false;
        for(int i=0;i<boundary.Length;i++){
            Point a=boundary[i],b=boundary[(i+1)%boundary.Length];var d=b-a;
            if((a.Y>p.Y)!=(b.Y>p.Y)&&p.X<a.X+d.X*(p.Y-a.Y)/d.Y)inside=!inside;
            var nearest=a+d*Math.Clamp(Vector.Multiply(p-a,d)/Math.Max(.001,d.LengthSquared),0,1);
            if((p-nearest).Length<35-1e-5)return false;
        }
        return inside;
    }
    static int Heading(Vector local)=>((int)(Math.Atan2(local.Y,local.X)*180/Math.PI)+360)%360;
    static int Cm(double n)=>(int)Math.Floor(n+.5);
    internal static JsonObject Entry(VillageOverlay site,GeoPoint position,double bearing){
        var p=site.Local(position);var t=bearing*Math.PI/180;
        var body=new JsonObject{["expectedVillageStateVersion"]=site.Version,["requestedFacingDegrees"]=Heading(site.LocalDelta(Math.Sin(t),Math.Cos(t)))};
        var rounded=new Point(Cm(p.X),Cm(p.Y));
        if(Contains(site.Boundary.Select(site.Local).ToArray(),rounded)){
            body["requestedLocalXCm"]=(int)rounded.X;body["requestedLocalYCm"]=(int)rounded.Y;
        }
        return body;
    }
    internal bool Advance(Vector input,double dt,double metresPerSecond){
        if(Paused||dt<=0||input.LengthSquared==0)return false;
        input*=dt*metresPerSecond/Math.Max(1,input.Length);
        var delta=Site.LocalDelta(input.X,input.Y);var next=Target+delta;
        if(!Contains(polygon,next)){
            if(Contains(polygon,new(next.X,Target.Y)))next.Y=Target.Y;
            else if(Contains(polygon,new(Target.X,next.Y)))next.X=Target.X;
            else return false;
        }
        if((next-Target).LengthSquared<1e-10)return false;
        Facing=Heading(delta);Target=next;return true;
    }
    internal JsonObject? Command(long now){
        var d=Target-Accepted;
        if(Pending||Paused||now<Next||d.Length<1)return null;
        var to=Accepted+d*Math.Min(1,120/d.Length);
        return new JsonObject{["expectedOccupantStateVersion"]=occupant.Long("stateVersion"),["expectedMovementSequence"]=occupant.Long("movementSequence"),
            ["targetXCm"]=Cm(to.X),["targetYCm"]=Cm(to.Y),["facingDegrees"]=Facing};
    }
    internal void Apply(JsonNode root,long now){
        var result=root.At("movement")??root;
        var next=result.At("occupant")??throw new InvalidOperationException("Missing village occupant.");
        Validate(next,occupant.Str("characterId"));
        if(next.Str("occupantId")!=occupant.Str("occupantId")||next.Long("stateVersion")<occupant.Long("stateVersion")||
            next.Long("movementSequence")<occupant.Long("movementSequence"))throw new InvalidOperationException("Stale village movement.");
        occupant=next;
        string reason=result.Str("reason");
        if(reason=="village_movement_rate_limited"){Next=now+220;return;}
        if(reason=="village_boundary_reached"||!result.Bool("accepted")&&reason is not ("village_movement_state_conflict" or "village_movement_sequence_conflict")){
            Target=Accepted;Facing=occupant.Int("facingDegrees");
        }
    }
}
