using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed record GatherSite(string Id,string Definition,string Name,GeoPoint Point,double Radius,string Profession,
    bool Rock,bool Available,bool ServerRange,DateTimeOffset? Until,string Item,string ItemName,int Quantity)
{
    internal bool Mining=>Profession=="mining";
    internal bool Cooling(DateTimeOffset now)=>Until>now;
    internal bool Ready(DateTimeOffset now)=>Until.HasValue?!Cooling(now):Available;
    internal double Distance(GeoPoint position){
        const double radians=Math.PI/180;
        var a=Math.Pow(Math.Sin((Point.Latitude-position.Latitude)*radians/2),2)+
            Math.Cos(position.Latitude*radians)*Math.Cos(Point.Latitude*radians)*Math.Pow(Math.Sin((Point.Longitude-position.Longitude)*radians/2),2);
        return 12_742_000*Math.Asin(Math.Sqrt(Math.Clamp(a,0,1)));
    }
    internal bool InReach(GeoPoint position)=>position.Valid&&(ServerRange||Distance(position)<=Radius);
    internal string TimeLeft(DateTimeOffset now){
        long s=Math.Max(1,Until!.Value.ToUnixTimeSeconds()-now.ToUnixTimeSeconds());
        return s>=60?$"{(s+59)/60}m":$"{s}s";
    }
    internal static IEnumerable<GatherSite> Parse(JsonNode data){
        foreach(var n in data.Rows("resources")){
            string id=n.Str("resourceSpawnId"),key=n.Str("resourceDefinitionId").ToLowerInvariant(),art=n.Str("markerAssetKey").ToLowerInvariant();
            var p=new GeoPoint(n.Num("latitude",double.NaN),n.Num("longitude",double.NaN));
            if(!p.Valid||id==""||n.Num("interactionRadiusMeters")<=0)continue;
            string profession=n.Str("professionId").Trim().ToLowerInvariant();
            bool rock=key=="copper_ore_vein"||art.Contains("copper_ore")||art.Contains("ore_vein");
            if(profession==""){
                if(rock||key.EndsWith("_ore_vein")||key.EndsWith("_deposit")||art.Contains("ore_deposit"))profession="mining";
                else if(key.EndsWith("_herb_patch")||art.Contains("herb_patch"))profession="herbalism";
            }
            if(profession is not ("herbalism" or "mining"))continue;
            string item=n.Str("rewardItemDefinitionId");
            yield return new(id,key,n.Str("name"),p,n.Num("interactionRadiusMeters"),profession,rock,n.Bool("isAvailable",true),
                n.Bool("isInRange"),DateTimeOffset.TryParse(n.Str("availableAt"),out var until)?until:null,
                item,n.Str("rewardItemName",item),n.Int("rewardQuantity"));
        }
    }
}

