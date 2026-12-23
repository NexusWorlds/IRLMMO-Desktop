using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class SnowArena
    {
        static readonly Brush blue=BrushOf(0x135388),red=BrushOf(0xad3047),shade=BrushOf(0xa8d3eb);
        static SolidColorBrush BrushOf(int n){
            var b=new SolidColorBrush(Color.FromRgb((byte)(n>>16),(byte)(n>>8),(byte)n));b.Freeze();return b;
        }
        static readonly int[] NoCover = new int[64*64];
        // A quiet static backdrop. Never feed live cover, players, ammo or projectiles into the fog.
        void Frost(DrawingContext dc,Rect sight,Point origin,double t,double dpi){
            var outside=new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(RenderSize)),new RectangleGeometry(sight));
            dc.PushClip(outside);
            terrain!.DrawTerrain(dc,origin,t,ActualWidth,ActualHeight,dpi,NoCover);
            void Mist(Rect area,Point start,Point end){
                if(area.Width<=0||area.Height<=0)return;
                var wash=new LinearGradientBrush{StartPoint=start,EndPoint=end};
                wash.GradientStops.Add(new(Color.FromArgb(154,229,247,255),0));
                wash.GradientStops.Add(new(Color.FromArgb(219,200,229,246),.28));
                wash.GradientStops.Add(new(Color.FromArgb(245,148,190,218),1));
                dc.DrawGeometry(wash,null,new RectangleGeometry(area));
            }
            Mist(new(0,0,sight.Left,ActualHeight),new(1,0),new(0,0));
            Mist(new(sight.Right,0,sight.Left,ActualHeight),new(0,0),new(1,0));
            Mist(new(0,0,ActualWidth,sight.Top),new(0,1),new(0,0));
            Mist(new(0,sight.Bottom,ActualWidth,sight.Top),new(0,0),new(0,1));
            dc.Pop();
        }
        protected override void OnRender(DrawingContext dc){
            dc.DrawRectangle(shade,null,new Rect(RenderSize));
            double t=Tile;
            if(page!="Match"||players.Length==0){
                dc.DrawImage(host.catalog.Art("fantasy_frostlight_prop_0"),new Rect(Center.X-t*3.8,Center.Y-t*3.8,t*7.6,t*7.6));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(133,16,30,50)),null,new Rect(RenderSize));return;
            }
            long now=Environment.TickCount64;
            Point ProjectWorld(double x,double y)=>Center+(new Point(x,y)-World(players[me]))*t;
            void Dot(Point a,double r,Brush color)=>dc.DrawEllipse(color,null,a,r,r);
            void Box(Point a,double width,double height,Brush color)=>dc.DrawRoundedRectangle(color,null,
                new Rect(a.X-width/2,a.Y-height/2,width,height),.11*t,.11*t);
            void Ball(Point a,double r){
                Dot(a,r,blue);Dot(a,r*.82,shade);Dot(a-new Vector(0,.14*r),r*.68,Brushes.White);
            }
            void Caption(string value,Point a,Brush bg){
                var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"),14,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                Box(a,text.Width+14,23,bg);
                dc.DrawText(text,a-new Vector(text.Width/2,text.Height/2));
            }

            if(terrain==null)return;
            var hp=new int[terrain.Columns*terrain.RowsCount];
            foreach(var row in state.At("walls")!.AsArray())hp[row![0]!.GetValue<int>()]=row[1]!.GetValue<int>();
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var sight=Sight;
            Frost(dc,sight,ProjectWorld(0,0),t,dpi);
            dc.PushClip(new RectangleGeometry(sight));
            terrain!.DrawTerrain(dc,ProjectWorld(0,0),t,ActualWidth,ActualHeight,dpi,hp);
            var visible=new HashSet<string>();
            foreach(var o in terrain.Objects){
                var role=o.Str("arenaRole");
                if(role is not ("blue" or "red" or "clock" or "blueName" or "blueScore" or "redName" or "redScore"))continue;
                string source=role.StartsWith("blue")?"blue":role.StartsWith("red")?"red":"clock";
                var pos=ProjectWorld(o.At("cell").Int("x"),o.At("cell").Int("y"));
                if(sight.Contains(new Rect(pos.X,pos.Y,2*t,t)))visible.Add(role);
                var value=labels.GetValueOrDefault(source,"");
                var ink=source switch{"blue"=>blue,"red"=>red,_=>Brushes.Black};
                void Line(string line,double offset,double scale){
                    var text=new FormattedText(line,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                        new Typeface("Segoe UI Bold"),t*scale,ink,dpi);
                    var geometry=text.BuildGeometry(pos+new Vector(t-text.Width*.5,t*offset-text.Baseline));
                    dc.DrawGeometry(Brushes.White,new Pen(Brushes.White,.055*t),geometry);
                    dc.DrawGeometry(ink,null,geometry);
                }
                string team=role=="clock"?"TIME":value[..Math.Max(0,value.LastIndexOf(' '))].TrimEnd();
                string score=role=="clock"?value:value.Split(' ')[^1];
                if(role.EndsWith("Name"))Line(team,.6,.245);
                else if(role.EndsWith("Score"))Line(score,.69,.48);
                else {Line(team,.43,.245);Line(score,.89,.44);}
            }
            foreach(string role in new[]{"blue","red","clock"})
                if(ui?.Elements.GetValueOrDefault("arena_"+role) is {} label)
                    label.Visibility=(visible.Contains(role)||visible.Contains(role+"Name")&&visible.Contains(role+"Score"))?Visibility.Hidden:Visibility.Visible;
            int maxHealth=rules.Int("wallHits");
            for(int i=0;i<hp.Length;i++)if(hp[i]>0&&hp[i]<maxHealth){
                var a=ProjectWorld(i%terrain.Columns+.5,i/terrain.Columns+.5);
                var ink=new Pen(blue,3);
                dc.DrawLine(ink,a-new Vector(0,t*.38),a-new Vector(.16*t,0));
                dc.DrawLine(ink,a-new Vector(.16*t,0),a+new Vector(.08*t,.2*t));
            }
            foreach(var q in state.Rows("piles")){
                var a=Project(q);if(!sight.Contains(a))continue;
                Ball(a+new Vector(-t*.18,.1*t),.21*t);Ball(a+new Vector(t*.18,.1*t),.21*t);Ball(a-new Vector(0,.17*t),.21*t);
            }
            foreach(int i in players.Select((_,i)=>i).OrderBy(i=>players[i].Num("y"))){
                var p=players[i];if(p.Bool("left"))continue;
                var g=views[i];var a=i==me?Center:Center+(g.At(now)-World(players[me]))*t;
                var color=(mode=="solo"?me==i:p.Int("team")==0)?blue:red;
                if(!sight.Contains(a)){
                    var v=a-Center;
                    double k=Math.Max(Math.Abs(v.X)/Math.Max(1,sight.Width/2-22),Math.Abs(v.Y)/Math.Max(1,sight.Height/2-105));
                    var edge=Center+v/Math.Max(k,1);
                    dc.PushTransform(new RotateTransform(Math.Atan2(v.Y,v.X)*180/Math.PI,edge.X,edge.Y));
                    Caption("➤",edge,color);dc.Pop();continue;
                }
                bool moving=g.From!=g.To;
                if(!g.Pending&&now-g.LastFrame>(moving?50:450)&&!host.preview)
                    _=g.Refresh(moving,bursts.Any(b=>b.Effect.Str("kind")=="throw"&&b.Effect.Int("owner")==i));
                int ice=p.Int("ice");
                dc.DrawEllipse(p.Int("shield")>0?Brushes.Gold:color,null,a+new Vector(0,t*.34),.38*t,.085*t);
                if(g.Frame!=null){
                    if(g.Right)dc.PushTransform(new ScaleTransform(-1,1,a.X,a.Y));
                    double h=144*t/54,w=160*t/54;
                    dc.DrawImage(g.Frame,new Rect(a.X-w/2,a.Y-h*.725,w,h));
                    if(g.Right)dc.Pop();
                }
                if(ice>0){dc.PushOpacity(.55);Box(a,t*1.05,t*1.23,Brushes.DeepSkyBlue);dc.Pop();}
                string name=g.Name.Length>12?g.Name[..12]:g.Name;
                Caption(ice>0?$"❄ {(ice+999)/1000}s":$"{name}  {p.Int("hits")}/{rules.Int("freezeHits")}",a-new Vector(0,.66*t),color);
                double progress=p.Int("rescue")>0?p.Num("rescue")/rules.Num("rescueMs"):
                    p.Int("take")>0?1-p.Num("take")/rules.Num("pickupMs"):0;
                if(progress>0)Box(a+new Vector(0,t*.58),t*progress,.1*t,blue);
            }
            foreach(var s in state.Rows("shots")){
                double d=(state.Int("time")-s.Int("born")+Math.Min(100,now-stamp))*rules.Num("speed")/1000;
                var a=Project(s)+new Vector(s.Num("dx"),s.Num("dy"))*t*d;
                if(!sight.Contains(a))continue;
                Dot(a+new Vector(0,t*.19),.13*t,shade);Ball(a,t*.18);
            }
            bursts.RemoveAll(b=>now-b.At>280);
            foreach(var (at,f) in bursts){
                if(!sight.Contains(Project(f)))continue;
                double age=(now-at)/280.0;
                for(int i=0;i<7;i++)Dot(Project(f)+new Vector(Math.Cos(i*2.4),Math.Sin(i*2.4))*age*t,t*.13*(1-age),blue);
            }
            dc.Pop();
        }
    }
}
