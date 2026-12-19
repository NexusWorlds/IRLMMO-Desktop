using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

// The animation clock is independent of server updates. Each durable visual is
// reconciled by identity so that polls and repeated broadcasts never restart it.
internal sealed class CombatFeedback:FrameworkElement
{
    // Keep the same decoded sheet budget as CombatVfxBitmapCache. An active
    // clip holds its own reference so eviction never interrupts playback.
    internal sealed record Artwork(BitmapSource[] Frames,BitmapSource[] Bubbles,long Bytes,long LoadedAt);
    internal sealed class Sheet(string key,JsonNode spec)
    {
        internal readonly int Count=spec.Int("count"),Start=spec.Int("start"),End=spec.Int("end");
        internal readonly double Fps=spec.Num("fps"),Size=spec.Num("size"),Offset=spec.Num("offset");
        internal const long Budget=24*1024*1024;
        static readonly LinkedList<Sheet> recent=new();
        static long bytes;
        internal static long CachedBytes{get{lock(recent)return bytes;}}
        Task<Artwork>? cached;
        long size;
        internal Task<Artwork> Load(){
            lock(recent){
                if(cached==null||cached.IsFaulted)cached=Task.Run(Decode);
                else if(recent.Remove(this))recent.AddFirst(this);
                return cached;
            }
        }
        Artwork Decode(){
            using var stream=CombatEffectPack.Installed.Open(spec.Str("file"));
            var image=UiCatalog.Decode(stream);
            int w=spec.Int("width"),h=spec.Int("height"),cols=spec.Int("cols");
            BitmapSource[] Crop(bool bubble)=>Enumerable.Range(0,Count).Select(i=>{
                var frame=new CroppedBitmap(image,new Int32Rect(i%cols*w+(bubble?62:0),i/cols*h+(bubble?98:0),bubble?68:w,bubble?68:h));
                frame.Freeze();return (BitmapSource)frame;
            }).ToArray();
            var frames=Crop(false);
            BitmapSource[] bubbles=key=="SHIELD"?Crop(true):[];
            long cost=4L*image.PixelWidth*image.PixelHeight;
            lock(recent){
                size=cost;bytes+=cost;recent.AddFirst(this);
                while(bytes>Budget&&recent.Last is {} last){
                    recent.RemoveLast();bytes-=last.Value.size;last.Value.cached=null;
                }
            }
            return new Artwork(frames,bubbles,cost,Environment.TickCount64);
        }
    }
    static readonly WindowsPacks.Resource<Dictionary<string,Sheet>> sheets = new(_ =>
        AndroidPresentation.Data["sheets"]!.AsObject().ToDictionary(k=>k.Key,k=>new Sheet(k.Key,k.Value!)));
    internal static Dictionary<string,Sheet> Sheets => sheets.Value;
    sealed record VisualCue(Sheet Sheet,Point At,long Requested,int Delay,Brush? Tint,bool Mirror,string Key,bool Static){
        internal Point? Destination {get;init;}
        internal readonly Task<Artwork> Art=Sheet.Load();
        internal long Start=>Math.Max(Requested,Art.Result.LoadedAt)+Delay;
        internal long End=long.MaxValue; internal double Radius,ExpandFrom,ExpandTo;
    }
    sealed record Message(FormattedText Text,FormattedText Shadow,long Start,int Duration,int Lane,bool Foe,bool Pet,ImageSource? Icon,Point? Anchor,string Rim,double Offset);
    readonly List<VisualCue> clips=[];
    readonly List<(PathGeometry Path,int Phase,int Duration)> links=[];
    
