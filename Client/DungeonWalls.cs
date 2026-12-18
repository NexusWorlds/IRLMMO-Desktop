using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// Android DungeonWallGraphRenderer and DungeonPassageCorner. All coordinates
// are in projected pixels relative to the cached floor's origin. U,V are the
// Android tile axes (V points north at zero rotation).
internal sealed class DungeonWalls
{
    internal readonly record struct Piece(JsonNode Region,Matrix Frame,Rect Bounds,int Columns,int Rows,int Turns,
        string Role,int Direction=0,int Variant=0);
    sealed record Run(string Owner,int Id,Point Start,Point End,Point Interior){
        internal double Bearing=>Math.Atan2(Start.Y-End.Y,End.X-Start.X);
    }
    readonly record struct Side(bool Horizontal,double Boundary,double Min,double Max,int Sign){
        internal int Turns=>Horizontal?(Sign>0?0:2):(Sign>0?3:1);
    }
    readonly record struct Arm(bool Horizontal,double Near,double Along,double Boundary,double Depth);
    readonly List<Run> runs=[];
    readonly List<JsonNode> corners,openings;
    readonly Dictionary<string,(JsonNode Region,Point[] Ring)> owners=new(StringComparer.OrdinalIgnoreCase);
    readonly Func<GeoPoint,Point> project;
    readonly double ppm,tile,angle;
    internal bool Global {get;}
    internal bool Outline {get;}
    internal DungeonWalls(JsonNode definition,List<JsonNode> regions,List<List<Point[]>> shapes,Func<GeoPoint,Point> project,
        double angle,double ppm,double tileMeters){
        this.project=project;this.angle=angle;this.ppm=ppm;tile=tileMeters*ppm;
        for(int i=0;i<regions.Count;i++){
            string key=regions[i].Str("dungeonLayoutRegionId").Trim();
            if(key!=""&&shapes[i].Count>0)owners[key]=(regions[i],shapes[i][0]);
        }
        corners=definition.Rows("physicalWallCorners").OrderBy(c=>c.Int("cornerOrdinal")).ToList();
        openings=definition.Rows("physicalOpenings").ToList();
        Global=corners.Any(c=>Kind(c)=="portal_jamb");
        Outline=!Global&&!definition.Rows("physicalWallSegments").Any();
        foreach(var r in definition.Rows("physicalWallSegments").OrderBy(r=>r.Int("segmentOrdinal")).ThenBy(r=>r.Int("fragmentOrdinal"))){
            string owner=r.Str("regionId").Trim();
            var a=Coord(r,"start");var b=Coord(r,"end");var inside=Coord(r,"interiorReference");
            if(!owners.ContainsKey(owner)||!a.Valid||!b.Valid||!inside.Valid)continue;
            var start=project(a);var end=project(b);
            if((start-end).Length>.01*ppm)runs.Add(new(owner,r.Int("segmentOrdinal"),start,end,project(inside)));
        }
    }
    static GeoPoint Coord(JsonNode r,string field)=>new(r.At(field).Num("latitude",double.NaN),r.At(field).Num("longitude",double.NaN));
    static string Kind(JsonNode c)=>c.Str("cornerKind").ToLowerInvariant();
    static bool Same(string a,string b)=>a.Equals(b,StringComparison.OrdinalIgnoreCase);
    internal static bool Corridor(JsonNode r){
        string k=r.Str("regionKey").ToLowerInvariant();
        return k.Contains("corridor")||k.Contains("connector")||k.Contains("passage");
    }
    internal static Matrix Frame(double radians){
        double c=Math.Cos(radians),s=Math.Sin(radians);
        return new Matrix(c,-s,-s,-c,0,0); // self-inverse
    }
    internal static Matrix RunFrame(double angle,double bearing)=>Frame(angle+Math.IEEERemainder(bearing-angle,Math.PI/2));
    static int Direction(double u,double v)=>v>0?(u>0?0:1):(u>0?3:2);
    static Side Align(Run r,Matrix frame){
        var a=frame.Transform(r.Start);var b=frame.Transform(r.End);var inner=frame.Transform(r.Interior);
        bool h=Math.Abs(a.X-b.X)>=Math.Abs(a.Y-b.Y);
        double boundary=h?(a.Y+b.Y)/2:(a.X+b.X)/2;
        double x=h?a.X:a.Y,y=h?b.X:b.Y;
        return new(h,boundary,Math.Min(x,y),Math.Max(x,y),(h?inner.Y:inner.X)>=boundary?1:-1);
    }
    internal static int Depth(bool corridor,bool longSide,int cells)=>
        !corridor||!longSide?2:Math.Clamp((cells-2)/2,0,2);

