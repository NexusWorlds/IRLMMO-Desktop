using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IRLMMO.Desktop;
internal sealed partial class ProjectArt
{
    internal Rect ParcelHit=Rect.Empty;
    internal string? Claim=>Watching==null&&State?.At("present") is {} present&&!ParcelHit.IsEmpty?present.Str("revision")+"|claim":null;
    internal static BitmapSource Sprite(string key)=>Art.Value.FirstOrDefault(v=>v.Row[0]!.GetValue<string>()==key).Image??Art.Value[0].Image;
    internal static void Burst(DrawingContext dc,double x,double y,double d,double t,int n,Brush gold){
        var pen=new Pen(gold,Math.Max(1,d*.012)){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        for(int i=0;i<n;i++){
            double a=Math.Tau*i/n,r=d*(.43+.29*Math.Abs(Math.Sin(t*3+i)));
            double cx=x+r*Math.Cos(a),cy=y+r*Math.Sin(a),s=d*(.011+.03*Math.Abs(Math.Cos(t*4+i)));
            dc.DrawLine(pen,new(cx-s,cy),new(cx+s,cy));dc.DrawLine(pen,new(cx,cy-s),new(cx,cy+s));
        }
    }
    void Parcel(DrawingContext dc,double x,double bottom,double w){
        if(Watching!=null||State?.At("present") is not {} p)return;
        double d=Math.Max(38,w*.32*p.Int("giftScale",100)/100);
        double cx=x+w*(.5+p.Int("giftOffset")*.01),cy=bottom-d*.34;
        ParcelHit=new(cx-d/2,cy-d/2,d,d);
        dc.DrawImage(Sprite(p.Str("parcel","gifts")),ParcelHit);
        var gold=UiCatalog.Brush(p,"gold","#FFD78A");
        Burst(dc,cx,cy,d,Environment.TickCount64/1000d,p.Int("sparkles"),gold);
        var text=new FormattedText(p.Str("tag"),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),12,gold,1);
        Rect rect=new(cx-text.Width/2-7,ParcelHit.Top-20,text.Width+14,22);
        dc.DrawRoundedRectangle(UiCatalog.Brush(p,"ribbon","#922E45"),null,rect,6,6);
        dc.DrawText(text,new(rect.Left+7,rect.Top+2));
        ParcelHit.Union(rect);
    }
}

