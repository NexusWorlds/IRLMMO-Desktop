using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class CraftWork
{
    Rect Field{
        get{
            if(kind is Leather or Tailor||catalog.Art(background) is not {} img)return new(0,0,ActualWidth,ActualHeight);
            double s=Math.Max(ActualWidth/img.Width,ActualHeight/img.Height)*(kind==Alchemy?1.35:1);
            double w=s*img.Width,h=s*img.Height;
            return new((ActualWidth-w)/2,ActualHeight/2-h*(kind==Alchemy?.445:.5),w,h);
        }
    }
    Point Pixel(Point p){var b=Field;return new(b.X+b.Width*p.X,b.Y+b.Height*p.Y);}
    Point Normalize(Point p){var b=Field;return new(ClampUnit((p.X-b.X)/b.Width),ClampUnit((p.Y-b.Y)/b.Height));}
    Rect Area(double x,double y,double r,double b)=>new(Pixel(new(x,y)),Pixel(new(r,b)));
    Rect Pour=>new(ActualWidth/2-88,ActualHeight/2-35,176,70);
    double Pulse=>1+.10*Math.Sin(now/180d);
    static Pen Line(Brush color,double width)=>new(color,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
    static Brush Tint(string c)=>UiCatalog.Brush(null,"",c);
    void Ring(DrawingContext d,Point p,double size){
        d.DrawEllipse(Tint("#44FFDB57"),Line(Tint("#5AFFCA34"),11),p,size*Pulse,size*Pulse);
        d.DrawEllipse(null,Line(Brushes.LemonChiffon,3),p,size*Pulse,size*Pulse);
    }
    void Burst(DrawingContext d,Point p,double t,double distance,int count=52){
        if(t<0||t>=1)return;
        d.PushOpacity(1-t);
        for(int i=0;i<count;i++){
            var v=new Vector(Math.Cos(i*2.4),Math.Sin(i*2.4));
            var q=p+v*((2-t)*t*distance*(.35+.65*(i%7)/6))+new Vector(0,28*t*t);
            d.DrawLine(Line(i%3==0?Brushes.LightYellow:Brushes.Orange,2+i%2),q,q-v*(8*(1-t)));
        }
        d.DrawEllipse(null,Line(Brushes.Gold,3),p,t*62,t*62);d.Pop();
    }
    protected override void OnRender(DrawingContext d){
        if(ActualWidth<=0||ActualHeight<=0)return;
        string stage=kind==Forge&&finish>=0?now>=finish-650?"_filled":"_pour":"";
        d.DrawImage(catalog.Art(background+stage),Field);
        if(kind==Forge){Furnace(d);return;}
        long age=now-impact;
        if(kind==Anvil){
            if(Count<4)Ring(d,Pixel(XY(paths[Count])),27);
            if(Count==0||age>460)return;
            var p=Pixel(strokes[^1][0].P);Burst(d,p,age/460d,106);
            if(age<210&&catalog.Art("blacksmith_hammer_first_person") is {} hammer){
                double w=165*hammer.Width/hammer.Height;
                d.DrawImage(hammer,new Rect(p.X-w*.47,p.Y-165*.28-22*ClampUnit(1-age/75d),w,165));
            }
        }else if(kind==Alchemy)Mortar(d,age);
        else Trace(d,age);
    }
    void Mortar(DrawingContext d,long age){
        var c=Pixel(new(.5,.445));double rx=.155*Field.Width,ry=.135*Field.Height;
        // Grinding breaks up the reagent bed. The directional guide stays above it.
        var random=new Random(11500+Count);
        Brush[] herbs=[Tint("#D071BD57"),Tint("#C6BB70CF"),Tint("#CDDAAE4C"),Tint("#C0689CB5"),Tint("#BCC47E44")];
        double bx=rx*(.68+Count*.055),by=ry*(.50+Count*.06);
        d.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(82+Count*19),117,91,53)),null,c,bx,by);
        d.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(54+Count*16),128,144,73)),null,c,bx*.87,by*.83);
        d.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(38+Count*13),178,123,186)),null,c,bx*.64,by*.6);
        for(int i=0;i<52+Count*26;i++){
            double a=random.NextDouble()*Math.Tau,r=Math.Sqrt(random.NextDouble());
            var q=c+new Vector(rx*(.76+Count*.035)*Math.Cos(a)*r,ry*(.60+Count*.040)*Math.Sin(a)*r);
            double size=(7.4-Count*.55)*(.58+random.NextDouble()*.76);
            d.DrawEllipse(herbs[(i+Count)%5],null,q,size,size);
        }
        Burst(d,c,age/(Count==4?980d:410d),Count==4?165:72);
        if(Count==4)return;
        int sign=directions[Count]=="cw"?1:-1;
        var pen=Line(Brushes.LemonChiffon,3);
        var arc=new StreamGeometry();
        var end=-Math.PI/2+sign*320*Math.PI/180;
        var tip=c+new Vector(rx*Math.Cos(end),ry*Math.Sin(end));
        using(var ctx=arc.Open()){
            ctx.BeginFigure(Pixel(Origin),false,false);
            ctx.ArcTo(tip,new Size(rx,ry),0,true,sign==1?SweepDirection.Clockwise:SweepDirection.Counterclockwise,true,false);
        }
        d.DrawGeometry(null,Line(Tint("#69FFBA3C"),8),arc);d.DrawGeometry(null,pen,arc);
        var tangent=new Vector(-rx*Math.Sin(end)*sign,ry*Math.Cos(end)*sign);tangent.Normalize();
        foreach(int side in new[]{-1,1})d.DrawLine(pen,tip,tip-tangent*16+new Vector(-tangent.Y,tangent.X)*side*10);
        Point tool=Pixel(active.Count>0?active[^1].P:Origin);
        if(active.Count==0)Ring(d,tool,19);
        d.DrawImage(catalog.Art("alchemy_pestle"),new Rect(tool.X-76,tool.Y-152*.84,152,152));
    }
    void Trace(DrawingContext d,long age){
        void Path(Point[] points,Pen pen){
            if(points.Length<2)return;
            var g=new StreamGeometry();
            using(var ctx=g.Open()){ctx.BeginFigure(Pixel(points[0]),false,false);ctx.PolyLineTo(points.Skip(1).Select(Pixel).ToArray(),true,false);}
            d.DrawGeometry(null,pen,g);
        }
        var faint=Line(Tint("#75FFE7AD"),2);
        if(mode=="shape")Path([new(.35,.47),new(.65,.47),new(.71,.72),new(.32,.72),new(.35,.47)],faint);
        if(mode=="weave")for(int i=0;i<5;i++)Path([new(.34+i*.1,.27),new(.34+i*.1,.74)],faint);
        if(mode=="padding"){Path([new(.25,.29),new(.75,.70)],faint);Path([new(.75,.29),new(.25,.70)],faint);}
        if(mode=="spin")foreach(double x in new[]{.36,.64})foreach(double y in new[]{.36,.63})d.DrawEllipse(null,faint,Pixel(new(x,y)),5,5);
        double Lane(int i)=>paths[i].Num("laneHalfWidth",.02)*Math.Min(ActualWidth,ActualHeight);
        for(int i=0;i<Count;i++){
            var points=strokes[i].Select(x=>x.P).ToArray();
            Path(points,Line(Tint("#90432919"),mode=="scrape"?Lane(i)*1.1:6));
            Path(points,Line(kind==Tailor?Brushes.Gold:Brushes.BurlyWood,2));
        }
        if(Count==4){Burst(d,Pixel(new(.5,.5)),age/700d,130);return;}
        var guide=Points(paths[Count]);var a=guide[0];var b=guide[^1];
        Path(guide,Line(Tint("#60FFB82D"),2*Lane(Count)));
        Path(guide,new Pen(Brushes.LemonChiffon,3){DashStyle=DashStyles.Dash});
        Ring(d,Pixel(a),22);d.DrawEllipse(Brushes.Gold,Line(Brushes.White,2),Pixel(b),13,13);
        if(active.Count>0){
            Path(active.Select(x=>x.P).ToArray(),Line(Brushes.Aquamarine,4));
            if(kind==Leather){
                var edges=guide.Zip(guide.Skip(1),(x,y)=>(x,y,length:(y-x).Length)).ToArray();
                double length=ClampUnit((now-start-active[0].Time)/paths[Count].Num("targetDurationMilliseconds"))*edges.Sum(e=>e.length);
                foreach(var edge in edges){
                    if(length<=edge.length){
                        var pace=edge.x+(edge.y-edge.x)*(length/Math.Max(.0001,edge.length));
                        d.DrawEllipse(Brushes.Cyan,Line(Brushes.White,2),Pixel(pace),8,8);break;
                    }
                    length-=edge.length;
                }
            }
        }
        var pos=active.Count>0?Pixel(active[^1].P):Pixel(a);
        var v=active.Count>=2?pos-Pixel(active[Math.Max(0,active.Count-4)].P):Pixel(guide[1])-Pixel(a);
        d.PushTransform(new TranslateTransform(pos.X,pos.Y));
        d.PushTransform(new RotateTransform(Math.Atan2(v.Y,v.X)*180/Math.PI+(kind==Tailor?-43:135)));
        if(kind==Tailor)d.DrawImage(catalog.Art("tailoring_needle"),new Rect(-118*.92,-118*.90,118,118));
        else d.DrawImage(catalog.Art("leatherworking_knife"),new Rect(-56,-112*.88,112,112));
        d.Pop();d.Pop();
    }
    void Furnace(DrawingContext d){
        long ms=start<0?0:Math.Clamp(now-start,0,6000),cursor=0;
        bool pressed=false;double heat=profile.Num("startingHeat");
        void Integrate(long until){
            heat=ClampUnit(heat+(until-cursor)/1000d*(pressed?profile.Num("heatGainPerSecond"):-profile.Num("heatLossPerSecond")));
            cursor=until;
        }
        foreach(var e in events){if(e.Time>ms)break;Integrate(e.Time);pressed=e.Held;}
        Integrate(ms);
        void Caption(string s,Point p,double size=10){
            var txt=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Bold"),size,Brushes.White,1);
            d.DrawText(txt,p-new Vector(txt.Width/2,txt.Height/2));
        }
        var center=Pixel(new(.5,.405));
        if(finish<0){
            d.PushOpacity(.3+heat*.65);
            d.DrawEllipse(new RadialGradientBrush(Colors.OrangeRed,Colors.Transparent),null,center,90,90);d.Pop();
            if(held)Burst(d,center,(ms%460)/460d,89,66);
        }
        var nozzle=Area(.625,.39,.750,.475);
        d.PushTransform(new ScaleTransform(-1,1,nozzle.X+nozzle.Width/2,0));
        d.DrawImage(catalog.Art("forge_bellows_nozzle"),nozzle);d.Pop();
        double shift=held?.08:0;
        d.DrawImage(catalog.Art("forge_bellows_body"),Area(.70,.335,.935-shift,.485));
        d.DrawImage(catalog.Art("forge_bellows_rear"),Area(.875-shift,.30,.995-shift,.52));
        if(finish>=0){
            if(now<finish-650)Burst(d,Pixel(new(.51,.74)),((now-finish+1500)%425)/425d,94,64);
            else Burst(d,Pixel(new(.51,.78)),(now-finish+650)/650d,68,18);
            return;
        }
        if(start<0)Ring(d,Pixel(new(.835,.41)),35);
        if(!HeatingDone)Caption(held?"HOLDING":"PRESS & HOLD",Pixel(new(.816,.558)));
        var g=Area(.035,.18,.095,.755);
        d.DrawRoundedRectangle(new LinearGradientBrush(Colors.Red,Colors.SteelBlue,90),Line(Brushes.Wheat,2),g,5,5);
        double Y(double h)=>g.Bottom-h*g.Height;
        var ideal=new Rect(new Point(g.Left-3,Y(profile.Num("idealMaximumHeat"))),new Point(g.Right+3,Y(profile.Num("idealMinimumHeat"))));
        d.DrawRectangle(Brushes.LimeGreen,Line(Brushes.PaleGreen,2),ideal);
        Caption("HOT",new(g.Left+10,g.Top-10));Caption("COLD",new(g.Left+12,g.Bottom+11));Caption("IDEAL",new(g.Right+34,ideal.Top+ideal.Height/2));
        Caption("◀",new(g.Right+8,Y(heat)),16);Caption(HeatingDone?"HEAT READY":$"{(6000-ms)/1000d:F1}s",new(ActualWidth/2,19),12);
        if(HeatingDone){
            d.DrawRoundedRectangle(Tint("#FF9E4216"),Line(Brushes.Gold,3*Pulse),Pour,16,16);
            Caption("POUR",new(ActualWidth/2,ActualHeight/2),25);
        }
    }
}
