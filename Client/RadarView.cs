using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed class RadarView : FrameworkElement
{
    internal WorldMap? World;
    public GeoPoint Position { get; set; }
    public IReadOnlyList<WorldActor> Actors { get; set; } = [];
    // The desktop has a dedicated square radar frame, so leave only the
    // small margin needed for its outline instead of double-padding the map.
    internal static double PlotRadius(double width,double height)=>Math.Max(0,Math.Min(width,height)/2-2);
    protected override void OnRender(DrawingContext dc)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = PlotRadius(ActualWidth,ActualHeight);
        DrawCompass(dc,center,r,VisualTreeHelper.GetDpi(this).PixelsPerDip,DrawContacts);
    }
    private void DrawContacts(DrawingContext dc,Point center,double r)
    {
        World?.DrawResourcesOnRadar(dc,center,r);
        foreach (var actor in Actors)
        {
            var north = (actor.Point.Latitude - Position.Latitude) * 111_320;
            var east = Math.IEEERemainder(actor.Point.Longitude - Position.Longitude, 360) * 111_320 * Math.Cos(Position.Latitude*Math.PI/180);
            if(actor.Keeper is {} keeper){
                var length=Math.Sqrt(north*north+east*east);
                double scale=(r-6)/Math.Max(250,length);
                var dot=new Point(center.X+east*scale,center.Y-north*scale);
                dc.DrawEllipse(keeper.Ready?Brushes.Gold:Brushes.MediumPurple,new Pen(Brushes.Lavender,1.2),dot,5,5);
                continue;
            }
            if (Math.Sqrt(north*north + east*east) >= 200) continue;
            var point = new Point(center.X + east*r/200, center.Y - north*r/200);
            DrawActorDot(dc,actor.Kind,point);
        }
    }
    internal static void DrawActorDot(DrawingContext dc,string kind,Point point)=>
        dc.DrawEllipse(kind=="npc"?Brushes.Goldenrod:kind=="player"?Brushes.LightSkyBlue:Brushes.IndianRed,null,point,3.5,3.5);

    internal static void DrawCompass(DrawingContext dc,Point center,double r,double dpi,Action<DrawingContext,Point,double> drawContacts)
    {
        if(r<2)return;
        var ring = new Pen(new SolidColorBrush(Color.FromRgb(172,139,77)), 1);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(31,50,40)), ring, center, r, r);
        dc.DrawEllipse(null, new Pen(Brushes.DarkSlateGray, .8), center, r / 2, r / 2);
        dc.DrawLine(new Pen(Brushes.DarkSlateGray, .8), new Point(center.X-r, center.Y), new Point(center.X+r, center.Y));
        dc.DrawLine(new Pen(Brushes.DarkSlateGray, .8), new Point(center.X, center.Y-r), new Point(center.X, center.Y+r));
        dc.PushClip(new EllipseGeometry(center,r,r));
        drawContacts(dc,center,r);
        dc.DrawEllipse(Brushes.LightSkyBlue, new Pen(Brushes.White, 1), center, 4, 4);
        dc.Pop();
        var text = new FormattedText("N", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.Wheat, dpi);
        dc.DrawText(text, new Point(center.X-text.Width/2, center.Y-r+3));
    }
}
