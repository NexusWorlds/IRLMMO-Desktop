using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// AuthoredDungeonMap. Published packages stay in memory. Only bundled files are read from disk.
internal sealed partial class DungeonMap
{
    internal const string Plan="staff_test_dungeon";
    internal readonly string Hash,Name;
    internal readonly bool FestivalVillage;
    internal readonly Rect Bounds;
    internal readonly int Tile;
    internal readonly int Columns,RowsCount;
    internal JsonNode[] Objects;
    internal readonly JsonNode StoryMap;
    internal Point? StoryGoal;
    JsonNode? objectiveStyle;
    internal DungeonInteractions Interactions {get; private set;}
    // 782 omitted presentation data. Keep the original fingerprint for movement and actions.
    internal void RestoreStoryPresentation(UiCatalog catalog){
        objectiveStyle=catalog.Node("Progress.editor.json","dungeonObjective");
        if(StoryMap.At("stories")!=null)return;
        var legacy=catalog.Node("Progress.editor.json","guideStory").Rows("guides")
            .Select(p=>p.At("legacy")).FirstOrDefault(p=>p.Str("layoutSha256").Equals(Hash,StringComparison.OrdinalIgnoreCase));
        if(legacy==null)return;
        StoryMap["id"]=legacy.Str("id");
        StoryMap["stories"]=legacy.At("stories")?.DeepClone();
        foreach(var spawn in Objects)
            if(spawn.Int("kind")==0 && legacy.At("encounters").At(spawn.Str("id")) is {} group)
                spawn["encounterId"]=group.DeepClone();
        Interactions=new(StoryMap,Objects);
    }
    readonly JsonNode[] permanent;
    JsonNode[] events=[];
    internal void ApplyEvents(JsonNode state){
        if(state.At("zoneEvents")==null&&(events.Length==0||state.At("defeated")==null))return;
        foreach(var wave in events)foreach(var n in wave.Rows("actors"))Content.Remove(n.Str("contentId"));
        events=state.Rows("zoneEvents").ToArray();
        var actors=new List<JsonNode>();
        foreach(var wave in events)foreach(var n in wave.Rows("actors")){
            var id=n.Str("contentId");
            if(!id.StartsWith("@event/")||n.At("eventRecord") is not {} record)continue;
            Content[id]=record;
            n["eventDetail"]=wave.Str("detail");
            n["adventureBase"]=n.Int("level");
            actors.Add(n);
        }
        Objects=actors.Count==0?permanent:[..permanent,..actors];
    }
    void DrawEvents(DrawingContext dc,Point origin,double size,double dpi,UiCatalog? catalog){
        foreach(var wave in events){
            double x=origin.X+size*wave.Int("x"),y=origin.Y+size*wave.Int("y");
            double w=size*wave.Int("width"),h=size*wave.Int("height");
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(63,141,102,201)),new Pen(new SolidColorBrush(Color.FromArgb(170,227,202,132)),2),new Point(x+w/2,y+h/2),w/2,h/2);
            foreach(var prop in wave.Rows("props")){
                var key=prop.Str("visualAssetKey").Replace('.','_');
                if(key==""||catalog?.Art(key) is not {} image)continue;
                double px=origin.X+size*(prop.Int("x")+.5),py=origin.Y+size*(prop.Int("y")+.5);
                double width=1.15*size,height=width*image.PixelHeight/image.PixelWidth;
                dc.PushOpacity(prop.Bool("spent")?135/255d:1);
                dc.DrawImage(image,new Rect(px-width/2,py-height*.72,width,height));dc.Pop();
            }
            var title=new FormattedText(wave.Str("label"),System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"),Math.Clamp(size*.52,11,38),Brushes.Wheat,dpi);
            var p=new Point(x+(w-title.Width)/2,y+2);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(224,26,22,39)),null,new Rect(p.X-8,p.Y-2,title.Width+16,title.Height+4),6,6);
            dc.DrawText(title,p);
        }
    }
    readonly HashSet<string> routes=[];
    internal readonly Dictionary<string,JsonNode> Content;
    readonly Dictionary<(int,int),List<string>> blockers=[];
    readonly HashSet<(int,int)> floor=[];
    readonly List<Sprite> sprites=[];
    readonly Dictionary<(int,int,int),string> doorwayTiles=[];
    internal int StoneOpening(int x,int y,int index)=>StoneFit(x,y,index).Facing;
    internal (int Facing,int Row) StoneFit(int x,int y,int index,bool autoAlign=true)=>DungeonGateArt.Fit(index,
        (dx,dy,sprite)=>doorwayTiles.GetValueOrDefault((x+dx,y+dy,sprite)),autoAlign);
    readonly long start=Environment.TickCount64;
    internal HashSet<string> Open=[],Defeated=[];
    sealed record Sprite(double X,double Y,BitmapSource[] Frames,int Period,bool Wall,bool Breakable);
    internal Point Anchor(JsonNode n)=>Patrols.GetValueOrDefault(n.Str("id"))?.Position(Environment.TickCount64) is {} p
        ?new((p.X+.5)*Tile,-(p.Y+.5+n.Num("verticalOffsetTiles"))*Tile):new((n.At("cell").Int("x")+.5)*Tile,-(n.At("cell").Int("y")+.5+n.Num("verticalOffsetTiles"))*Tile);
    static (int X,int Y) Cell(JsonNode n)=>(n.At("cell").Int("x"),n.At("cell").Int("y"));
    internal static string BundledHash()=>ClientData.Text("test_dungeon/layout.sha256");
    internal static DungeonMap Activity(string layout,DungeonMap? village,byte[]? fixtureSheet=null){
        if(layout.Length is <1 or >48000)throw new InvalidDataException("Missing activity map.");
        using var encoded=new MemoryStream(Convert.FromBase64String(layout));
        using var gzip=new System.IO.Compression.GZipStream(encoded,System.IO.Compression.CompressionMode.Decompress);
        using var raw=new MemoryStream();
        var buffer=new byte[8192];
        int count;
        while((count=gzip.Read(buffer))>0){
            if(raw.Length+count>2097152)throw new InvalidDataException("Oversized map.");
            raw.Write(buffer,0,count);
        }
        var layoutJson=Encoding.UTF8.GetString(raw.ToArray());
        var package=new JsonObject{["dungeonJson"]=layoutJson,["linkedContentJson"]="{\"definitions\":[]}"};
        if(fixtureSheet!=null){
            var asset=JsonNode.Parse(layoutJson).Rows("assets").Single();
            if(!string.Equals(Convert.ToHexString(SHA256.HashData(fixtureSheet)),asset.Str("sha256"),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Wrong activity fixture atlas.");
            package["assets"]=new JsonObject{[asset.Str("file")]=Convert.ToBase64String(fixtureSheet)};
        }
        var map=new DungeonMap(package,village);
        if(map.Columns is <12 or >64 || map.RowsCount is <12 or >64)throw new InvalidDataException("Invalid activity bounds.");
        return map;
    }
    internal DungeonMap(JsonNode? package,DungeonMap? village=null){
        var bytes=package==null?ClientData.Bytes("test_dungeon/dungeon.json"):
            Encoding.UTF8.GetBytes(package.Str("dungeonJson").Replace("\r\n","\n").Replace("\n","\r\n"));
        Hash=package==null?BundledHash():Convert.ToHexStringLower(SHA256.HashData(bytes));
        var definition=JsonNode.Parse(bytes)!;
        var map=definition.At("dungeon")??throw new InvalidDataException("No dungeon layout.");
        var linked=package==null?ClientData.Text("test_dungeon/linked-content.json"):package.Str("linkedContentJson");
        Content=JsonNode.Parse(linked).Rows("definitions").ToDictionary(n=>n.Str("id"),n=>n.At("record")!);
        FestivalVillage=map.Str("id")=="frostlight_bellrunner";
        Name=map.Str("name","Dungeon");
        Tile=checked((int)Math.Round(map.Num("metersPerTile")*100,MidpointRounding.AwayFromZero));
        if(Tile<=0||map.Int("width")<=0||map.Int("height")<=0)throw new InvalidDataException("Invalid dungeon geometry.");
        Columns=map.Int("width");RowsCount=map.Int("height");
        Bounds=new(0,-(double)map.Int("height")*Tile,(double)map.Int("width")*Tile,(double)map.Int("height")*Tile);
        
        foreach(var a in definition.Rows("assets")){
            if(village!=null){
                atlases[a.Str("id")]=village.atlases[a.Str("id")];
                continue;
            }
            string file=a.Str("file");
            using var stream=new MemoryStream(package==null?MediaArchive.Read("test_dungeon/assets/"+Path.GetFileName(file)):Convert.FromBase64String(package.At("assets").Str(file)));
            // Dynamic markers can first crop this sheet on the UI thread. A frozen
            // BitmapFrame still retains the background thread's decoder.
            var decoded=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var image=new WriteableBitmap(decoded);
            image.Freeze();
            atlases[a.Str("id")]=(image,a.Int("tileWidth"),a.Int("tileHeight"),a.Int("columns"));
        }
        
        void Add(JsonNode n,string asset,string key,double x,double y,bool breakable=false){
            if(!atlases.TryGetValue(asset,out var a))return;
            BitmapSource Frame(int index){
                if(cache.TryGetValue((asset,index),out var image))return image;
                var frame=new CroppedBitmap(a.Image,new Int32Rect(index%a.Columns*a.Width,index/a.Columns*a.Height,a.Width,a.Height));
                frame.Freeze();return cache[(asset,index)]=frame;
            }
            var animation=n.At("animation");
            BitmapSource[] frames=animation.At("frames") is JsonArray list&&list.Count>0?list.Select(v=>Frame(v!.GetValue<int>())).ToArray():[Frame(n.Int(key))];
            sprites.Add(new(x,y,frames,Math.Max(1,animation.Int("frameMilliseconds")),key=="index" && n.Int("layer")==1,breakable));
        }
        var tiles=map.Rows("tiles").OrderBy(n=>n.Int("layer") switch{0=>0,3=>1,4=>n.Bool("shadowOverWalls")?4:2,1=>3,_=>5}).ToArray();
        foreach(var n in tiles){
            var (x,y)=Cell(n);
            int index=n.Int("index");
            string asset=n.Str("assetId");
            if(n.Int("layer")!=4 && index is 152 or 167 or 168 or 169 or 200 or 215 or 216 or 217 or 232 && atlases.ContainsKey(asset))
                doorwayTiles[(x,y,index)]=asset;
            Add(n,asset,"index",x,y);
        }
        static bool Blocks(JsonNode n)=>n.Bool("collisionOverride",n.Bool("impassableTerrain")||n.Int("layer") is 1 or 2);
        foreach(var group in tiles.GroupBy(Cell)){
            var ground=group.FirstOrDefault(t=>t.Int("layer")==0);
            var overlay=group.FirstOrDefault(t=>t.Int("layer")==3);
            if(ground==null||Blocks(ground)&&(ground.Bool("collisionOverride")||!overlay.Bool("walkableSurface")))continue;
            if(!group.Any(n=>n.Int("layer") is >=1 and <=3&&Blocks(n)))floor.Add(group.Key);
        }
        Objects=permanent=map.Rows("objects").ToArray();
        StoryMap=map;
        ReadLighting(map);
        Interactions=new(map,Objects);
        foreach(var route in Objects.Where(m=>m.Int("kind")==7 && !m.At("passage").Bool("automatic") &&
                !string.IsNullOrWhiteSpace(m.At("passage").Str("toMap"))))
            routes.Add(route.Str("id"));
        foreach(var obj in Objects){
            var (x,y)=Cell(obj);
            foreach(var part in obj.Rows("spriteTiles").DefaultIfEmpty(obj)){
                var offset=part.At("offset");
                var cell=(x+offset.Int("x"),y+offset.Int("y"));
                if(obj.Bool("blocksMovement")){
                    if(!blockers.TryGetValue(cell,out var ids))blockers[cell]=ids=[];
                    ids.Add(obj.Str("id"));
                }
                if(obj.Int("kind")==5)Add(part,obj.Str("assetId"),part==obj?"spriteIndex":"index",cell.Item1,cell.Item2+obj.Num("verticalOffsetTiles"),obj.Str("arenaRole")=="wall");
            }
        }
    }
    bool Clear(double x,double y){
        var cell=((int)Math.Floor(x/Tile),(int)Math.Floor(-y/Tile));
        return !Project.Blocks(cell.Item1,cell.Item2)&&!closed.Contains(cell)&&floor.Contains(cell)&&(!blockers.TryGetValue(cell,out var ids)||ids.All(Open.Contains));
    }
    internal bool Allowed(Point p)=>Clear(p.X-30,p.Y-30)&&Clear(p.X-30,p.Y+30)&&Clear(p.X+30,p.Y-30)&&Clear(p.X+30,p.Y+30);
    internal static double PixelEdge(double start,double index,double tile,double pixelsPerUnit) =>
        Math.Round((start+index*tile)*pixelsPerUnit)/pixelsPerUnit;
    internal void Draw(DrawingContext dc,IndoorScene.Projection camera,double pixelsPerUnit=1,UiCatalog? catalog=null){
        var origin=camera.Screen(default);double size=Tile*camera.Scale;
        DrawTerrain(dc,origin,size,camera.Width,camera.Height,pixelsPerUnit);
        DrawEvents(dc,origin,size,pixelsPerUnit,catalog);
        Project.World(dc,origin,size);
        veil.Draw(dc,origin,size,camera.Width,camera.Height);
        DrawMarkers(dc,origin,size,catalog);
        if(StoryGoal is {} goal&&Seen((int)goal.X,(int)goal.Y)){
            var n=objectiveStyle;
            Rect? marker=n==null?new Rect(-22,-22,144,144):UiCatalog.Frame(n,100,100,"Tablet");
            if(marker is {} b){
                double unit=size/100.0,pulse=1+.11111*Math.Sin(Environment.TickCount64/210.0);
                double x=origin.X+goal.X*size+(b.X+b.Width/2)*unit,y=origin.Y+goal.Y*size+(b.Y+b.Height/2)*unit;
                double r=n.Num("radius",80)*unit,stroke=n.Num("line",6.5)*unit;
                dc.PushOpacity(n.Num("opacity",1));
                dc.PushTransform(new ScaleTransform(pulse,pulse,x,y));
                dc.DrawRoundedRectangle(UiCatalog.Brush(n,"fill","#00000000"),stroke>0?new Pen(UiCatalog.Brush(n,"stroke","#FFCD63"),stroke):null,
                    new Rect(origin.X+goal.X*size+b.X*unit,origin.Y+goal.Y*size+b.Y*unit,b.Width*unit,b.Height*unit),r,r);
                dc.Pop();dc.Pop();
            }
        }
    }
    internal void DrawTerrain(DrawingContext dc,Point origin,double size,double width,double height,double pixelsPerUnit,int[]? hp=null){
        long elapsed=Environment.TickCount64-start;
        var terrain=new DrawingGroup();
        RenderOptions.SetEdgeMode(terrain,EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(terrain,BitmapScalingMode.NearestNeighbor);
        using(var tiles=terrain.Open()){
            foreach(var s in sprites){
                double x=origin.X+s.X*size,y=origin.Y+s.Y*size;
                if(x+size<0||y+size<0||x>width||y>height)continue;
                if(hp==null?!ShowTile((int)s.X,(int)s.Y,s.Wall):s.Breakable&&hp[(int)s.X+Columns*(int)s.Y]==0)continue;
                var topLeft=new Point(PixelEdge(origin.X,s.X,size,pixelsPerUnit),PixelEdge(origin.Y,s.Y,size,pixelsPerUnit));
                var bottomRight=new Point(PixelEdge(origin.X,s.X+1,size,pixelsPerUnit),PixelEdge(origin.Y,s.Y+1,size,pixelsPerUnit));
                tiles.DrawImage(s.Frames[elapsed/s.Period%s.Frames.Length],new Rect(topLeft,bottomRight));
            }
        }
        dc.DrawDrawing(terrain);
        DrawLighting(dc,origin,size,width,height,hp!=null);
    }
}

internal sealed partial class IndoorScene
{
    internal readonly DungeonMap? Dungeon;
    internal IndoorScene(DungeonMap dungeon,Point spawn){
        Dungeon=dungeon;Name=dungeon.Name;Zone="interior";Floor="test_dungeon";Asset="";
        Art=dungeon.Bounds;Spawn=spawn;regions=[];Camera=LogicalScale(DungeonMap.Plan,.40);
    }
}
