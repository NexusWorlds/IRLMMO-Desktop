using System.Windows;

namespace IRLMMO.Desktop;

// All distances are in the same logical pixels as the avatar, independent of map zoom
// and floor scale. Never publish these presentation positions to the server.
internal sealed class FollowerSpace
{
    readonly List<Rect> occupied=[];
    internal void Reserve(Point foot,double width=48,double height=69)=>
        occupied.Add(new Rect(foot.X-width/2,foot.Y-height,width,height+3));
    internal void ReserveLabel(Rect label)=>occupied.Add(label);
    internal static Rect Badge(Point foot,double width,bool overhead)=>
        new(foot.X-width/2,foot.Y+(overhead?-92:5),width,46);
    static Rect Body(Point p)=>new(p.X-23,p.Y-44,46,47);
    internal void Add(Point foot,double width,bool overhead){
        occupied.Add(Body(foot));occupied.Add(Badge(foot,width,overhead));
    }
    internal double Penalty(Rect box){
        double area=0;
        foreach(var r in occupied){
            var overlap=Rect.Intersect(r,box);
            if(!overlap.IsEmpty)area+=overlap.Width*overlap.Height;
        }
        return area;
    }
    internal double BodyPenalty(Point p)=>Penalty(Body(p));
}

internal sealed class FollowerPlacement
{
    internal bool Overhead {get;private set;}
    internal Point Foot {get;private set;}
    internal bool Walking(long now)=>now<walkUntil;
    long at,walkUntil;
    Point lastOwner;
    // Fallback for constrained rooms only. Open-world actors follow the route.
    static readonly Vector[] slots=(
        from y in new[]{0,52,-52,104,-104,156,-156,208,-208,32,-32,-72,72,-18,18}
        from x in new[]{0,-52,52,-104,104,-156,156,-208,208,-124,124,-228,228,-176,176}
        where x*x+y*y is >0 and <=59000
        select new Vector(x,y)).ToArray();

    internal Point Place(Point owner,Point target,string name,FollowerSpace space,long now,
        Func<Point,Point,bool>? clear=null,Point? trail=null){
        double width=Math.Clamp(46+name.Length*5,68,176);
        bool reset=at==0||now-at>1000||(owner-lastOwner).Length>230;
        var travel=owner-lastOwner;
        double dt=Math.Clamp((now-at)/1000.0,0,.12);
        Point best=owner;double score=double.PositiveInfinity;bool above=false;
        bool Reachable(Point candidate){
            if(clear==null||clear(owner,candidate))return true;
            // One elbow around a pillar, never through a closed gate.
            var corner=new Point(candidate.X,owner.Y);
            if(clear(corner,candidate)&&clear(owner,corner))return true;
            corner=new Point(owner.X,candidate.Y);
            return clear(corner,candidate)&&clear(owner,corner);
        }
        void Consider(Point candidate,double preference=0){
            double cost=(candidate-target).LengthSquared+.33*(candidate-owner).LengthSquared-preference;
            if(!reset)cost+=.85*(candidate-(Foot+travel)).LengthSquared;
            if(cost>=score)return;
            cost+=space.BodyPenalty(candidate)*180;
            if(cost>=score)return;
            double below=space.Penalty(FollowerSpace.Badge(candidate,width,false))*38;
            double top=space.Penalty(FollowerSpace.Badge(candidate,width,true))*38+120;
            if(!reset){if(Overhead)below+=3200;else top+=3200;}
            cost+=Math.Min(below,top);
            if(cost>=score||!Reachable(candidate))return;
            score=cost;best=candidate;above=top<below;
        }
        if(clear==null){
            best=target;
            // Move a badge to the other side of its own actor if necessary.
            // Labels never steer the chain.
            double below=space.Penalty(FollowerSpace.Badge(best,width,false));
            double top=space.Penalty(FollowerSpace.Badge(best,width,true));
            above=!reset&&Overhead?top<below+100:top+180<below;
        }else{
            Consider(target);
            if(double.IsInfinity(score)||space.BodyPenalty(target)>400){
                if(!reset)Consider(Foot+travel,1800);
                foreach(var offset in slots)Consider(owner+offset);
                if(trail is {} fallback){
                    if(double.IsInfinity(score))best=fallback;
                    else Consider(fallback);
                }
            }
        }
        if(!reset){
            // Ease the chase on turns and stops. Cap both axes together, including
            // the outdoor case where there is no floor collision callback.
            double stride=Math.Min(travel.Length+dt*180,dt*230);
            Point Step(Point destination){
                var d=destination-Foot;
                double step=Math.Min(stride,travel.Length+d.Length*(1-Math.Exp(-9*dt)));
                return d.Length<=step+.005?destination:Foot+d*(step/d.Length);
            }
            var next=(best-Foot).Length<=stride?best:Step(best);
            if(clear!=null&&!clear(Foot,next)){
                var x=new Point(best.X,Foot.Y);
                var y=new Point(Foot.X,best.Y);
                if(x!=Foot&&clear(Foot,x)&&clear(x,best))next=Step(x);
                else if(y!=Foot&&clear(Foot,y)&&clear(y,best))next=Step(y);
                else if(clear(Foot,owner))next=Step(owner);
                else if(trail is {} bend&&clear(Foot,bend))next=Step(bend);
                else next=clear(Foot,Foot)?Foot:best;
            }
            best=next;
            if((best-Foot).Length>dt*5+.01)walkUntil=now+300;
        }
        at=now;lastOwner=owner;Foot=best;Overhead=above;
        space.Add(best,width,above);
        return best;
    }
}