internal sealed class FestivalPicture:FrameworkElement
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(45)};
    readonly long start=Environment.TickCount64;
    readonly JsonNode book;
    readonly string mode;
    readonly Action<int>? reveal;
    internal Action<DrawingContext,double,double>? Centre {get;init;}
    int count=-1;
    internal FestivalPicture(JsonNode book,string mode,Action<int>? reveal=null){
        this.book=book;this.mode=mode;this.reveal=reveal;
        ClipToBounds=true;
        if(mode is "hero" or "unbox"){
            timer.Tick+=(_,_)=>{Advance();InvalidateVisual();};
            Loaded+=(_,_)=>timer.Start();Unloaded+=(_,_)=>timer.Stop();
        }
    }
    // The receipt must finish even when WPF coalesces drawing or the window is obscured.
    void Advance(){
        if(mode!="unbox")return;
        int n=book.At("reveal")?.AsArray().Count??0;
        var duration=Math.Max(600,book.At("festival").Int("revealMs",1700));
        double u=Math.Min(1,(Environment.TickCount64-start)/(double)duration);
        int shown=u>.30?Math.Min(n,1+(int)(Math.Max(0,u-.35)*n/.65)):0;
        if(u>=1){timer.Stop();shown=n;}
        if(shown==count)return;
        count=shown;reveal?.Invoke(shown);
    }
    internal static string Pick(JsonNode? f,string k,int i,string fallback)=>f?.At(k) is JsonArray a&&i<a.Count?a[i]?.GetValue<string>()??fallback:fallback;
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight,t=(Environment.TickCount64-start)/1000d;
        if(w<=0||h<=0)return;
        var f=book.At("festival");
        int chapter=book.Int("chapter"),stage=book.Int("stage");
        var gold=UiCatalog.Brush(f,"gold","#FFD78A");
        if(mode=="strand"){
            for(int i=0;i<=20;i++){
                var c=new Point((w-h)*i/20+h/2,h*(.38+.18*Math.Sin(Math.PI*i/5)));
                bool lit=i*5<=book.Int("percent")&&book.Int("percent")>0;
                if(lit){dc.PushOpacity(.18);dc.DrawEllipse(gold,null,c,h*.42,h*.42);dc.Pop();}
                double r=h*(i%5==0?.28:.17);
                dc.DrawEllipse(lit?gold:Brushes.SlateGray,null,c,r,r);
            }
            return;
        }
        if(mode is not ("hero" or "unbox")){
            dc.PushTransform(new ScaleTransform(w/24,h/24));
            if(mode is "basket" or "trophy"){
                bool cup=mode=="trophy";
                dc.DrawEllipse(null,new Pen(gold,2),new(12,cup?8:12),cup?10:7,cup?5:9);
                dc.DrawRoundedRectangle(gold,null,cup?new(5,2,14,13):new(2,10,20,12),4,4);
                if(cup){dc.DrawRectangle(gold,null,new(10,12,4,8));dc.DrawRoundedRectangle(gold,null,new(5,19,14,3),1,1);}
                dc.DrawRectangle(UiCatalog.Brush(f,"ribbon","#922E45"),null,new(7,cup?5:13,10,2));
            }else dc.DrawImage(ProjectArt.Sprite(mode=="tree"?"pine":mode),new(0,0,24,24));
            dc.Pop();return;
        }
        bool gift=mode=="unbox";
        string trim=f.Str("trim","garland");
        var bg=(SolidColorBrush)UiCatalog.Brush(f,"background","#10243C");
        dc.DrawRectangle(new RadialGradientBrush(gift||stage==100?Color.FromRgb(161,106,67):Color.FromRgb(39,101,117),bg.Color){RadiusX=h*.86/w,RadiusY=.86,Center=new(.5,.62)},null,new(0,0,w,h));
        if(!gift){
            dc.PushOpacity(.43);
            for(int i=0;i<6;i++){
                double size=h*(.32+(i%3)*.09);
                dc.DrawImage(ProjectArt.Sprite("pine"),new(i<3?w*i*.105:w-w*(i-3)*.105-size,h-size,size,size));
            }
            dc.Pop();
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(194,229,231)),null,new(w/2,h*1.1),w*.6,h*.23);
            string key=Pick(f,"pictures",chapter,"tree");
            if(Centre!=null){
                Centre(dc,w,h);
                foreach(double x in new[]{w/2-h*.66,w/2+h*.39})
                    dc.DrawImage(ProjectArt.Sprite("gifts"),new(x,h*.68,h*.27,h*.27));
            }else if(key=="tree")ProjectArt.Tree(dc,(w-h*.765)/2,0,h*.765,stage,t,false);
            else dc.DrawImage(ProjectArt.Sprite(key),new((w-h*.79)/2,h*.13,h*.79,h*.79));
        }
        foreach(double x in new[]{0,w*.69}){
            dc.DrawImage(ProjectArt.Sprite(trim),new(x,-h*.085,w*.31,Math.Min(w*.155,h*.42)));
            if(Centre!=null||chapter>=3)dc.DrawImage(ProjectArt.Sprite("lights"),new(x,h*.045,w*.31,h*.28));
        }
        dc.PushOpacity(.75);
        for(int i=0;i<f.Int("snow",26);i++){
            double radius=h*(.005+i%3*.003);
            dc.DrawEllipse(Brushes.AliceBlue,null,new((i*67%100)*w*.01+Math.Sin(i+t)*h*.023,((i*43+t*(8+i%9))%100)*h*.01),radius,radius);
        }
        dc.Pop();
        if(!gift)return;
        int n=book.At("reveal")?.AsArray().Count??0;
        double u=Math.Min(1,t*1000/Math.Max(600,f.Int("revealMs",1700)));
        double v=n==0?0:Math.Clamp((u-.3)*2,0,1),d=h*(.47+u*.17),y=h*.365-d*.15;
        var box=new Rect((w-d)/2,y,d,d);
        var image=ProjectArt.Sprite(f.Str("parcel","gifts"));
        dc.PushClip(new RectangleGeometry(new Rect(box.Left,y+d*.42,d,d*.58)));dc.DrawImage(image,box);dc.Pop();
        if(v>0){
            dc.PushOpacity(.7*v);
            dc.DrawEllipse(gold,null,new(w/2,y+d*(.44-.08*v)),d*.45,d*(.02+.08*v));
            dc.Pop();
        }
        dc.PushTransform(new TranslateTransform(v*d*.19,-v*d*.4));
        dc.PushTransform(new RotateTransform(15*v,w/2,y+d*.4));
        dc.PushClip(new RectangleGeometry(new Rect(box.Left,y,d,d*.421)));dc.DrawImage(image,box);dc.Pop();dc.Pop();dc.Pop();
        ProjectArt.Burst(dc,w/2,y+.42*d,d,u,f.Int("sparkles",18),gold);

    }
}
