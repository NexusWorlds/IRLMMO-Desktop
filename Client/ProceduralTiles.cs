using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// DungeonTileSet.kt. Build once in the locked zoom's projected coordinates,
// then translate the same clipped drawing as the camera moves.
internal sealed partial class WorldMap
{
    sealed partial class StoneTiles
    {
        static readonly string Folder=Path.Combine(AppContext.BaseDirectory,"Content","dungeon_tilesets","stone_dungeon_01");
        readonly JsonNode manifest=JsonNode.Parse(File.ReadAllText(Path.Combine(Folder,"tileset.json")))!;
        readonly List<Dictionary<string,(BitmapSource Tile,int Weight)[]>> families=[];
        internal StoneTiles(){
            int w=manifest.Int("sourceTileWidthPx"),h=manifest.Int("sourceTileHeightPx"),cols=manifest.Int("atlasColumns");
            foreach(var family in manifest.Rows("families")){
                var atlas=new BitmapImage(new Uri(Path.Combine(Folder,Path.GetFileName(family.Str("atlas")))));
                atlases.Add(new FormatConvertedBitmap(atlas,PixelFormats.Pbgra32,null,0));
                var roles=new Dictionary<string,(BitmapSource,int)[]>();
                foreach(string role in new[]{"baseFloor","damagedFloor","featurePattern","wallOuter","wallInner","wallOuterCorner","wallInnerCorner"}){
                    roles[role]=family.At("roles").Rows(role).Select(v=>{
                        int i=v.Int("tileIndex");
                        var tile=new CroppedBitmap(atlas,new Int32Rect(i%cols*w,i/cols*h,w,h));
                        tile.Freeze();
                        return ((BitmapSource)tile,v.Int("weight"));
                    }).ToArray();
                }
                families.Add(roles);
            }
        }
        internal static double Rotation(List<Point[]> rings,double pixelsPerMeter){
            double sin=0,cos=0,longest=0,reference=0;
            foreach(var ring in rings)for(int i=0;i<ring.Length;i++){
                var d=ring[(i+1)%ring.Length]-ring[i];
                double len=d.Length;
                if(len<=.01*pixelsPerMeter)continue;
                double angle=Math.Atan2(-d.Y,d.X);
                sin+=len*Math.Sin(4*angle);cos+=len*Math.Cos(4*angle);
                if(len>longest){longest=len;reference=angle;}
            }
            if(longest==0||sin==0&&cos==0)return 0;
            double axis=Math.Atan2(sin,cos)/4;
            double Aligned(double a)=>a-Math.PI*Math.Floor((a+Math.PI/2)/Math.PI);
            return Aligned(axis+Math.Round((Aligned(reference)-axis)/(Math.PI/2))*Math.PI/2);
        }
        internal double TileSize=>manifest.Num("worldTileSizeMeters");
        static long Seed(JsonNode region){
            long seed=1125899906842597L;
            foreach(char ch in region.Str("dungeonLayoutRegionId")+region.Str("regionKey"))seed=unchecked(seed*31+ch);
            return unchecked((seed*31+region.Int("stableOrdinal"))*31+region.Int("progressionDepth"));
        }
        int Family(JsonNode region){
            if(DungeonWalls.Corridor(region)||region.Bool("isEntrance"))return 0;
            return (int)(((Seed(region)^0x41A75EED)%families.Count+families.Count)%families.Count);
        }
        internal void Fill(DrawingContext dc,JsonNode region,Point[] outer,double angle,double pixelsPerMeter){
            double c=Math.Cos(angle),s=Math.Sin(angle);
            // Projected screen Y runs south. Android's Mercator V runs north.
            var transform=new Matrix(c,-s,-s,-c,0,0);
            var bounds=Rect.Empty;
            foreach(var p in outer)bounds.Union(transform.Transform(p));
            if(bounds.IsEmpty||Math.Min(bounds.Width,bounds.Height)<=pixelsPerMeter*.01)return;
            double size=manifest.Num("worldTileSizeMeters")*pixelsPerMeter;
            int Span(double width)=>Math.Max(1,(int)Math.Floor(width/size+.5));
            int cols=Span(bounds.Width),rows=Span(bounds.Height);
            if((long)cols*rows>2048)return;
            long seed=Seed(region);
            int Bucket(int x,int y,long salt,int count){
                long mixed=seed^(x*73856093L)^(y*19349663L)^salt;
                return (int)((mixed%count+count)%count);
            }
            bool passage=DungeonWalls.Corridor(region);
            var family=families[Family(region)];
            double w=bounds.Width/cols,h=bounds.Height/rows;
            dc.PushTransform(new MatrixTransform(transform));
            for(int y=0;y<rows;y++)for(int x=0;x<cols;x++){
                bool pattern=!passage&&region.Bool("isClimax")&&x>=2&&y>=2&&x<cols-2&&y<rows-2;
                var variants=family[pattern?"featurePattern":Bucket(x,y,0x0DA6A6E1,100)<8?"damagedFloor":"baseFloor"];
                int pick=variants.Length==1?0:Bucket(x,y,0x051A71A5,variants.Sum(v=>v.Weight));
                foreach(var v in variants){
                    if(pick<v.Weight){
                        dc.DrawImage(v.Tile,new Rect(bounds.X+x*w,bounds.Y+y*h,w+.3,h+.3));break;
                    }
                    pick-=v.Weight;
                }
            }
            dc.Pop();
        }
    }