    internal IEnumerable<Piece> GlobalPieces(){
        if(!Global)yield break;
        var byId=new Dictionary<int,Run>();
        var depths=new Dictionary<int,double>();
        foreach(var r in runs){
            byId[r.Id]=r;
            var (region,ring)=owners[r.Owner];
            var frame=RunFrame(angle,r.Bearing);
            var side=Align(r,frame);
            int rows=2;
            if(Corridor(region)){
                var rect=Rect.Empty;
                foreach(var vertex in ring)rect.Union(frame.Transform(vertex));
                bool longSide=(rect.Width>=rect.Height)==side.Horizontal;
                rows=Depth(true,longSide,(int)Math.Floor(Math.Min(rect.Width,rect.Height)/tile+.5));
            }
            if(rows==0)continue;
            double depth=rows*tile,length=side.Max-side.Min;
            double start=side.Boundary+(side.Sign<0?-depth:0);
            var bounds=side.Horizontal?new Rect(side.Min,start,length,depth):new Rect(start,side.Min,depth,length);
            int count=Math.Max(1,(int)Math.Floor(length/tile+.5));
            if(count>2048)continue;
            depths[r.Id]=depth;
            yield return new(region,frame,bounds,count,rows,side.Turns,"run");
        }
        foreach(var c in corners){
            if(!byId.TryGetValue(c.Int("incomingSegmentOrdinal"),out var a)||
               !byId.TryGetValue(c.Int("outgoingSegmentOrdinal"),out var b)||
               Math.Abs(Math.Cos(a.Bearing-b.Bearing))>.001)continue;
            var pos=Coord(c,"position");
            if(!pos.Valid)continue;
            var region=owners.GetValueOrDefault(c.Str("regionId").Trim(),owners[a.Owner]).Region;
            var frame=RunFrame(angle,a.Bearing);
            var p=frame.Transform(project(pos));
            string kind=Kind(c);
            if(kind=="portal_jamb"){
                if(Fit(pos,p,frame,a,b,depths) is {} fit)
                    yield return new(region,frame,fit.Bounds,2,2,0,"concave",fit.Direction);
                continue;
            }
            if(kind is not ("concave" or "convex"))continue;
            Vector Normal(Run run){
                var n=frame.Transform(run.Interior-(run.Start+(run.End-run.Start)*.5));
                return n.Length>1e-9?n/n.Length:default;
            }
            var first=Normal(a);var second=Normal(b);
            static double Combine(double x,double y)=>Math.Abs(x+y)>=.05?x+y:Math.Abs(x)>=Math.Abs(y)?x:y;
            double u=Combine(first.X,second.X),v=Combine(first.Y,second.Y);
            if(Math.Abs(u)<.05||Math.Abs(v)<.05)continue;
            var end=p+new Vector(Math.Sign(u)*2*tile,Math.Sign(v)*2*tile);
            yield return new(region,frame,new Rect(p,end),2,2,0,kind,Direction(u,v));
        }
    }

    // A doorway corner must name exactly one opening and two actual
    // perpendicular wall ends. Nearby walls alone do not imply a connection.
    (Rect Bounds,int Direction)? Fit(GeoPoint pos,Point p,Matrix frame,Run a,Run b,Dictionary<int,double> depths){
        if(Same(a.Owner,b.Owner))return null;
        bool Matches(GeoPoint q)=>Math.Abs(q.Latitude-pos.Latitude)<1e-8&&Math.Abs(q.Longitude-pos.Longitude)<1e-8;
        GeoPoint? opposite=null;
        foreach(var o in openings){
            string from=o.Str("fromRegionId"),to=o.Str("toRegionId");
            if(!(Same(from,a.Owner)&&Same(to,b.Owner)||Same(from,b.Owner)&&Same(to,a.Owner)))continue;
            var start=Coord(o,"start");var end=Coord(o,"end");
            if(!Matches(start)&&!Matches(end))continue;
            if(opposite!=null)return null;
            opposite=Matches(start)?end:start;
        }
        if(opposite is not {Valid:true} other)return null;
        var delta=frame.Transform(project(other))-p;
        bool alongU=Math.Abs(delta.X)>=Math.Abs(delta.Y);
        double span=Math.Abs(alongU?delta.X:delta.Y);
        if(span<=2*tile||Math.Min(Math.Abs(delta.X),Math.Abs(delta.Y))>span*.001)return null;
        double tolerance=.25*ppm/Math.Cos(pos.Latitude*Math.PI/180);
        Arm? EndOf(Run r){
            if(!depths.TryGetValue(r.Id,out var d))return null;
            var x=frame.Transform(r.Start);var y=frame.Transform(r.End);
            if((x-p).Length>=(y-p).Length)(x,y)=(y,x);
            if((x-p).Length>tolerance)return null;
            var side=Align(r,frame);var inner=frame.Transform(r.Interior);
            if(Math.Abs((side.Horizontal?inner.Y:inner.X)-side.Boundary)<1e-6*ppm)return null;
            return new(side.Horizontal,side.Horizontal?x.X:x.Y,side.Horizontal?y.X-x.X:y.Y-x.Y,side.Boundary,side.Sign*d);
        }
        if(EndOf(a) is not {} h||EndOf(b) is not {} v||h.Horizontal==v.Horizontal)return null;
        if(!h.Horizontal)(h,v)=(v,h);
        if(h.Along*v.Depth>=0||v.Along*h.Depth>=0)return null;
        double budget=(span-2*tile)/2,u=v.Boundary+v.Depth,w=h.Boundary+h.Depth;
        if(alongU){
            if(delta.X*v.Depth<=0)return null;
            u=Math.Clamp(u,p.X-budget,p.X+budget);
        }else{
            if(delta.Y*h.Depth<=0)return null;
            w=Math.Clamp(w,p.Y-budget,p.Y+budget);
        }
        if((u-h.Near)*v.Depth<=0||(w-v.Near)*h.Depth<=0)return null;
        return(new Rect(new Point(h.Near,v.Near),new Point(u,w)),Direction(v.Depth,h.Depth));
    }

