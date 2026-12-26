using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    readonly Dictionary<string,(string Text,long Start,long End)> bubbles=new(StringComparer.OrdinalIgnoreCase);
    internal void Say(string id,string message,bool indoor=false){
        if(string.IsNullOrWhiteSpace(message)||!indoor&&id!=""&&FindActor("player",id)==null)return;
        var text=string.Concat(message.EnumerateRunes().Take(120).Select(r=>r.ToString()));
        long now=Environment.TickCount64;
        bubbles[id]=(text,now,now+6000+1000*((text.EnumerateRunes().Count()+29)/30));InvalidateVisual();
    }
    internal void DrawBubble(DrawingContext dc,string id,Point foot,double top){
        if(!bubbles.TryGetValue(id,out var b))return;
        var now=Environment.TickCount64;
        if(now>=b.End+120){bubbles.Remove(id);return;}
        PaintSpeech(dc,b.Text,foot,top-PlateExtra(id),now,b.Start,b.End,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
    // LocalChatSpeechBubbleView and MerrickSpeechPlacement share one drawable.
    internal static void PaintSpeech(DrawingContext dc,string line,Point foot,double top,long now,long start,long end,double dpi,double viewportWidth=0,double viewportHeight=0){
        bool staff=viewportWidth>0;
        double max=staff?222:148;
        var text=new FormattedText(line,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Roboto, Arial"),11.5,
            UiCatalog.Brush(null,"","#2D241C"),dpi){MaxTextWidth=max-20,MaxLineCount=staff?5:2,Trimming=TextTrimming.CharacterEllipsis};
        double w=Math.Clamp(Math.Ceiling(text.Width)+20,52,max);
        text.MaxTextWidth=w-20;text.TextAlignment=TextAlignment.Center;
        double h=Math.Max(34,Math.Ceiling(text.Height)+18),y=top-h-2;
        bool below=staff&&y<76&&foot.Y+h<viewportHeight;
        if(below)y=foot.Y;
        double x=foot.X-w/2;
        if(staff)x=Math.Clamp(x,0,Math.Max(0,viewportWidth-w));
        double show=Math.Clamp((now-start)/140d,0,1),hide=Math.Clamp((now-end)/120d,0,1);
        dc.PushOpacity(show*(1-hide));dc.PushTransform(new TranslateTransform(x,y+(1-show)*4-hide*2));
        if(below)dc.PushTransform(new ScaleTransform(1,-1,0,h/2));
        double tail=Math.Clamp(foot.X-x,22,w-22);
        var body=new RectangleGeometry(new Rect(3,3,w-6,h-14),12,12);
        var pointer=new StreamGeometry();
        using(var pen=pointer.Open()){
            pen.BeginFigure(new Point(tail-7,h-13),true,true);pen.LineTo(new Point(tail,h-3),true,false);pen.LineTo(new Point(tail+7,h-13),true,false);
        }
        var shape=new CombinedGeometry(GeometryCombineMode.Union,body,pointer);
        dc.PushTransform(new TranslateTransform(0,2));dc.DrawGeometry(UiCatalog.Brush(null,"","#4419130D"),null,shape);dc.Pop();
        dc.DrawGeometry(UiCatalog.Brush(null,"","#FFF9E5"),new Pen(UiCatalog.Brush(null,"","#5B432D"),1.5){LineJoin=PenLineJoin.Round},shape);
        dc.DrawLine(new Pen(UiCatalog.Brush(null,"","#96FFFFFF"),1),new Point(15,5),new Point(w-15,5));
        if(below)dc.Pop();
        dc.DrawText(text,new Point(10,(h-text.Height)/2+(below?3:-3)));
        dc.Pop();dc.Pop();
    }
}
