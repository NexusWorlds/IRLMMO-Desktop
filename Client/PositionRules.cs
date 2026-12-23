using System.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Placement;

// Normalized coordinates in the front-facing art, measured in thousandths.
internal record Shelf(int Left=100,int Top=60,int Width=800,int Height=285){
    internal bool Valid=>Left>=0&&Top>=0&&Width>=20&&Height>=20&&Left<=1000-Width&&Top<=1000-Height;
}
internal record PositionRules(string Mode="Limited",bool CanRotate=true,int LimitX=25,int LimitY=25,int Step=2,
    string Layer="Furniture",bool Collision=true,bool Overlap=false,bool Attach=false,bool Snap=true,Shelf? Surface=null){
    internal static readonly string[] Modes=["Fixed","Limited","Free"];
    internal static readonly string[] Layers=["Ground","Furniture","Surface","Elevated","Wall"];
    internal static readonly PositionRules Fixture=new("Fixed",false);
    internal static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    internal bool Valid=>Modes.Contains(Mode)&&Layers.Contains(Layer)&&LimitX is >=0 and <=100&&LimitY is >=0 and <=100&&
        Step is >=1 and <=25&&Surface?.Valid!=false&&(!Attach||(!Collision&&Overlap&&Surface==null&&Layer is "Surface" or "Elevated"));
    internal static PositionRules From(JsonNode? json,PositionRules fallback){
        try{return json?.Deserialize<PositionRules>(Json) is {Valid:true} p?p:fallback;}catch(JsonException){return fallback;}
    }
    internal int Order=>Array.IndexOf(Layers,Layer);
    internal static PositionRules Default(string id,bool flat,bool wall){
        if(wall)return new(Layer:"Wall",Collision:false,Overlap:true);
        if(flat)return new(Layer:"Ground",Collision:false,Overlap:true);
        return new(Surface:id.Split('.').Last() switch{
            "simple_table"=>new(85,45,830,310),
            "artisan_desk" or "simple_bedside" or "oak_nightstand" or "oak_dresser" or "artisan_sideboard"=>new(110,55,780,230),
            _=>null
        });
    }
    internal (Point Anchor,Adjustment Shift) Drag(Point target){
        var x=Math.Round(target.X,MidpointRounding.AwayFromZero);var y=Math.Round(target.Y,MidpointRounding.AwayFromZero);
        Point anchor=new(Math.Round(x/5)*5,Math.Round(y/5)*5);
        return (anchor,Mode=="Free"?new((int)(x-anchor.X),(int)(y-anchor.Y)):new());
    }
}
internal record Adjustment(int X=0,int Y=0,string ParentFurnishingId="",int U=500,int V=500){
    internal bool Attached=>!string.IsNullOrEmpty(ParentFurnishingId);
    internal Vector Delta=>new(X,Y);
    internal static Adjustment Read(JsonNode? row){
        try{return row?["adjustment"]?.Deserialize<Adjustment>(PositionRules.Json)??new();}catch(JsonException){return new();}
    }
    internal Adjustment StepBy(PositionRules r,int x,int y){
        if(r.Mode=="Fixed")return this;
        if(x==0&&y==0)return Attached?new(0,0,ParentFurnishingId):new();
        return this with{X=Math.Clamp(X+x*r.Step,-r.LimitX,r.LimitX),Y=Math.Clamp(Y+y*r.Step,-r.LimitY,r.LimitY)};
    }
}
// The surface follows the visible sprite. Keep contents upright, rotating their relative positions.
internal record Support(string Id,Point Anchor,Rect Area,int Angle){
    internal static Support Make(string id,Point anchor,Point center,double width,double height,int angle,Shelf r)=>
        new(id,anchor,new Rect(center.X+width*(r.Left/1000d-.5),center.Y+height*(.5-(r.Top+r.Height)/1000d),
            width*r.Width/1000d,height*r.Height/1000d),angle);
    static (int,int) Turn(int u,int v,int angle)=>((angle+405)%360/90) switch{
        1=>(v,1000-u),2=>(1000-u,1000-v),3=>(1000-v,u),_=>(u,v)};
    internal Point Resolve(Adjustment a){
        var (u,v)=Turn(a.U,a.V,Angle);
        return new(Area.X+u*Area.Width/1000,Area.Y+v*Area.Height/1000);
    }
    internal double Distance(Point point){
        double x=Math.Clamp(point.X,Area.Left,Area.Right),y=Math.Clamp(point.Y,Area.Top,Area.Bottom);
        return (point-new Point(x,y)).LengthSquared;
    }
    internal Adjustment Capture(Point point){
        int Unit(double n)=>(int)Math.Clamp(Math.Round(n*1000,MidpointRounding.AwayFromZero),0,1000);
        var (u,v)=Turn(Unit((point.X-Area.X)/Area.Width),Unit((point.Y-Area.Y)/Area.Height),360-Angle);
        return new(0,0,Id,u,v);
    }
    internal static Support? Nearest(IEnumerable<Support> surfaces,Point target,bool snap)=>
        surfaces.Where(p=>p.Distance(target)<=(snap?144:0)).MinBy(p=>p.Distance(target));
}