    // Older definitions supply residual wall segments per region. Only cells
    // hit by both named segments can use a rotated corner from the manifest.
    internal IEnumerable<Piece> RegionPieces(JsonNode region,Point[] ring){
        if(Global||Outline)yield break;
        string id=region.Str("dungeonLayoutRegionId").Trim();
        var frame=Frame(angle);
        var edges=runs.Where(r=>Same(r.Owner,id)).Select(r=>(r.Id,Side:Align(r,frame))).ToArray();
        if(edges.Length==0)yield break;
        var turns=corners.Where(c=>Same(c.Str("regionId"),id)&&Coord(c,"position").Valid).ToArray();
        var rect=Rect.Empty;
        foreach(var pt in ring)rect.Union(frame.Transform(pt));
        int cols=Math.Max(1,(int)Math.Floor(rect.Width/tile+.5)),rows=Math.Max(1,(int)Math.Floor(rect.Height/tile+.5));
        if((long)cols*rows>2048||Math.Min(rect.Width,rect.Height)<=ppm*.01)yield break;
        bool corridor=Corridor(region);
        double w=rect.Width/cols,h=rect.Height/rows;
        var hits=new List<(int Row,int Id,Side Side)>();
        for(int y=0;y<rows;y++)for(int x=0;x<cols;x++){
            var cell=new Rect(rect.X+x*w,rect.Y+y*h,w,h);
            double u=cell.X+w/2,v=cell.Y+h/2;
            hits.Clear();
            foreach(var (ordinal,s) in edges){
                double min=s.Horizontal?cell.Left:cell.Top,max=s.Horizontal?cell.Right:cell.Bottom;
                if(Math.Min(max,s.Max)-Math.Max(min,s.Min)<=ppm*.01)continue;
                double distance=((s.Horizontal?v:u)-s.Boundary)*s.Sign;
                if(distance<-.2*ppm)continue;
                int row=(int)(Math.Max(0,distance)/(s.Horizontal?h:w));
                if(row<Depth(corridor,(cols>=rows)==s.Horizontal,Math.Min(cols,rows)))hits.Add((row,ordinal,s));
            }
            if(hits.Count==0)continue;
            var best=hits.MinBy(hit=>(hit.Row,hit.Id));
            var piece=new Piece(region,frame,cell,1,1,best.Side.Turns,best.Row==0?"wallOuter":"wallInner");
            if(hits.Count>1)foreach(var c in turns){
                var first=hits.Find(hit=>hit.Id==c.Int("incomingSegmentOrdinal")).Side;
                var second=hits.Find(hit=>hit.Id==c.Int("outgoingSegmentOrdinal")).Side;
                if(first.Sign==0||second.Sign==0||first.Horizontal==second.Horizontal)continue;
                int dx=first.Horizontal?second.Sign:first.Sign,dy=first.Horizontal?first.Sign:second.Sign;
                var vertex=frame.Transform(project(Coord(c,"position")));
                int i=(int)Math.Floor((u-vertex.X)/w)+(dx<0?2:0),j=(int)Math.Floor((v-vertex.Y)/h)+(dy<0?2:0);
                if(i is 0 or 1&&j is 0 or 1){
                    int direction=Direction(dx,dy);
                    for(int n=0;n<direction;n++)(i,j)=(j,1-i);
                    piece=piece with{Turns=direction,Role=Kind(c)=="concave"?"wallInnerCorner":"wallOuterCorner",Variant=j*2+i};
                }
                break;
            }
            yield return piece;
        }
    }
}
