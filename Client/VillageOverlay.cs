using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed record HomeMarker(string Id,string Name,GeoPoint Point,bool Own,bool Available=false,bool Full=false)
{
    public static IReadOnlyList<HomeMarker> ParseList(JsonNode? response)
    {
        var list=response.At("visits")??response;
        return list.Rows("homes").Where(n=>n.Str("homeId").Length>0&&n.Str("instanceId").Length>0&&n.Str("ownerCharacterId").Length>0&&n.At("anchorLatitude")!=null&&n.At("anchorLongitude")!=null)
            .Select(n=>new HomeMarker(n.Str("homeId"),n.Str("ownerDisplayName","Adventurer"),new(n.Num("anchorLatitude",double.NaN),n.Num("anchorLongitude",double.NaN)),false,n.Bool("entryAvailable"),n.Int("currentOccupants")>=n.Int("maximumOccupants",5))).Where(m=>m.Point.Valid).ToArray();
    }
}
internal sealed record VillagePlot(string Kind,string Key,string Role,GeoPoint Center,GeoPoint WidthCorner,GeoPoint DepthCorner,string? Art,string? Label);
internal sealed class VillageOverlay
{
    public GeoPoint Origin {get;}
    public string Id {get;}
    public long Version {get;private init;}
    internal GeoPoint? Dummy {get;private init;}
    public string HomeId {get;private init;}="";
    internal Vector LocalDelta(double east,double north){
        double t=heading*Math.PI/180,n=t+(left?-1:1)*Math.PI/2;
        return new Vector(100*(Math.Sin(t)*east+Math.Cos(t)*north),100*(Math.Sin(n)*east+Math.Cos(n)*north));
    }
    internal Point Local(GeoPoint p)=>(Point)LocalDelta(Math.IEEERemainder(p.Longitude-Origin.Longitude,360)*111320*Math.Cos(Origin.Latitude*Math.PI/180),(p.Latitude-Origin.Latitude)*111320);
    private readonly double heading;private readonly bool left;
    public GeoPoint At(double x,double y)=>ToGeo(Origin,heading,left,x,y);
    public bool ServerBrambleActive {get;set;}
    public GeoPoint[] Road {get;}
    public GeoPoint[] Boundary {get;}
    public VillagePlot[] Plots {get;}
    private VillageOverlay(string id,GeoPoint origin,double bearing,bool isLeft,GeoPoint[] road,GeoPoint[] boundary,VillagePlot[] plots){Id=id;Origin=origin;heading=bearing;left=isLeft;Road=road;Boundary=boundary;Plots=plots;}
    internal static GeoPoint ToGeo(GeoPoint origin,double bearing,bool left,double xCm,double yCm)
    {
        // PlayerVillageCoordinatePolicy: x along the source road, y away from
        // the road on the server-selected side. Units are centimetres.
        var tangent=bearing*Math.PI/180;var normal=tangent+(left?-1:1)*Math.PI/2;
        var east=(Math.Sin(tangent)*xCm+Math.Sin(normal)*yCm)/100;
        var north=(Math.Cos(tangent)*xCm+Math.Cos(normal)*yCm)/100;
        return new(origin.Latitude+north/111320,origin.Longitude+east/Math.Max(1,111320*Math.Cos(origin.Latitude*Math.PI/180)));
    }
    public static VillageOverlay? Parse(JsonNode? village)
    {
        // The private village is only materialized on the map after the
        // server's Bramble/Home founding/reveal lifecycle is complete.
        if(village.Str("status")!="planned"||!village.Str("revealState").Equals("revealed",StringComparison.OrdinalIgnoreCase))return null;
        var origin=new GeoPoint(village.Num("roadOriginLatitude",double.NaN),village.Num("roadOriginLongitude",double.NaN));var heading=village.Num("roadBearingDegrees",double.NaN);
        if(!origin.Valid||!double.IsFinite(heading))return null;
        bool left=village.Str("roadSide").Equals("left",StringComparison.OrdinalIgnoreCase);
        GeoPoint At(double x,double y)=>ToGeo(origin,heading,left,x,y);
        GeoPoint[] Polygon(string key)
        {
            try{var array=village.At(key) is JsonArray a?a:JsonNode.Parse(village.Str(key,"[]")) as JsonArray;return (array??new JsonArray()).OfType<JsonArray>().Where(p=>p.Count>=2).Select(p=>double.TryParse(p[0]?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var x)&&double.TryParse(p[1]?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var y)?At(x,y):new GeoPoint(double.NaN,double.NaN)).Where(p=>p.Valid).ToArray();}catch{return [];}
        }
        var plots=new List<VillagePlot>();
        foreach(var p in village.Rows("plots"))
        {
            var kind=p.Str("plotKind");if(kind=="route_anchor")continue;var key=p.Str("plotKey");var role=p.Str("serviceRole");double x=p.Num("localXCm"),y=p.Num("localYCm"),w=p.Num("widthCm")/2,h=p.Num("depthCm")/2;
            var center=At(x,y);var xc=At(x+w,y);var yc=At(x,y+h);if(!center.Valid||!xc.Valid||!yc.Valid)continue;
            plots.Add(new(kind,key,role,center,xc,yc,ArtKey(kind,role,key),Label(kind,role,key)));
        }
        return new(village.Str("villageId"),origin,heading,left,Polygon("roadCorridorJson"),Polygon("movementPolygonJson"),plots.ToArray()){Dummy=TrainingDummy.Anchor(village,At),Version=village.Long("stateVersion",0),HomeId=village.Str("homeId")};
    }
    static string? ArtKey(string kind,string role,string key)
    {
        if(kind=="home")return "village_building_home_starter_v1";
        if(role=="story_guide")return "bramble_guide_v1";
        if(kind=="residential_building"||role=="residence"){int hash=0;foreach(char c in key)hash=unchecked(hash*31+c);return $"village_building_residence_{(hash&int.MaxValue)%7+1:00}_v1";}
        string? art=role switch{"blacksmith_repair_placeholder"=>"blacksmith","furniture_vendor"=>"furniture","general_goods_vendor"=>"general_goods","basic_equipment_vendor"=>"basic_equipment","auctioneer_placeholder" or "auction_house_placeholder"=>"auction_house","profession_trainers_placeholder"=>"profession_hall","tailoring_profession_building" or "tailor_vendor" or "tailor_shop_placeholder" or "tailoring_vendor_placeholder"=>"tailor","leatherworking_profession_building"=>"leatherworking","alchemy_profession_building"=>"alchemy",_=>kind=="service_building"?"general_goods":null};
        return art==null?null:"village_building_"+art+"_v1";
    }
    internal static (string? Key,bool Right) Scenery(string village,VillagePlot plot,bool winter)
    {
        bool home=plot.Kind=="home";
        if(plot.Role=="story_guide"||(!home&&plot.Kind!="residential_building"&&plot.Role!="residence"))return (null,false);
        int seed=0;
        foreach(char c in village+"|"+plot.Key)seed=unchecked(seed*31+c);
        seed&=int.MaxValue;
        int index=home?(winter?0:1):seed%8;
        string? key=index>=6?null:winter?$"fantasy_frostlight_prop_{index}":$"fantasy_village_prop_{index}";
        return (key,(seed&1)==1);
    }
    static string? Label(string kind,string role,string key)
    {
        if(kind is "home" or "residential_building"||role=="residence")return null;
        return role switch{"story_guide"=>"Bramble","furniture_vendor"=>"Furniture","general_goods_vendor"=>"General Goods","basic_equipment_vendor"=>"Basic Equipment","auctioneer_placeholder" or "auction_house_placeholder"=>"Auction House","profession_trainers_placeholder"=>"Profession / Class Hall","blacksmith_repair_placeholder"=>"Blacksmith","tailoring_profession_building"=>"Tailoring","tailor_vendor" or "tailor_shop_placeholder" or "tailoring_vendor_placeholder"=>"Tailor","leatherworking_profession_building"=>"Leatherworking","alchemy_profession_building"=>"Alchemy",_=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key.Replace('_',' '))};
    }
    static double HalfHeight(VillagePlot plot,Point center,Func<GeoPoint,Point> project) =>
        Math.Max((project(plot.DepthCorner)-center).Length,plot.Kind switch{"home"=>35,"service_building"=>28,"residential_building"=>27,_=>22});

    // Buildings are bottom-aligned in their projected plot, regardless of bearing.
    internal Rect? HomeBadgeBounds(Func<GeoPoint,Point> project)
    {
        if(Plots.FirstOrDefault(plot=>plot.Kind=="home") is not {} house)return null;
        var center=project(house.Center);
        return new Rect(center.X-28,center.Y+HalfHeight(house,center,project)+4,56,74);
    }
    public void Draw(DrawingContext dc,UiCatalog catalog,Func<GeoPoint,Point> project,double viewWidth,double viewHeight,Rect? homeBadge=null,SeasonScene? season=null)
    {
        var occupied=new List<Rect>();
        if(homeBadge is {} badge)occupied.Add(badge);
        foreach(var plot in Plots)
        {
            var p=project(plot.Center);if(p.X<-240||p.X>viewWidth+240||p.Y<-240||p.Y>viewHeight+240)continue;
            bool bramble=plot.Role=="story_guide";if(bramble&&ServerBrambleActive)continue;
            bool winter=!bramble&&season?.SnowCover("world")==true;
            var image=plot.Art==null?null:
                (bramble?null:season?.Art.GetValueOrDefault(plot.Art))
                ??(winter?catalog.Art(plot.Art.Replace("village_building_","fantasy_frostlight_",StringComparison.Ordinal)):null)
                ??catalog.Art(plot.Art);
            double hw=Math.Max((project(plot.WidthCorner)-p).Length,plot.Kind switch{"home"=>44,"service_building"=>36,"residential_building"=>34,_=>27});
            double hh=HalfHeight(plot,p,project);
            var rect=bramble?new Rect(p.X-46,p.Y+64-82.8+5,92.3,82.8):new Rect(p.X-hw,p.Y-hh,hw*2,hh*2);
            if(bramble){dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90,255,218,94)),null,new Point(rect.X+rect.Width/2,rect.Y+rect.Height/2),rect.Width/2+5,rect.Height/2+5);dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(95,0,0,0)),null,new Point(p.X,p.Y+66),rect.Width*.3,6);}
            if(image!=null){
                // Bottom-align both sprites inside the plot. Only the building sets the label bounds.
                Rect DrawSprite(ImageSource sprite,Rect box,double alignment){
                    double scale=Math.Min(box.Width/sprite.Width,box.Height/sprite.Height);
                    double width=sprite.Width*scale,height=sprite.Height*scale;
                    var target=bramble?box:new Rect(box.Left+(box.Width-width)*alignment,box.Bottom-height,width,height);
                    dc.DrawImage(sprite,target);
                    return target;
                }
                var bounds=rect;
                rect=DrawSprite(image,bounds,.5);
                var (key,right)=Scenery(Id,plot,winter);
                if(key!=null&&catalog.Art(key) is {} prop){
                    double width=bounds.Width*.23,height=bounds.Height*.42;
                    DrawSprite(prop,new Rect(right?bounds.Right-width:bounds.Left,bounds.Bottom-.025*bounds.Height-height,width,height),right?1:0);
                }
            }
            else if(plot.Art!=null)dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(185,80,64,48)),null,rect,6,6);
            if(!string.IsNullOrWhiteSpace(plot.Label))
            {
                var ft=new FormattedText(plot.Label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),13,Brushes.White,1){MaxTextWidth=142,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
                var label=new Rect(p.X-ft.Width/2-9,bramble?rect.Top-ft.Height-18:rect.Bottom+10,ft.Width+18,ft.Height+10);
                for(int i=0;i<8&&occupied.Any(o=>o.IntersectsWith(label));i++)label.Offset(0,bramble?-label.Height-4:label.Height+4);
                occupied.Add(label);dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(232,25,24,20)),new Pen(new SolidColorBrush(Color.FromArgb(245,231,193,82)),1),label,8,8);dc.DrawText(ft,new Point(label.X+9,label.Y+5));
            }
        }
    }
}

