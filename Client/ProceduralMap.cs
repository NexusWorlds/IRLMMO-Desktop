using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    internal JsonNode[] Entrances=[];
    internal Action<JsonNode>? SelectEntrance;
    JsonNode? definition;
    internal JsonNode? DungeonDefinition {
        get=>definition;
        set{definition=value;dungeonDrawing=null;}
    }
    internal JsonNode? DungeonProgress,DungeonRecovery;
    internal string DungeonTitle="",DungeonError="";
    internal bool DungeonPaused;
    internal Action<bool>? DungeonLockChanged;
    bool dungeonZoom;
    string pressedEntrance="";
    internal void SetDungeonZoom(bool locked,bool reset=false){
        if(locked==dungeonZoom&&!reset)return;
        dungeonZoom=false;
        ChangeZoom((locked?20:18)-Zoom);
        dungeonZoom=locked;
        RefreshActorPositions(Environment.TickCount64);
        if(selected is {kind:"creature"} key&&FindActor("creature",key.id)==null)ClearSelection();
        DungeonLockChanged?.Invoke(locked);
    }
    internal static GeoPoint Entrance(JsonNode? row)=>new(row.Num("entranceLatitude",double.NaN),row.Num("entranceLongitude",double.NaN));
    static GeoPoint Coordinate(JsonNode? row)=>new(row.Num("latitude",double.NaN),row.Num("longitude",double.NaN));
    FormattedText DungeonText(string text,double size,string color,bool bold=false)=>new(text,CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,new Typeface(new FontFamily("Roboto, Arial"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),
        size,UiCatalog.Brush(null,"",color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
    // Same geometry for hit testing and drawing, even when pinned to an edge.
    internal (Point Center,Rect Label,Rect Hit) EntranceBounds(JsonNode row){
        var m=Markers().First(m=>m.Dungeon&&m.Row==row);
        return(m.Center,m.Label,m.Hit);
    }
    JsonNode? HitEntrance(Point point)=>Markers().LastOrDefault(m=>m.Dungeon&&m.Hit.Contains(point))?.Row;
    void DrawEntrances(DrawingContext dc){
        foreach(var m in Markers()){
            if(!m.Dungeon){DrawEventMarker(dc,m);continue;}
            var p=m.Center;var label=m.Label;
            var gold=UiCatalog.Brush(null,"","#ECBC47");
            var direction=m.Anchor-p;
            if(direction.Length>0){
                direction.Normalize();dc.DrawLine(new Pen(gold,2),p+direction*21,p+direction*28);
            }
            dc.DrawEllipse(UiCatalog.Brush(null,"","#69ECBC47"),null,p,24,24);
            dc.PushTransform(new TranslateTransform(p.X,p.Y));
            dc.DrawGeometry(UiCatalog.Brush(null,"","#362D45"),new Pen(gold,2.5),Geometry.Parse("M0,-18 L18,0 0,18 -18,0 Z"));
            dc.DrawRoundedRectangle(UiCatalog.Brush(null,"","#121119"),null,new Rect(-5.4,-1.8,10.8,10.44),5,5);
            dc.DrawGeometry(null,new Pen(UiCatalog.Brush(null,"","#F4E2B2"),3),Geometry.Parse("M-7.74,8.64 L-7.74,-1.08 C-7.74,-7.56 7.74,-7.56 7.74,-1.08 L7.74,8.64"));
            dc.Pop();
            dc.DrawRoundedRectangle(UiCatalog.Brush(null,"","#E81D1926"),new Pen(UiCatalog.Brush(null,"","#CEA23B"),1.5),label,7,7);
            var caption=DungeonText("DUNGEON ENTRANCE",10.5,"#FFFFFF",true);
            dc.DrawText(caption,new Point(p.X-caption.Width/2,label.Top+(24-caption.Height)/2));
        }
    }
    // Authoritative WGS84 rings, including holes. Never infer a connection
    // between room centers or fill a missing passage from local geometry.
    void DrawDungeonFloor(DrawingContext dc,Point focus){
        if(!dungeonZoom||DungeonDefinition==null)return;
        dungeonDrawing??=BuildFloor(DungeonDefinition);
        var offset=Project(drawingOrigin,focus);
        dc.PushTransform(new TranslateTransform(offset.X,offset.Y));
        dc.DrawDrawing(dungeonDrawing);dc.Pop();
    }
    void DrawDungeonStatus(DrawingContext dc,Point focus){
        if(!dungeonZoom||DungeonTitle=="")return;
        var point=Coordinate(DungeonRecovery);
        if(point.Valid){
            var p=Project(point,focus);var pen=new Pen(Brushes.White,3);
            dc.DrawEllipse(UiCatalog.Brush(null,"","#EEC75936"),pen,p,20,20);
            dc.DrawLine(pen,p-new Vector(11,0),p+new Vector(11,0));
            dc.DrawLine(pen,p-new Vector(0,11),p+new Vector(0,11));
            if(DungeonRecovery.At("radiusMeters")!=null){
                var lines=new[]{
                    DungeonText("RECOVERY ENTRANCE \u00b7 SERVER",11,"#FFFFFF",true),
                    DungeonText($"Return within {(int)DungeonRecovery.Num("radiusMeters")} m",8,"#D6DAE6"),
                    DungeonText("Participation paused",9,"#FFE79F",true)
                };
                double half=lines.Max(line=>line.Width)/2+7,top=p.Y-27-42;
                dc.DrawRoundedRectangle(UiCatalog.Brush(null,"","#CD141319"),null,new Rect(p.X-half,top,half*2,42),7,7);
                double baseline=top+4+lines[0].Baseline;
                foreach(var line in lines){
                    dc.DrawText(line,new Point(p.X-line.Width/2,baseline-line.Baseline));
                    baseline+=line==lines[0]?13:10;
                }
            }
        }
        var progress=DungeonProgress;
        string message=DungeonPaused?"PAUSED · Return to dungeon entrance · Progression/credit retained":
            DungeonError!=""?DungeonError:DungeonDefinition==null?"Loading dungeon presentation...":
            progress==null?"Final boss: awaiting Server progression":
            $"Final boss: {(progress.Bool("canChallengeFinalBoss")?"READY":"LOCKED")} · Required credit {progress.Int("requiredBeforeFinalBossCreditedCount")}/{progress.Int("requiredBeforeFinalBossCount")}";
        var title=DungeonText(DungeonTitle,12,"#FFE6A5",true);
        var detail=DungeonText(message,10,"#FFFFFF");
        double width=Math.Min(Math.Max(title.Width,detail.Width),ActualWidth*.86)+24;
        double y=(MainWindow.DesktopHudFrame(catalog,"hud_bar",ActualWidth,ActualHeight)?.Top??ActualHeight-78)-62;
        dc.DrawRoundedRectangle(UiCatalog.Brush(null,"","#E619171E"),new Pen(UiCatalog.Brush(null,"","#9A7F4C"),1),
            new Rect((ActualWidth-width)/2,y,width,52),10,10);
        foreach(var text in new[]{title,detail}){
            text.MaxTextWidth=width-20;text.MaxLineCount=1;text.Trimming=TextTrimming.CharacterEllipsis;text.TextAlignment=TextAlignment.Center;
            dc.DrawText(text,new Point((ActualWidth-text.MaxTextWidth)/2,y+(text==title?9:29)));
        }
    }
}
