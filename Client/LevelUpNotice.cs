using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

// The class and profession notices both use the shared Notices layout.
internal sealed class LevelUpNotice(UiCatalog catalog,Func<Point> avatar) : FrameworkElement
{
    internal sealed record Award(string Name,int Before,int After,int Points){internal bool Profession {get;init;}}
    internal static IEnumerable<Award> Awards(JsonNode? reward){
        foreach(var (node,profession) in new[]{(reward,false),(reward.At("skinningProgression"),true),(reward.At("professionProgression"),true)}){
            int before=node.Int("previousLevel"),after=node.Int("newLevel");
            if(before<1||after<=before)continue;
            string name=profession?node.Str("professionName"):"";
            if(name=="")name=EquipmentRequirements.Humanize(node.Str(profession?"professionId":"classId"));
            yield return new Award(name.Length>0?name:profession?"Profession":"Class",before,after,profession?0:node.Int("progressionPointsAwarded")){Profession=profession};
        }
    }
    JsonNode node=>catalog.Node("Notices.editor.json",current?.Profession==true?"animated7":"animated4")!;
    readonly Queue<Award> waiting=new();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(16)};
    readonly List<(Geometry Path,Brush Fill,Pen Outline)> lines=[];
    internal bool Pending=>timer.IsEnabled;
    Award? current;
    long start;
    Size measured;
    Action? play;
    internal void Enqueue(IEnumerable<Award> awards,Action sound){
        foreach(var entry in awards)waiting.Enqueue(entry);
        if(waiting.Count==0||timer.IsEnabled)return;
        play=sound;start=Environment.TickCount64+50;timer.Tick+=Tick;timer.Start();
    }
    internal void Stop(){UiAudit.Unmark(this);timer.Stop();timer.Tick-=Tick;current=null;waiting.Clear();lines.Clear();play=null;InvalidateVisual();}
    void Tick(object? sender,EventArgs e){
        long now=Environment.TickCount64;if(now<start)return;
        if(current==null){current=waiting.Dequeue();start=now;play?.Invoke();}
        if(now-start>=3250){
            current=null;lines.Clear();start=now+420;
            if(waiting.Count==0)Stop();
        }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc){
        if(current==null||ActualWidth<=0||ActualHeight<=0)return;
        if(current.Profession)UiAudit.Mark(this,"Notices.editor.json",node,"control");else UiAudit.Unmark(this);
        var frame=UiCatalog.Frame(node,ActualWidth,ActualHeight,"Phone");if(frame==null)return;
        var box=frame.Value;
        var head=avatar()-new Vector(0,144*.52);
        var half=ActualWidth/2;var inset=Math.Min(90,half);
        double x=Math.Clamp(head.X+box.X+box.Width/2-half,inset,ActualWidth-inset);
        double y=Math.Max(118,head.Y-10)+box.Y+box.Height/2-ActualHeight/2+80;
        double t=.5-.5*Math.Cos(Math.PI*Math.Clamp((Environment.TickCount64-start)/3250d,0,1));
        double drift=t>.76?-20*(t-.76)/.24:0,alpha=t<.10?t/.10:t>.78?(1-t)/.22:1;
        double scale=t<.10?.72+t/.10*.46:t<.18?1.18-(t-.10)/.08*.18:1;
        dc.PushOpacity(Math.Clamp(alpha,0,1));dc.PushTransform(new ScaleTransform(scale,scale,x,y));
        dc.PushTransform(new TranslateTransform(x,y+drift));dc.PushOpacity(Math.Clamp((1-t)/.38,0,1));
        for(int i=0;i<12;i++){
            double angle=2*Math.PI*i/12-Math.PI/2,r=(46+i%3*12)*Math.Min(1,t/.35),size=i%2==0?3.2:2.1;
            var point=new Point(Math.Cos(angle)*r,-26+Math.Sin(angle)*r*.62);
            dc.DrawEllipse(Brushes.Gold,null,point,size,size);
            if(i%3==0){
                dc.DrawRectangle(Brushes.Gold,null,new Rect(point.X-2.1*size,point.Y-.45*size,4.2*size,.9*size));
                dc.DrawRectangle(Brushes.Gold,null,new Rect(point.X-.45*size,point.Y-2.1*size,.9*size,4.2*size));
            }
        }
        dc.Pop();
        if(lines.Count==0||measured!=box.Size){
            measured=box.Size;lines.Clear();
            void Line(string key,string text,int offset,int minimum,double stroke,Color outline){
                var part=node.Rows("children").First(p=>p.Str("name")==key);
                var rect=UiCatalog.Frame(part,box.Width,box.Height,"Phone")!.Value;
                var ink=UiCatalog.Brush(part,"ink","#FFFFFF");
                var label=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),part.Num("font",18),ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                for(double size=part.Num("font",18);size>minimum&&label.Width>rect.Width;size--)label.SetFontSize(size-1);
                var path=label.BuildGeometry(new Point(rect.X+rect.Width/2-box.Width/2-label.Width/2,rect.Y+rect.Height/2-80+offset-label.Baseline));
                lines.Add((path,ink,new Pen(new SolidColorBrush(outline),stroke){LineJoin=PenLineJoin.Round}));
            }
            Line("headline","YOU'VE LEVELED UP!",15,25,4.5,Color.FromRgb(72,40,7));
            Line("level",$"{current.Name} Leveled from {current.Before} → {current.After}",5,14,3,Color.FromRgb(45,28,10));
            if(current.Points>0)Line("talent",current.Points==1?"Talent Point Available to Spend!":$"{current.Points} Talent Points Available to Spend!",4,13,2.7,Color.FromRgb(57,35,9));
        }
        foreach(var line in lines){dc.DrawGeometry(null,line.Outline,line.Path);dc.DrawGeometry(line.Fill,null,line.Path);}
        dc.Pop();dc.Pop();dc.Pop();
    }
}
