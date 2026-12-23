using System.Windows;

namespace IRLMMO.Desktop;

// All distances are in the same logical pixels as the avatar, independent of map zoom
// and floor scale. Never publish these presentation positions to the server.
internal sealed class FollowerSpace
{
    readonly List<Rect> occupied=[];
    readonly List<Point> feet=[];
    internal void Reserve(Point foot,double width=48,double height=69){
        feet.Add(foot);occupied.Add(new Rect(foot.X-width/2,foot.Y-height,width,height+3));
    }
    internal double Separation(Point p){
        double cost=0;
        foreach(var q in feet){
            double overlap=38-(p-q).Length;
            if(overlap>0)cost+=overlap*overlap*5+Math.Max(0,overlap-6)*25000;
        }
        return cost;
    }
    internal void ReserveLabel(Rect label)=>occupied.Add(label);
    internal static Rect Badge(Point foot,double width,bool overhead)=>
        new(foot.X-width/2,foot.Y+(overhead?-92:5),width,46);
    readonly List<(FollowerPlacement Placement, Point Foot, double Width)> pending=[];
    internal void Queue(FollowerPlacement placement,Point foot,double width){
        Reserve(foot,46,44);
        pending.Add((placement,foot,width));
    }
    internal void FitBadges(long now){
        foreach(var (placement,foot,width) in pending){
            bool Fits(bool above){
                var label=Badge(foot,width,above);
                if(occupied.Any(label.IntersectsWith))return false;
                ReserveLabel(label);
                return true;
            }
            bool preferred=placement.Overhead;
            placement.SetSide(Fits(preferred)?preferred:Fits(!preferred)?!preferred:null,now);
        }
        pending.Clear();
    }
}

internal sealed class FollowerPlacement
{
    internal bool Overhead {get;private set;}
    internal bool Visible {get;private set;}
    long revealAfter,walkUntil;
    internal void SetSide(bool? above,long now){
        if(above==null||above!=Overhead)revealAfter=now+300;
        Visible=above!=null&&now>=revealAfter;
        if(above.HasValue)Overhead=above.Value;
    }
    internal bool Walking(long now)=>now<walkUntil;
    internal static string Idle(string id,long now)=>
        ((now+(StringComparer.Ordinal.GetHashCode(id)&0x7fffffff)%12000)/6000)%2==0?"Idle":"Idle2";
    internal void Place(Point foot,string name,FollowerSpace space,bool walking,long now){
        if(walking)walkUntil=now+32;
        double width=Math.Clamp(46+name.Length*5,68,176);
        space.Queue(this,foot,width);
    }
}
