using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    // Measure the actual WPF drawing, so a misplaced bitmap or an incorrect
    // source rotation can fail independently of the wall planning logic.
    sealed class FloorProbe
    {
        readonly List<Geometry> floors=[];
        readonly List<(Matrix Inverse,Rect Bounds)> walls=[];
        internal int WallCount=>walls.Count;
        internal FloorProbe(DrawingGroup drawing)=>Read(drawing,Matrix.Identity);
        void Read(Drawing drawing,Matrix matrix){
            if(drawing is DrawingGroup group){
                if(group.Transform!=null)matrix.Prepend(group.Transform.Value);
                foreach(var child in group.Children)Read(child,matrix);
            }else if(drawing is GeometryDrawing {Brush:not null} fill)floors.Add(fill.Geometry);
            else if(drawing is ImageDrawing image){
                // Floor, pattern and damaged floor occupy row zero. The old
                // per-cell walls start at row one. Global strips are composites.
                if(image.ImageSource is CroppedBitmap crop&&crop.SourceRect.Y==0)return;
                matrix.Invert();
                // Inverse Mercator round trips move exact shared edges by
                // fractions of a pixel. Test interiors separately as well.
                var bounds=image.Rect;bounds.Inflate(1e-5,1e-5);
                walls.Add((matrix,bounds));
            }
        }
        internal bool Floor(Point p)=>floors.Any(f=>f.FillContains(p));
        internal bool Clear(Point p)=>Floor(p)&&!walls.Any(w=>w.Bounds.Contains(w.Inverse.Transform(p)));
    }

    internal void CheckDoorways(Action<string> capture){
        static void Check(bool ok,string message){
            if(!ok)throw new InvalidOperationException("Procedural wall regression / "+message);
        }
        static void Verify(double x,double y,double angle){
            var f=DungeonWalls.RunFrame(angle,Math.Atan2(y,x));
            var delta=new Vector(x,-y);var uv=f.Transform(delta);
            Check(Math.Min(Math.Abs(uv.X),Math.Abs(uv.Y))<1e-8&&(f.Transform(uv)-delta).Length<1e-8,"alignment");
        }
        Verify(11.5146,-4.5456,.557969);Verify(-11.5146,4.5456,.557969);
        foreach(double axis in new[]{0,.56,-2,Math.PI/2})
            for(int deg=-180;deg<=180;deg++)Verify(Math.Cos(deg*Math.PI/180)*19,Math.Sin(deg*Math.PI/180)*19,axis);
        foreach(int span in Enumerable.Range(2,11)){
            int depth=DungeonWalls.Depth(true,true,span);
            Check(span-2*depth>=2&&depth==Math.Min(2,(span-2)/2),"corridor depth");
        }
        var original=DungeonDefinition;
        const double radius=6378137;
        var origin=Position;
        var pixel=Pixel(origin,Zoom);
        double ppm=512*Math.Pow(2,Zoom)/(2*Math.PI*radius);
        double north=radius*Math.Asinh(Math.Tan(origin.Latitude*Math.PI/180));
        try{
            foreach(string scenario in new[]{"passage","rotated","narrow","sealed","disconnected","residual"}){
                bool blocked=scenario=="sealed",missing=scenario=="disconnected",legacy=scenario=="residual";
                double spin=scenario switch{"rotated"=>.32,"narrow"=>-.19,_=>0};
                double half=scenario=="narrow"?2:4;
                GeoPoint World(double u,double v){
                    var p=DungeonWalls.Frame(spin).Transform(new Point(u,v));
                    return new(Math.Atan(Math.Sinh((north-p.Y)/radius))*180/Math.PI,origin.Longitude+p.X/radius*180/Math.PI);
                }
                Point Local(GeoPoint p)=>new Point()+(Pixel(p,Zoom)-pixel);
                object At(double u,double v){
                    var p=World(u,v);
                    return new{latitude=p.Latitude,longitude=p.Longitude};
                }
                var regions=new List<object>();var runs=new List<object>();var corners=new List<object>();var openings=new List<object>();
                void Region(string id,(double X,double Y)[] path,params (double X,double Y)[][] holes){
                    var rings=holes.Prepend(path).Select(r=>new{coordinates=r.Append(r[0]).Select(p=>At(p.X,p.Y)).ToArray()}).ToArray();
                    regions.Add(new{dungeonLayoutRegionId=id,regionKey=id,stableOrdinal=regions.Count,
                        isEntrance=id=="west",isClimax=id=="east",progressionDepth=regions.Count,regionArea=new{rings}});
                }
                int Run(string id,double x,double y,double u,double v,double dx,double dy){
                    int index=runs.Count+1;
                    runs.Add(new{regionId=id,segmentOrdinal=index,fragmentOrdinal=0,start=At(x,y),end=At(u,v),
                        interiorReference=At((x+u)/2+dx,(y+v)/2+dy)});
                    return index;
                }
                void Turn(string id,double x,double y,int a,int b,string kind="convex")=>
                    corners.Add(new{regionId=id,cornerOrdinal=corners.Count,cornerKind=kind,position=At(x,y),
                        incomingSegmentOrdinal=a,outgoingSegmentOrdinal=b});
                const string hall="corridor_link";
                Region("west",[(-34,-14),(-8,-14),(-8,14),(-34,14)],[(-28,5),(-24,5),(-24,8),(-28,8)]);
                Region("east",[(8,-14),(34,-14),(34,6),(24,6),(24,14),(8,14)]);
                int top=0,bottom=0;
                if(!missing){
                    Region(hall,[(-8,-half),(8,-half),(8,half),(-8,half)]);
                    top=Run(hall,8,half,-8,half,0,-1);
                    bottom=Run(hall,-8,-half,8,-half,0,1);
                }
                foreach(int sign in new[]{-1,1}){
                    bool west=sign<0;
                    string id=west?"west":"east";
                    int x=8*sign,outer=34*sign;
                    int low=Run(id,x,-14,outer,-14,0,1);
                    int side=Run(id,outer,-14,outer,west?14:6,-sign,0);
                    int high=Run(id,west?outer:24,14,x,14,0,-1);
                    Turn(id,outer,-14,low,side);
                    if(west)Turn(id,outer,14,side,high);
                    else{
                        int notch=Run(id,34,6,24,6,0,-1);
                        int inner=Run(id,24,6,24,14,-1,0);
                        Turn(id,34,6,side,notch);Turn(id,24,6,notch,inner,"concave");Turn(id,24,14,inner,high);
                    }
                    double cut=legacy?0:.12;
                    int upper=Run(id,x,14,x,half+cut,sign,0);
                    int lower=Run(id,x,-half-cut,x,-14,sign,0);
                    Turn(id,x,14,high,upper);Turn(id,x,-14,lower,low);
                    if(missing)continue;
                    if(blocked&&!west){
                        Run(id,x,-half-cut,x,half+cut,sign,0);
                        continue;
                    }
                    openings.Add(new{fromRegionId=id,toRegionId=hall,openingOrdinal=openings.Count,start=At(x,-half),end=At(x,half)});
                    if(!legacy){
                        Turn(id,x,half,upper,top,"portal_jamb");
                        Turn(id,x,-half,bottom,lower,"portal_jamb");
                    }
                }
                JsonNode Snapshot()=>JsonSerializer.SerializeToNode(new{regions,physicalWallSegments=runs,
                    physicalWallCorners=corners,physicalOpenings=openings})!;
                DungeonDefinition=Snapshot();
                InvalidateVisual();capture(scenario);
                Check(dungeonDrawing!=null&&Zoom==20,scenario+" cached at close zoom");
                var probe=new FloorProbe(dungeonDrawing!);
                bool Pass(double x,double y)=>probe.Clear(Local(World(x,y)));
                Check(probe.WallCount>0&&!Pass(-33,0)&&!Pass(33,0),scenario+" exterior");
                Check(!probe.Floor(Local(World(-26,6)))&&!probe.Floor(Local(World(30,10))),scenario+" hole and notch");
                Check(!Pass(26,5)&&Pass(17,5),scenario+" concave edge");
                // Without portal_jamb the older server model only paints a
                // corner cell hit by both runs. Neither extends into this cell.
                Check(Pass(22,5)==(legacy||missing),scenario+" notch corner rules");
                Check(probe.Floor(Local(World(0,0)))!=missing,scenario+" no invented connector");
                if(!missing&&!blocked)foreach(int x in new[]{-8,0,8}){
                    Check(Pass(x,-1.9)&&Pass(x,1.9),scenario+" two-tile lane at "+x);
                    Check(!Pass(x,-2.5)&&!Pass(x,2.5),scenario+" side boundaries at "+x);
                }
                if(scenario=="narrow")foreach(double x in new[]{-8.05,-7.95,7.95,8.05})
                    Check(!Pass(x,2.5)&&!Pass(x,-2.5)&&Pass(x,1.9)&&Pass(x,-1.9),"narrow wall edge "+x);
                if(blocked)Check(!Pass(8.5,0),"sealed passage remains sealed");
                // Step the same geographic movement used by WASD in both
                // directions. This probes presentation, never server collision.
                bool Walk(int sign){
                    var m=new Movement(World(-18*sign,0),double.PositiveInfinity);
                    var goal=World(18*sign,0);
                    for(int i=0;i<1000;i++){
                        if(!probe.Clear(Local(m.Position)))return false;
                        if(m.Position.Distance(goal)<.15)return true;
                        if(!m.Advance(sign*Math.Sin(spin),sign*Math.Cos(spin),.03,Movement.SpeedForZoom(Zoom)))break;
                    }
                    throw new InvalidOperationException("Route did not reach destination");
                }
                Check(Walk(1)==(!missing&&!blocked)&&Walk(-1)==(!missing&&!blocked),scenario+" bidirectional route");
                if(scenario=="passage"){
                    int baseCount=probe.WallCount;
                    int Modified()=>new FloorProbe(BuildFloor(Snapshot())).WallCount;
                    openings.Add(openings[0]);Check(Modified()==baseCount-2,"ambiguous jamb");openings.RemoveAt(2);
                    openings.Clear();Check(Modified()==baseCount-4,"unmatched jamb");
                }
            }
        }finally{DungeonDefinition=original;InvalidateVisual();}
    }
}
