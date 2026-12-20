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
    internal readonly Rect Bounds;
    internal readonly int Tile;
    internal readonly JsonNode[] Objects;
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
    sealed record Sprite(double X,double Y,BitmapSource[] Frames,int Period,bool Wall);
    internal Point Anchor(JsonNode n)=>new((n.At("cell").Int("x")+.5)*Tile,-(n.At("cell").Int("y")+.5+n.Num("verticalOffsetTiles"))*Tile);
    static (int X,int Y) Cell(JsonNode n)=>(n.At("cell").Int("x"),n.At("cell").Int("y"));
    internal static string BundledHash()=>ClientData.Text("test_dungeon/layout.sha256");
    internal DungeonMap(JsonNode? package){
        var bytes=package==null?ClientData.Bytes("test_dungeon/dungeon.json"):
            Encoding.UTF8.GetBytes(package.Str("dungeonJson").Replace("\r\n","\n").Replace("\n","\r\n"));
        Hash=package==null?BundledHash():Convert.ToHexStringLower(SHA256.HashData(bytes));
        var definition=JsonNode.Parse(bytes)!;
        var map=definition.At("dungeon")??throw new InvalidDataException("No dungeon layout.");
        var linked=package==null?ClientData.Text("test_dungeon/linked-content.json"):package.Str("linkedContentJson");
        Content=JsonNode.Parse(linked).Rows("definitions").ToDictionary(n=>n.Str("id"),n=>n.At("record")!);
        Name=map.Str("name","Dungeon");
        Tile=checked((int)Math.Round(map.Num("metersPerTile")*100,MidpointRounding.AwayFromZero));
        if(Tile<=0||map.Int("width")<=0||map.Int("height")<=0)throw new InvalidDataException("Invalid dungeon geometry.");
        Bounds=new(0,-(double)map.Int("height")*Tile,(double)map.Int("width")*Tile,(double)map.Int("height")*Tile);
        
        foreach(var a in definition.Rows("assets")){
            string file=a.Str("file");
            using var stream=new MemoryStream(package==null?MediaArchive.Read("test_dungeon/assets/"+Path.GetFileName(file)):Convert.FromBase64String(package.At("assets").Str(file)));
            // Dynamic markers can first crop this sheet on the UI thread. A frozen
            // BitmapFrame still retains the background thread's decoder.
            var decoded=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var image=new WriteableBitmap(decoded);
            image.Freeze();
            atlases[a.Str("id")]=(image,a.Int("tileWidth"),a.Int("tileHeight"),a.Int("columns"));
        }
        
        void Add(JsonNode n,string asset,string key,double x,double y){
            if(!atlases.TryGetValue(asset,out var a))return;
            BitmapSource Frame(int index){
                if(cache.TryGetValue((asset,index),out var image))return image;
                var frame=new CroppedBitmap(a.Image,new Int32Rect(index%a.Columns*a.Width,index/a.Columns*a.Height,a.Width,a.Height));
                frame.Freeze();return cache[(asset,index)]=frame;
            }
            var animation=n.At("animation");
            BitmapSource[] frames=animation.At("frames") is JsonArray list&&list.Count>0?list.Select(v=>Frame(v!.GetValue<int>())).ToArray():[Frame(n.Int(key))];
            sprites.Add(new(x,y,frames,Math.Max(1,animation.Int("frameMilliseconds")),key=="index" && n.Int("layer")==1));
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
        Objects=map.Rows("objects").ToArray();
        foreach(var obj in Objects){
            var (x,y)=Cell(obj);
            foreach(var part in obj.Rows("spriteTiles").DefaultIfEmpty(obj)){
                var offset=part.At("offset");
                var cell=(x+offset.Int("x"),y+offset.Int("y"));
                if(obj.Bool("blocksMovement")){
                    if(!blockers.TryGetValue(cell,out var ids))blockers[cell]=ids=[];
                    ids.Add(obj.Str("id"));
                }
                if(obj.Int("kind")==5)Add(part,obj.Str("assetId"),part==obj?"spriteIndex":"index",cell.Item1,cell.Item2+obj.Num("verticalOffsetTiles"));
            }
        }
    }
    bool Clear(double x,double y){
        var cell=((int)Math.Floor(x/Tile),(int)Math.Floor(-y/Tile));
        return !closed.Contains(cell)&&floor.Contains(cell)&&(!blockers.TryGetValue(cell,out var ids)||ids.All(Open.Contains));
    }
    internal bool Allowed(Point p)=>Clear(p.X-30,p.Y-30)&&Clear(p.X-30,p.Y+30)&&Clear(p.X+30,p.Y-30)&&Clear(p.X+30,p.Y+30);
    internal static double PixelEdge(double start,double index,double tile,double pixelsPerUnit) =>
        Math.Round((start+index*tile)*pixelsPerUnit)/pixelsPerUnit;
    internal void Draw(DrawingContext dc,IndoorScene.Projection camera,double pixelsPerUnit=1){
        long elapsed=Environment.TickCount64-start;
        var origin=camera.Screen(default);double size=Tile*camera.Scale;
        var terrain=new DrawingGroup();
        RenderOptions.SetEdgeMode(terrain,EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(terrain,BitmapScalingMode.NearestNeighbor);
        using(var tiles=terrain.Open()){
            foreach(var s in sprites){
                double x=origin.X+s.X*size,y=origin.Y+s.Y*size;
                if(x+size<0||y+size<0||x>camera.Width||y>camera.Height||!ShowTile((int)s.X,(int)s.Y,s.Wall))continue;
                var topLeft=new Point(PixelEdge(origin.X,s.X,size,pixelsPerUnit),PixelEdge(origin.Y,s.Y,size,pixelsPerUnit));
                var bottomRight=new Point(PixelEdge(origin.X,s.X+1,size,pixelsPerUnit),PixelEdge(origin.Y,s.Y+1,size,pixelsPerUnit));
                tiles.DrawImage(s.Frames[elapsed/s.Period%s.Frames.Length],new Rect(topLeft,bottomRight));
            }
        }
        dc.DrawDrawing(terrain);
        veil.Draw(dc,origin,size,camera.Width,camera.Height);
        DrawMarkers(dc,origin,size);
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