    internal void Link(string name,Point from,Point to,int duration){
        int hash=0;foreach(char ch in name.ToLowerInvariant())hash=unchecked(31*hash+ch);
        var delta=to-from;double length=Math.Max(1,delta.Length);
        var bend=new Vector(-delta.Y,delta.X)/length*Math.Clamp(length*.12,10,34)*((hash&1)==0?1:-1);
        var curve=new BezierSegment(from+.34*delta+bend,from+.68*delta+bend,to,true);
        var path=new PathGeometry([new PathFigure(from,[curve],false)]);path.Freeze();
        links.Add((path,hash&int.MaxValue,Math.Max(650,duration)));timer.Start();
    }
    void DrawLinks(DrawingContext dc,long now){
        foreach(var link in links){
            foreach(var (color,width) in new[]{("BE141512",9d),("476F34",6d),("B85BCB",2.2)})
                dc.DrawGeometry(null,new Pen(Ink(color),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},link.Path);
            link.Path.GetPointAtFractionLength(1-(now+link.Phase)%link.Duration/(double)link.Duration,out var pos,out _);
            dc.DrawEllipse(Ink("7DB55FCD"),null,pos,7.5,7.5);dc.DrawEllipse(Ink("CDF591"),null,pos,3.2,3.2);
        }
    }
    readonly List<Message> messages=[];
    readonly HashSet<string> live=[];
    readonly DispatcherTimer timer=new(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(16)};
    int sequence;
    internal int TextCount=>messages.Count;
    internal int Effects=>clips.Count;
    internal CombatFeedback(){
        ClipToBounds=true;IsHitTestVisible=false;
        timer.Tick+=(_,_)=>Advance(Environment.TickCount64);
    }
    internal void Advance(long now){
        clips.RemoveAll(c=>c.End<=now||c.Art.IsFaulted||c.Key==""&&c.Art.IsCompletedSuccessfully&&now-c.Start>=(c.Destination!=null?420:1000*c.Sheet.Count/c.Sheet.Fps));
        messages.RemoveAll(m=>now-m.Start>=m.Duration);
        if(clips.Count+messages.Count+links.Count==0)timer.Stop();
        InvalidateVisual();
    }
    internal void Stop(){timer.Stop();messages.Clear();clips.Clear();links.Clear();live.Clear();InvalidateVisual();}
    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)=>null;
    static Brush Ink(string hex){
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));brush.Freeze();return brush;
    }
    internal void BeginSync(){live.Clear();links.Clear();}
    internal void EndSync(){if(clips.RemoveAll(c=>c.Key!=""&&!live.Contains(c.Key))>0)InvalidateVisual();}
    internal void Show(string name,Point at,bool mirror,string tint="",int delay=0,string key="",double duration=0,bool persistent=false,double radius=0,double expandFrom=0,double expandTo=0,Point? destination=null){
        if(!Sheets.TryGetValue(name,out var sheet))return;
        long now=Environment.TickCount64;
        if(key!=""){
            live.Add(key);
            var old=clips.FirstOrDefault(c=>c.Key==key);
            if(old!=null&&old.Sheet==sheet&&old.At==at){old.End=duration>0?now+(long)duration:long.MaxValue;return;}
            if(old!=null)clips.Remove(old);
        }
        if(!persistent){
            bool OneShot(VisualCue c)=>!c.Static&&(c.Key=="")==(key=="");
            if(clips.Count(OneShot)>=(key==""?16:24))clips.Remove(clips.First(OneShot));
        }
        clips.Add(new VisualCue(sheet,at,now,delay,tint.Length==6?Ink(tint):null,mirror,key,persistent){Destination=destination,Radius=radius,ExpandFrom=expandFrom,ExpandTo=expandTo,End=duration>0?now+(long)duration:long.MaxValue});
        timer.Start();
    }
    internal void Float(string label,string color,bool emphasis,JsonNode? p,int delay=0,ImageSource? icon=null,Point? anchor=null,string rim="FFB84C",double offset=0){
        if(p==null||label.Length==0)return;
        var face=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        FormattedText Text(Brush brush)=>new(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,icon!=null?12:emphasis?21:17,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxLineCount=1,MaxTextWidth=icon!=null?210:170,Trimming=TextTrimming.CharacterEllipsis};
        messages.Add(new(Text(Ink(color)),Text(Brushes.Black),Environment.TickCount64+delay,emphasis||icon!=null?1250:1050,icon!=null?0:sequence++%3,p.Str("team")=="enemies",p.Str("participantKind")=="class_pet",icon,anchor,rim,offset));
        timer.Start();
    }
    protected override void OnRender(DrawingContext dc){
        var now=Environment.TickCount64;
        DrawLinks(dc,now);
        foreach(var c in clips){
            if(!c.Art.IsCompletedSuccessfully||c.End<=now)continue;
            var s=c.Sheet;var elapsed=now-c.Start;
            var frames=c.Radius>0?c.Art.Result.Bubbles:c.Art.Result.Frames;
            if(elapsed<0||frames.Length==0)continue;
            int i=c.Destination!=null?(int)(elapsed*s.Count/420):(int)(elapsed*s.Fps/1000);
            double opacity=1;
            if(c.Radius>0){
                int phase=(int)(elapsed/96%10);i=7+Math.Min(phase,10-phase);
                opacity=(144+74*Math.Clamp(1-elapsed/450d,0,1)+14*Math.Sin(elapsed/320d))/255;
            }
            else if(c.Static){i=s.Count*3/5;opacity=(72+14*(1+Math.Sin(elapsed/720d)))/255;}
            else if(c.Key!=""){if(i>=s.End)i=s.Start+(i-s.Start)%Math.Max(1,s.End-s.Start);opacity=Math.Min(1,(c.End-now)/140d);}
            else {if(i>=s.Count)continue;opacity=Math.Min(1,(s.Count-i)/Math.Min(4d,s.Count));}
            var at=c.Destination is {} to?c.At+(to-c.At)*Math.Min(1,elapsed/420d):c.At;
            var frame=frames[i];var rect=new Rect(at.X-s.Size/2,at.Y+s.Offset-s.Size/2,s.Size,s.Size);
            if(c.ExpandTo>0){
                double finish=Math.Max(96,c.ExpandTo),start=Math.Max(42,finish*c.ExpandFrom);
                double size=finish-(finish-start)*Math.Pow(1-i/(double)Math.Max(1,s.Count-1),3);
                rect=new Rect(c.At.X-size/2,c.At.Y-size/2,size,size);
            }
            if(c.Radius>0){
                rect=new Rect(c.At.X-c.Radius,c.At.Y-c.Radius,c.Radius*2,c.Radius*2);
            }
            if(c.Mirror)dc.PushTransform(new ScaleTransform(-1,1,c.At.X,c.At.Y));
            void Draw(double strength){
                dc.PushOpacity(opacity*strength);
                if(c.Tint==null)dc.DrawImage(frame,rect);
                else{dc.PushOpacityMask(new ImageBrush(frame));dc.DrawRectangle(c.Tint,null,rect);dc.Pop();}
                dc.Pop();
            }
            if(c.Radius>0)Draw(1);else{Draw(.92);Draw(c.Static?.34:.46);}
            if(c.Mirror)dc.Pop();
        }
        var occupied=new List<Rect>();
        foreach(var m in messages){
            if(now<m.Start)continue;
            double t=.5-.5*Math.Cos(Math.PI*Math.Min(1,(now-m.Start)/(double)m.Duration));
            dc.PushOpacity(t);
            if(m.Icon!=null){
                double width=m.Text.Width+45,x=m.Foe?ActualWidth-width-74:m.Pet?126:78,y=ActualHeight-38-(m.Foe?126:160)-62*t+m.Offset;
                if(m.Anchor is {} at){x=Math.Clamp(at.X-width/2,0,Math.Max(0,ActualWidth-width));y=at.Y-19+12-38*t;}
                dc.DrawRoundedRectangle(Ink("E10C1215"),new Pen(Ink(m.Rim),1),new Rect(x,y,width,38),9,9);
                dc.DrawImage(m.Icon,new Rect(x+5,y+5,28,28));dc.DrawText(m.Text,new Point(x+38,y+19-m.Text.Height/2));
            }else{
                double x=(m.Foe?ActualWidth-252-m.Lane*4:(m.Pet?128:82)+m.Lane*4)+(170-m.Text.Width)/2;
                double y=ActualHeight-26-(m.Foe?105:152)-m.Lane*14+14-(84+5*m.Lane)*t-m.Text.Height/2+m.Offset;
                var bounds=new Rect(x,y,m.Text.Width,m.Text.Height);
                foreach(var other in occupied.OrderByDescending(o=>o.Top)){
                    if(bounds.IntersectsWith(other)){bounds.Y=other.Top-bounds.Height-2;y=bounds.Y;}
                }
                occupied.Add(bounds);
                dc.DrawText(m.Shadow,new Point(x+1,y+2));dc.DrawText(m.Text,new Point(x,y));
            }
            dc.Pop();
        }
    }
}
