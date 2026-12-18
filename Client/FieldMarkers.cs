using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    internal Action<JsonNode>? SelectEvent;
    internal Func<IEnumerable<Rect>>? HudObstacles;
    string pressedEvent="";
    internal static GeoPoint EventAnchor(JsonNode e)=>new(e.Num("anchorLatitude",double.NaN),e.Num("anchorLongitude",double.NaN));
    internal static bool IsBone(JsonNode e)=>e.Str("eventDefinitionId").Trim().Equals("world_event.minor.bone_rising.v1",StringComparison.OrdinalIgnoreCase);
    internal static string EventName(JsonNode e)=>string.IsNullOrWhiteSpace(e.Str("displayName"))?"World Event":e.Str("displayName");
    internal record Marker(JsonNode Row,bool Dungeon,bool Docked,Point Anchor,Point Center,Rect Label,Rect Hit);

    // Android's marker overlays clamp the projected anchor. Desktop has a
    // moveable chat panel and a larger radar. Share the final positions
    // between drawing and input, sliding crowded labels along the edges.
    internal List<Marker> Markers(){
        var list=new List<Marker>();
        if(Entrances.Length+FieldEvents.Length==0||ActualWidth<1||ActualHeight<1)return list;
        var blocked=HudObstacles?.Invoke().ToList()??[];
        double w=ActualWidth,bottom=MainWindow.DesktopHudFrame(catalog,"hud_bar",w,ActualHeight)?.Top??ActualHeight-78;
        if(DungeonTitle!="")blocked.Add(new Rect(w*.5-200,bottom-63,400,54));
        var focus=MapFocus();
        void Add(JsonNode row,bool dungeon,bool dock){
            var location=dungeon?Entrance(row):EventAnchor(row);
            if(!location.Valid)return;
            Point target=Project(location,focus);
            double width=dungeon?Math.Clamp(DungeonText("DUNGEON ENTRANCE",10.5,"#FFFFFF",true).Width+20,118,154):
                Math.Clamp(DungeonText(EventName(row).ToUpperInvariant(),10,"#FFFFFF",true).Width+24,92,156);
            double height=dungeon?24:26,pad=dock?8:dungeon?12:10;
            double above=dock?13:dungeon?18:43,below=dock?13:dungeon?49:9;
            double xMin=width/2+8,xMax=w-xMin,yMin=above+8,yMax=bottom-below-8;
            Point Clamp(double x,double y)=>new(xMax<xMin?w/2:Math.Clamp(x,xMin,xMax),yMax<yMin?ActualHeight/2:Math.Clamp(y,yMin,yMax));
            var center=dock?Clamp(w/2,yMax):Clamp(target.X,target.Y);
            Rect Area(Point p)=>new(p.X-width/2-pad,p.Y-above-pad,width+2*pad,above+below+2*pad);
            bool Free(Point p){
                // WPF counts a shared edge as an intersection. The dock hit
                // rectangle ends exactly at the top of the action bar.
                var r=Area(p);r.Inflate(-.01,-.01);
                return !blocked.Any(r.IntersectsWith);
            }
            if(!Free(center)){
                var xs=new List<double>{center.X};var ys=new List<double>{center.Y};
                foreach(var r in blocked){
                    xs.Add(r.Left-width/2-pad-1);xs.Add(r.Right+width/2+pad+1);
                    ys.Add(r.Top-below-pad-1);ys.Add(r.Bottom+above+pad+1);
                }
                // Prefer the same edge even if the nearest free spot is inland.
                bool leftRight=target.X<xMin||target.X>xMax,topBottom=target.Y<yMin||target.Y>yMax;
                double cost=double.MaxValue;
                var best=center;
                foreach(double x in xs)foreach(double y in ys){
                    var p=Clamp(x,y);var d=p-center;
                    double score=d.LengthSquared;
                    if(dock?d.X!=0:(leftRight||topBottom)&&!(leftRight&&d.X==0||topBottom&&d.Y==0))score+=w*w+bottom*bottom;
                    if(score>=cost||!Free(p))continue;
                    cost=score;best=p;
                }
                center=best;
            }
            var label=new Rect(center.X-width/2,center.Y+(dungeon?25:-above),width,height);
            var hit=Area(center);
            list.Add(new(row,dungeon,dock,target,center,label,hit));blocked.Add(hit);
        }
        // Reserve the action-bar dock before fitting the off-screen labels.
        var docked=FieldEvents.Where(row=>Position.Distance(EventAnchor(row))<=row.Num("fogRadiusMeters",45)).ToArray();
        foreach(var row in docked)Add(row,false,true);
        foreach(var row in Entrances)Add(row,true,false);
        foreach(var row in FieldEvents)if(!docked.Contains(row))Add(row,false,false);
        return list;
    }

    JsonNode? HitEvent(Point p)=>Markers().LastOrDefault(m=>!m.Dungeon&&m.Hit.Contains(p))?.Row;
    void DrawEventMarker(DrawingContext dc,Marker m){
        var p=m.Center;var r=m.Label;
        bool bone=IsBone(m.Row);
        var pen=new Pen(UiCatalog.Brush(null,"",bone?"#DBD3EB":"#E0F1B2"),2);
        if(!m.Docked){
            var direction=m.Anchor-p;
            if(direction.Length>.01){
                direction.Normalize();dc.DrawLine(pen,p+direction*11,p+direction*17);
            }
            dc.PushTransform(new TranslateTransform(p.X,p.Y));
            dc.DrawGeometry(UiCatalog.Brush(null,"",bone?"#695689":"#58BC6F"),pen,Geometry.Parse("M0,-9 L9,0 0,9 -9,0 Z"));
            dc.Pop();
        }
        dc.DrawRoundedRectangle(UiCatalog.Brush(null,"",bone?"#E4261F34":"#E2182E22"),
            new Pen(UiCatalog.Brush(null,"",bone?"#E09A84B8":"#DC8ED390"),1),r,8,8);
        var text=DungeonText(EventName(m.Row).ToUpperInvariant(),10,"#FFFFFF",true);
        text.MaxTextWidth=r.Width-8;text.MaxLineCount=1;text.Trimming=TextTrimming.CharacterEllipsis;text.TextAlignment=TextAlignment.Center;
        dc.DrawText(text,new Point(r.Left+4,r.Top+(r.Height-text.Height)/2));
    }
}
