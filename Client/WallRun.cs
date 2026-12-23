using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Walls;

// Rows in the packed catalogue: angle, fixed anchor axis, lower/upper span,
// artwork offset X/Y at the default 115 cm lift. World +Y points up.
internal readonly record struct Mount(int X,int Y,int Angle,int Width);
internal readonly record struct WallRun(int Angle,int Line,int Start,int End,int Dx,int Dy)
{
    internal static WallRun[] Read(int[][] data)=>data
        .Where(a=>a is {Length:6} && a[0] is 0 or 90 or 270 && a[2]<a[3] && a.All(v=>v is >=-5000 and <=5000))
        .Select(a=>new WallRun(a[0],a[1],a[2],a[3],a[4],a[5])).ToArray();
    internal Vector Offset(int lift)=>new(Dx,Dy+Math.Clamp(lift-115,-20,20));
    internal int Side=>Angle==90?1:Angle==270?-1:0;
    static readonly string[] Cords=["item.home.furniture.frostlight_lights","item.home.furniture.frostlight_icicles","item.home.furniture.frostlight_garland"];
    internal Matrix Plane(string id){
        if(Side==0)return Matrix.Identity;
        // Local X joins the hooks along the wall. Local Y hangs down and into the room.
        foreach(var cord in Cords)
            if(id==cord||id.StartsWith(cord+"_",StringComparison.Ordinal))
                return new Matrix(0,-.80*Side,.60*Side,.34,0,0);
        return new Matrix(.46,.52*Side,0,.90,0,0);
    }
    internal Size Size(string id,double w,double h){
        var m=Plane(id);
        return new(Math.Abs(m.M11)*w+Math.Abs(m.M21)*h,Math.Abs(m.M12)*w+Math.Abs(m.M22)*h);
    }
    internal int Along(int x,int y)=>Angle==0?x:y;
    internal bool Matches(int x,int y,int angle)=>Angle==angle&&(Angle==0?y:x)==Line&&Along(x,y)>=Start&&Along(x,y)<=End;
    internal static WallRun? At(WallRun[] walls,int x,int y,int angle){
        foreach(var run in walls)if(run.Matches(x,y,angle))return run;
        return null;
    }
    static int Order(int angle)=>angle==90?1:angle==270?2:0;
    // Find the closest 5 cm position. Only the desired point, ends and occupied
    // interval edges can be optimal. Never scan every centimetre of the room.
    internal static Mount? Snap(WallRun[] walls,Point visual,int width,int lift,List<Mount> occupied,int angle=0,int cycle=0){
        // Yard faces all look forward. Cycle between separate sections, skipping full ones.
        if(cycle!=0&&walls.Length>1&&walls.All(r=>r.Angle==0)){
            int current=Array.FindIndex(walls,r=>{
                var p=visual-r.Offset(lift);
                return p.Y==r.Line&&p.X>=r.Start&&p.X<=r.End;
            });
            if(current>=0)for(int i=1;i<walls.Length;i++){
                var next=walls[(current+walls.Length+i*Math.Sign(cycle))%walls.Length];
                if(Snap([next],visual,width,lift,occupied) is {} found)return found;
            }
        }
        Mount? best=null;
        int rank=int.MaxValue;
        double distance=double.PositiveInfinity;
        foreach(var r in walls){
            int priority=cycle==0?0:((Order(r.Angle)-Order(angle))*Math.Sign(cycle)+5)%3;
            if(priority>rank)continue;
            var offset=r.Offset(lift);
            var anchor=visual-offset;
            double wanted=r.Angle==0?anchor.X:anchor.Y;
            int lo=(int)Math.Ceiling((r.Start+width/2d)/5)*5,hi=(int)Math.Floor((r.End-width/2d)/5)*5;
            if(lo>hi)continue;
            var blocks=new List<(int center,int gap)>();
            foreach(var m in occupied)if(r.Matches(m.X,m.Y,m.Angle))
                blocks.Add((r.Along(m.X,m.Y), (int)Math.Ceiling((m.Width+width+12)/10d)*5));
            void Try(int at){
                if(at<lo||at>hi)return;
                foreach(var b in blocks)if(Math.Abs(at-b.center)<b.gap)return;
                var p=r.Angle==0?new Mount(at,r.Line,r.Angle,width):new Mount(r.Line,at,r.Angle,width);
                double d=(new Point(p.X,p.Y)-anchor).LengthSquared;
                if(priority<rank||d<distance){best=p;rank=priority;distance=d;}
            }
            Try(Math.Clamp((int)Math.Round(wanted/5)*5,lo,hi));
            foreach(var b in blocks){Try(b.center-b.gap);Try(b.center+b.gap);}
        }
        return best;
    }
}
