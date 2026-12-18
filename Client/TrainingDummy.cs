using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IRLMMO.Desktop;

// Android TrainingDummyView, shared by the village and training stage.
internal sealed class TrainingDummy:FrameworkElement
{
    internal static GeoPoint? Anchor(JsonNode? data,Func<double,double,GeoPoint> at){
        var hall=data.Rows("plots").FirstOrDefault(p=>p.Str("plotKey")=="profession_hall");
        if(hall==null)return null;
        var x=hall.Num("localXCm");var front=hall.Num("localYCm")-Math.Truncate(hall.Num("depthCm")/2);
        var layout=data.Str("templateKey").ToLowerInvariant();
        return layout switch{
            "village.linear_roadside.v1"=>at(x+1875,front-500),
            "village.compact_roadside.v1"=>at(x,front-188),
            "village.standard_roadside.v1"=>at(x,front-500),
            "village.compact_roadside.v2" or "village.standard_roadside.v2"=>at(x+2450,front-650),
            "village.linear_roadside.v2"=>at(x,front-650),
            _=>at(x,front-(layout.EndsWith(".v3")?1300:360))};
    }
    static readonly DrawingGroup art=Make();
    static DrawingGroup Make(){
        var g=new DrawingGroup();
        using(var d=g.Open()){
            Brush Color(string hex)=>(Brush)new BrushConverter().ConvertFromString("#"+hex)!;
            var ink=Color("392418");var wood=Color("9A562D");var straw=Color("FAC650");
            var linen=Color("E7B570");var red=Color("9F3529");var light=Color("FFEBA9");
            void Line(double x,double y,double end,double bottom,Brush b,double w)=>
                d.DrawLine(new Pen(b,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},new(x,y),new(end,bottom));
            void Patch(int l,int t,int r,int b,int radius,Brush fill)=>
                d.DrawRoundedRectangle(fill,new Pen(ink,2.7),new Rect(l,t,r-l,b-t),radius,radius);
            d.DrawEllipse(Color("650E100A"),null,new(56,121),44,10);
            Patch(49,31,63,121,3,wood);Patch(19,114,93,124,4,wood);Line(24,117,86,117,linen,2);
            for(int side=0;side<2;side++){
                d.PushTransform(new ScaleTransform(side==0?1:-1,1,56,64));
                Line(29,117,52,96,ink,10);Line(29,117,52,96,wood,6);
                for(int i=-2;i<=2;i++){Line(19,56,5+i*i,56+i*5,ink,4);Line(19,56,5+i*i,56+i*5,straw,2.3);}
                Patch(12,46,50,66,6,linen);Line(18,46,18,66,ink,4);Line(23,46,23,66,wood,3);Line(26,50,36,50,light,2);d.Pop();
            }
            for(int i=-3;i<=3;i++)Line(56+i*5,85,56+i*7,96-(i&1)*4,straw,4);
            Patch(32,39,80,91,12,wood);Patch(35,39,77,86,11,linen);
            for(int i=-2;i<=2;i++)Line(56+i*4,14,56+i*7,3+(i&1)*4,straw,3);
            Patch(38,10,74,43,13,linen);Line(45,15,63,14,light,2.5);
            foreach(int x in new[]{48,64}){Line(x-3,22,x+3,28,ink,2.8);Line(x+3,22,x-3,28,ink,2.8);}
            Line(49,34,63,33,ink,1.7);for(int x=51;x<=61;x+=5)Line(x,32,x+1,35,ink,1.5);
            d.DrawGeometry(red,new Pen(ink,2),Geometry.Parse("M65,41 L94,31 90,39 98,43 66,49 Z"));
            Patch(35,39,77,48,4,red);
            foreach(var (r,b) in new[]{(22d,ink),(19.5,red),(14,light),(9,red),(4,straw)})d.DrawEllipse(b,null,new(56,68),r,r);
        }
        g.Freeze();return g;
    }
    internal static void Draw(DrawingContext dc,Rect bounds){
        var scale=Math.Min(bounds.Width/112,bounds.Height/132);
        dc.PushTransform(new TranslateTransform(bounds.X+(bounds.Width-scale*112)/2,bounds.Bottom-scale*132));
        dc.PushTransform(new ScaleTransform(scale,scale));dc.DrawDrawing(art);dc.Pop();dc.Pop();
    }
    protected override void OnRender(DrawingContext dc)=>Draw(dc,new Rect(RenderSize));
    internal void Hit(bool finished){
        var rotation=new RotateTransform();RenderTransformOrigin=new(.5,.92);RenderTransform=rotation;
        var animation=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(430)};
        foreach(int angle in new[]{0,14,-9,5,finished?28:0})animation.KeyFrames.Add(new LinearDoubleKeyFrame(angle,KeyTime.Uniform));
        rotation.BeginAnimation(RotateTransform.AngleProperty,animation);
    }
}
