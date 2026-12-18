using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

// Android HerbalismHarvestView / MiningWorkView. All coordinates are relative to the work area.
internal sealed partial class GatherCanvas : FrameworkElement
{
    readonly bool mining;
    readonly UiCatalog catalog;
    readonly GatherStroke input;
    readonly Action<int> progress;
    readonly Action<JsonObject> complete;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(16)};
    readonly List<Particle> burst=[];
    record Particle(Point Start,Vector Velocity,double Spin,double Size,long Born,int Kind);
    Point cursor,impact;
    long hit=-10000;
    internal int Count=>input.Count;
    static readonly Pen guide=new(Brushes.Gold,4){DashStyle=new DashStyle([4,2.5],0)};
    static readonly Pen glow=new(new SolidColorBrush(Color.FromArgb(90,255,230,110)),10);
    static readonly Pen frame=new(new SolidColorBrush(Color.FromRgb(38,25,17)),6);
    static readonly Pen trim=new(new SolidColorBrush(Color.FromRgb(184,135,69)),2.5);
    internal GatherCanvas(UiCatalog catalog,bool mining,Action<int> progress,Action<JsonObject> complete){
        this.catalog=catalog;this.mining=mining;this.progress=progress;this.complete=complete;
        Height=390;input=new(mining);Cursor=Cursors.Cross;
        timer.Tick+=(_,_)=>Advance(Environment.TickCount64);
        Loaded+=(_,_)=>timer.Start();
        Unloaded+=(_,_)=>Stop();
    }
    bool finished;
    void Advance(long now){
        if(finished)return;
        if(Count==3&&now-hit>=850){finished=true;timer.Stop();complete(input.Evidence);}
        else InvalidateVisual();
    }
    internal void Stop(){timer.Stop();input.Cancel();if(IsMouseCaptured)ReleaseMouseCapture();}
    Point Normalize(Point p){
        cursor=new(Math.Clamp(p.X,0,ActualWidth),Math.Clamp(p.Y,0,ActualHeight));
        return new(cursor.X/Math.Max(1,ActualWidth),cursor.Y/Math.Max(1,ActualHeight));
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        if(Count<3&&CaptureMouse())input.Begin(Normalize(e.GetPosition(this)),Environment.TickCount64);
        e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(input.Active)input.Move(Normalize(e.GetPosition(this)),Environment.TickCount64);
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){input.Cancel();base.OnLostMouseCapture(e);}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        if(input.End(Normalize(e.GetPosition(this)),Environment.TickCount64))Accepted();
        if(IsMouseCaptured)ReleaseMouseCapture();
        e.Handled=true;
    }
    void Accepted(){
        hit=Environment.TickCount64;impact=cursor;progress(Count);
        var random=Random.Shared;
        for(int i=0;i<(mining?48:32);i++){
            var p=mining?impact:new Point(ActualWidth*(.08+random.NextDouble()*.84),ActualHeight*(.61+.12*random.NextDouble()));
            var v=new Vector((random.NextDouble()-.5)*(mining?500:330),-185-235*random.NextDouble());
            burst.Add(new(p,v,(random.NextDouble()-.5)*540,14+random.NextDouble()*12,hit+random.Next(mining?45:160),mining?i%3:3));
        }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight;
        if(w<24||h<24)return;
        var now=Environment.TickCount64;double age=now-hit;
        var r=new Rect(5,5,w-10,h-10);
        dc.PushClip(new RectangleGeometry(r,18,18));
        double shake=mining&&age<165?(1-age/165)*(2.2+Count*1.8):0;
        dc.PushTransform(new TranslateTransform(Math.Sin(now*.19)*shake,Math.Cos(now*.23)*shake*.55));
        var stage=catalog.Art((mining?"mining_ore_stage_":"herbalism_harvest_stage_")+Count);
        if(stage!=null){
            double scale=Math.Max(r.Width/stage.PixelWidth,r.Height/stage.PixelHeight);
            var sw=stage.PixelWidth*scale;var sh=stage.PixelHeight*scale;
            dc.DrawImage(stage,new Rect((w-sw)/2,(h-sh)/2,sw,sh));
        }
        if(Count<3&&(!mining||!input.Active&&age>=185)){
            double x=w*.5,y=h*.67;
            var a=mining?new Point(x,h*.24):new Point(w*.12,y);
            var b=mining?new Point(x,h*.74):new Point(w*.88,y);
            dc.DrawLine(glow,a,b);dc.DrawLine(guide,a,b);
            if(mining){
                double radius=w*.075*(.88+.12*Math.Sin(now%900*Math.PI/450));
                dc.DrawEllipse(glow.Brush,new Pen(Brushes.Gold,3),b,radius,radius);
                dc.DrawEllipse(Brushes.Gold,null,b,radius*.28,radius*.28);
                double phase=now%1600/1600d;
                bool up=phase<.46;var f=up?phase/.46:(phase-.46)/.54;f=f*f*(3-2*f);
                Arrow(dc,x,h*(up?.64-.4*f:.24+.5*f),up?-90:90);
            }else if(!input.Active){
                var t=.5-.5*Math.Cos(now%1000*Math.PI/1000);
                Arrow(dc,w*(Count%2==0?.12+.76*t:.88-.76*t),y,Count%2==0?0:180);
            }
        }
        if(mining&&(input.Active||age<185)&&catalog.Art("mining_pickaxe_first_person") is {} pick){
            double ph=Math.Min(h*.64,270),pw=ph*pick.PixelWidth/pick.PixelHeight;
            dc.DrawImage(pick,new Rect(cursor.X-pw*.69,cursor.Y-ph*.015,pw,ph));
        }else if(!mining&&input.Active){
            double size=Math.Min(w,h)*.22,dir=Count%2==0?1:-1;
            dc.PushTransform(new TranslateTransform(cursor.X,cursor.Y));dc.PushTransform(new ScaleTransform(dir,1));
            dc.PushTransform(new RotateTransform(10*dir));
            dc.DrawImage(catalog.Art("herbalism_sickle"),new Rect(-size*.35,-size*.7,size*.7,size*1.4));
            dc.Pop();dc.Pop();dc.Pop();
        }
        if(mining&&age<180){
            dc.PushOpacity(1-age/180);dc.DrawEllipse(Brushes.LightGoldenrodYellow,null,impact,22,22);dc.Pop();
        }
        burst.RemoveAll(p=>now-p.Born>=725);
        foreach(var particle in burst){
            double t=(now-particle.Born)/1000d;
            if(t<0)continue;
            var p=particle.Start+particle.Velocity*t+new Vector(0,440*t*t);
            double size=particle.Size;
            dc.PushOpacity(Math.Clamp((.725-t)*3,0,1));
            dc.PushTransform(new RotateTransform(t*particle.Spin,p.X,p.Y));
            if(particle.Kind==3)dc.DrawImage(catalog.Art("herbalism_leaf_particle"),new Rect(p.X-size/2,p.Y-size/2,size,size));
            else if(particle.Kind==0)dc.DrawLine(new Pen(Brushes.Gold,2),p,p+particle.Velocity*.045);
            else if(particle.Kind==1)dc.DrawRectangle(Brushes.SaddleBrown,null,new Rect(p.X,p.Y,size*.35,size*.28));
            else dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(60,225,194,168)),null,p,size*.5,size*.45);
            dc.Pop();dc.Pop();
        }
        dc.Pop();dc.Pop();
        dc.DrawRoundedRectangle(null,frame,r,18,18);r.Inflate(-3,-3);
        dc.DrawRoundedRectangle(null,trim,r,15,15);r.Inflate(-2,-2);
        dc.DrawRoundedRectangle(null,new Pen(Brushes.Wheat,1),r,13,13);
    }
    static readonly Geometry arrow=Geometry.Parse("M 0,0 L -26,-13 -26,-5 -45,-5 -45,5 -26,5 -26,13 Z");
    static void Arrow(DrawingContext dc,double x,double y,double rotation){
        dc.PushTransform(new TranslateTransform(x,y));dc.PushTransform(new RotateTransform(rotation));
        dc.DrawGeometry(Brushes.PaleGoldenrod,new Pen(Brushes.DarkGoldenrod,1.5),arrow);dc.Pop();dc.Pop();
    }
}