    static readonly Lazy<StoneTiles> Tiles=new(()=>new StoneTiles());
    DrawingGroup? dungeonDrawing;
    GeoPoint drawingOrigin;
    DrawingGroup BuildFloor(JsonNode definition){
        double scale=512*Math.Pow(2,Zoom);
        double ppm=scale/(2*Math.PI*6378137);
        var regions=definition.Rows("regions").OrderBy(r=>r.Int("stableOrdinal")).ThenBy(r=>r.Str("regionKey")).ToList();
        drawingOrigin=Position;
        var reference=Pixel(drawingOrigin,Zoom);
        Point Relative(GeoPoint p){
            var delta=Pixel(p,Zoom)-reference;
            return new Point(Math.IEEERemainder(delta.X,scale),delta.Y);
        }
        var shapes=regions.Select(r=>r.At("regionArea").Rows("rings").Select(ring=>ring.Rows("coordinates").Select(Coordinate).ToArray())
            .Where(ring=>ring.Length>=3&&ring.All(v=>v.Valid)).Select(ring=>ring.Select(Relative).ToArray()).ToList()).ToList();
        double angle=StoneTiles.Rotation(shapes.Where(r=>r.Count>0).Select(r=>r[0]).ToList(),ppm);
        var tiles=Tiles.Value;
        var walls=new DungeonWalls(definition,regions,shapes,Relative,angle,ppm,tiles.TileSize);
        var composites=new Dictionary<StoneTiles.ArtKey,BitmapSource>();
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            for(int i=0;i<regions.Count;i++){
                if(shapes[i].Count==0)continue;
                var region=regions[i];var shape=new StreamGeometry{FillRule=FillRule.EvenOdd};
                using(var path=shape.Open())foreach(var ring in shapes[i]){
                    path.BeginFigure(ring[0],true,true);path.PolyLineTo(ring[1..],true,false);
                }
                bool corridor=region.Str("regionKey").StartsWith("corridor_",StringComparison.OrdinalIgnoreCase);
                string color=corridor?"#63594B":region.Bool("isClimax")?"#EC69373A":region.Bool("isEntrance")?"#EC446349":
                    (region.Int("progressionDepth")%3) switch {1=>"#E8534B41",2=>"#E8494440",_=>"#E85B5245"};
                dc.DrawGeometry(UiCatalog.Brush(null,"",color),null,shape);
                dc.PushClip(shape);
                tiles.Fill(dc,region,shapes[i][0],angle,ppm);
                foreach(var piece in walls.RegionPieces(region,shapes[i][0]))tiles.PaintWall(dc,piece,composites);
                dc.Pop();
                if(walls.Outline){
                    bool entry=region.Bool("isEntrance"),climax=region.Bool("isClimax");
                    dc.DrawGeometry(null,new Pen(UiCatalog.Brush(null,"","#961B1816"),7),shape);
                    dc.DrawGeometry(null,new Pen(UiCatalog.Brush(null,"",climax?"#D37E71":entry?"#97BC8B":"#AA9A81"),entry||climax?3:2),shape);
                }
            }
            foreach(var piece in walls.GlobalPieces())tiles.PaintWall(dc,piece,composites);
        }
        group.Freeze();return group;
    }
}