internal sealed partial class WorldMap
{
    internal GatherSite[] Sites=[];
    internal HashSet<string> Learned=new(StringComparer.OrdinalIgnoreCase);
    internal string[] Objectives=[];
    internal readonly Dictionary<string,GatherRequest> PendingSites=new();
    internal string DetailsSite="",PresenceStatus="";
    internal bool GatherBusy,HideSites;
    internal DateTimeOffset GatherNow=>(DateTimeOffset.UtcNow+GatherClock);
    internal TimeSpan GatherClock;
    internal bool ShowSites=>!HideSites&&!Spectral&&!dungeonZoom&&!InVillagePhase;
    internal GatherSite? SelectedSite=>selected is {kind:"resource"} s?Site(s.id):null;
    internal GatherSite? Site(string id)=>ShowSites?Sites.FirstOrDefault(s=>s.Id==id):null;
    internal static WorldActor GatherMarker(GatherSite s)=>new(s.Name,s.Point,"resource",s.Id);
    WorldActor? HitSite(Point point){
        if(!ShowSites||Sites.Length==0)return null;
        var center=MapFocus();
        var hit=Sites.MinBy(s=>(point-Project(s.Point,center)).LengthSquared);
        return hit==null||(point-Project(hit.Point,center)).Length>24*1.22?null:GatherMarker(hit);
    }
    internal IReadOnlyList<MapAction> SiteActions(GatherSite s){
        bool recover=PendingSites.ContainsKey(s.Id),cooling=s.Cooling(GatherNow),inRange=s.InReach(Position);
        string status=GatherBusy?"Gathering":cooling?"Cooling Down":!s.Ready(GatherNow)?"Unavailable":!inRange?"Move Closer":"Gather";
        return [new("details",DetailsSite==s.Id?"Hide Details":"Details",true),
            recover?new("recover",GatherBusy?"Recovering":"Recover",!GatherBusy):
            new("gather",status,!GatherBusy&&s.Ready(GatherNow)&&inRange),new("close","Close",true)];
    }
    internal IEnumerable<(GatherSite Site,bool Focus)> Contacts(){
        if(!ShowSites||Learned.Count==0)yield break;
        var now=GatherNow;
        var nearby=Sites.Where(s=>Learned.Contains(s.Profession)&&s.Distance(Position)<=500)
            .OrderBy(s=>s.Distance(Position)).ToArray();
        var targets=Objectives.Select(k=>nearby.Where(s=>s.Definition.Equals(k,StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s=>s.Ready(now)).FirstOrDefault()).ToHashSet();
        int count=0;
        foreach(var s in nearby){
            bool focus=selected?.id==s.Id||targets.Contains(s);
            if(count++<10||focus)yield return (s,focus);
        }
    }
    internal void DrawResourcesOnRadar(DrawingContext dc,Point center,double radius){
        foreach(var (s,focus) in Contacts()){
            var d=s.Distance(Position);
            bool outer=d>250;
            double scale=radius*(outer?.91/d:1/250d);
            var p=center+new Vector(Math.IEEERemainder(s.Point.Longitude-Position.Longitude,360)*111320*Math.Cos(Position.Latitude*Math.PI/180),
                (Position.Latitude-s.Point.Latitude)*111320)*scale;
            DrawRadarNode(dc,catalog,s.Rock?"fantasy_rocks_tall_01":"hud_gui_resource_leaf",p,focus,outer,s.Ready(GatherNow));
        }
    }
    internal static void DrawRadarNode(DrawingContext dc,UiCatalog catalog,string icon,Point p,bool focus,bool outer,bool ready){
        double size=focus?24:outer?15:18;
        dc.PushOpacity(!ready?110/255d:outer?175/255d:1);
        dc.DrawImage(catalog.Art(icon),new Rect(p.X-size/2,p.Y-size/2,size,size));
        dc.Pop();
        if(focus)dc.DrawEllipse(null,new Pen(Brushes.Gold,1.5),p,size*.66,size*.66);
        if(outer)dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromArgb(210,255,207,104)),1.5),p,size*.78,size*.78);
    }
    void DrawSites(DrawingContext dc,Point center){
        if(!ShowSites||Sites.Length==0)return;
        var now=GatherNow;
        foreach(var s in Sites.OrderBy(s=>s.Id==selected?.id)){
            var p=Project(s.Point,center);
            if(p.X< -40||p.X>ActualWidth+40||p.Y< -40||p.Y>ActualHeight+40)continue;
            bool active=s.Id==selected?.id,cooling=s.Cooling(now),pending=GatherBusy&&PendingSites.ContainsKey(s.Id),near=s.InReach(Position);
            double r=active?31:24;
            var glow=cooling||pending?Color.FromArgb(80,90,96,92):near?Color.FromArgb(125,246,214,83):Color.FromArgb(105,111,190,91);
            dc.DrawEllipse(new SolidColorBrush(glow),null,p,r+9,r+9);
            if(active)dc.DrawEllipse(null,new Pen(!pending&&near&&s.Ready(now)?Brushes.Goldenrod:Brushes.DarkOliveGreen,3),p,r+5,r+5);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(120,31,45,28)),null,new Point(p.X,p.Y+r*.615),r*.72,r*.165);
            if(s.Rock){
                dc.PushOpacity(cooling?.49:1);
                dc.DrawImage(catalog.Art("fantasy_rocks_tall_01"),new Rect(p.X-r*1.22,p.Y-r*.96,r*2.44,r*1.92));dc.Pop();
            }else{
                dc.DrawLine(new Pen(Brushes.DarkOliveGreen,3),new(p.X,p.Y+r*.45),new(p.X,p.Y-r*.38));
                var ink=new SolidColorBrush(cooling?Color.FromRgb(112,124,112):Color.FromRgb(72,154,69));
                void Leaf(double dx,double dy,double len,double angle){
                    var middle=p+new Vector(dx*r,dy*r);
                    var v=new Vector(Math.Cos(angle*Math.PI/180),Math.Sin(angle*Math.PI/180))*len*r;
                    var side=new Vector(-v.Y,v.X)*.28;
                    var path=new StreamGeometry();
                    using(var ctx=path.Open()){
                        ctx.BeginFigure(middle-v*.45,true,true);
                        ctx.QuadraticBezierTo(middle+side,middle+v*.55,true,true);
                        ctx.QuadraticBezierTo(middle-side,middle-v*.45,true,true);
                    }
                    dc.DrawGeometry(ink,null,path);
                }
                Leaf(-.08,-.03,.62,-34);Leaf(.08,-.13,.58,35);Leaf(0,-.31,.52,2);
            }
            void Caption(string value,double y,Brush color){
                var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"),color==Brushes.White?12:11,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                // Keep the whole name inside the radial opening, including a long translated name.
                double scale=Math.Min(1,80/Math.Max(1,text.Width));
                dc.PushTransform(new ScaleTransform(scale,scale,p.X,y));
                dc.DrawText(text,new Point(p.X-text.Width/2,y-text.Height/2));
                dc.Pop();
            }
            if(pending||cooling){
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(155,50,57,54)),null,p,r+1,r+1);
                Caption(pending?"·":s.TimeLeft(now),p.Y,Brushes.White);
            }
            if(active)Caption(s.Name,p.Y+r+6,new SolidColorBrush(Color.FromRgb(25,48,29)));
        }
    }
}
