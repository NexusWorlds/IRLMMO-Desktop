using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// OpenMapTiles MVT format, decoded without a second mapping service or raster basemap.
internal sealed record MapFeature(string Layer, int Type, int Extent, Dictionary<string,string> Tags, List<Point[]> Parts)
{
    public string Class => Tags.GetValueOrDefault("class", "");
    public Rect Bounds { get; } = CalculateBounds(Parts);
    static Rect CalculateBounds(List<Point[]> parts)
    {
        var rect=Rect.Empty;foreach(var part in parts)foreach(var p in part)rect.Union(p);return rect;
    }
}
internal static class Mvt
{
    private sealed class Reader(byte[] data)
    {
        int pos;
        public bool End => pos == data.Length;
        public ulong Var()
        {
            ulong n=0; for(int i=0;i<10;i++) { if(pos>=data.Length)throw new InvalidDataException("Truncated MVT"); byte b=data[pos++]; n|=(ulong)(b&127)<<(i*7); if((b&128)==0)return n; }
            throw new InvalidDataException("Invalid MVT varint");
        }
        public byte[] Bytes() { int len=checked((int)Var()); if(len>data.Length-pos)throw new InvalidDataException("MVT length"); var b=data.AsSpan(pos,len).ToArray();pos+=len;return b; }
        public (int field,int wire) Field(){var n=Var();return ((int)(n>>3),(int)(n&7));}
        public void Skip(int wire){switch(wire){case 0:Var();break;case 1:pos+=8;break;case 2:Bytes();break;case 5:pos+=4;break;default:throw new InvalidDataException("MVT wire");}if(pos>data.Length)throw new InvalidDataException("Truncated MVT");}
    }
    static string Value(byte[] data)
    {
        var r=new Reader(data);while(!r.End){var (f,w)=r.Field();if(f==1&&w==2)return Encoding.UTF8.GetString(r.Bytes());if(w==0)return r.Var().ToString();r.Skip(w);}return "";
    }
    static List<ulong> Packed(byte[] data){var r=new Reader(data);var list=new List<ulong>();while(!r.End)list.Add(r.Var());return list;}
    static long Zig(ulong v)=>(long)(v>>1)^-((long)v&1);
    public static List<MapFeature> Decode(byte[] bytes)
    {
        var result=new List<MapFeature>();var tile=new Reader(bytes);
        while(!tile.End){var (f,w)=tile.Field();if(f!=3||w!=2){tile.Skip(w);continue;}
            var layer=new Reader(tile.Bytes());string name="";int extent=4096;var keys=new List<string>();var vals=new List<string>();var features=new List<byte[]>();
            while(!layer.End){var (lf,lw)=layer.Field();switch(lf){case 1:name=Encoding.UTF8.GetString(layer.Bytes());break;case 2:features.Add(layer.Bytes());break;case 3:keys.Add(Encoding.UTF8.GetString(layer.Bytes()));break;case 4:vals.Add(Value(layer.Bytes()));break;case 5:extent=checked((int)layer.Var());break;default:layer.Skip(lw);break;}}
            if(extent<=0||extent>65536||name is not ("landuse" or "landcover" or "park" or "water" or "waterway" or "transportation" or "transportation_name"))continue;
            foreach(var blob in features){
                var r=new Reader(blob);int type=0;List<ulong> tags=[],geo=[];while(!r.End){var (ff,fw)=r.Field();if(ff==2&&fw==2)tags.AddRange(Packed(r.Bytes()));else if(ff==3)type=(int)r.Var();else if(ff==4&&fw==2)geo.AddRange(Packed(r.Bytes()));else r.Skip(fw);}
                if(type!=2&&type!=3)continue;var props=new Dictionary<string,string>();for(int k=0;k+1<tags.Count;k+=2){if(tags[k]<(ulong)keys.Count&&tags[k+1]<(ulong)vals.Count)props[keys[(int)tags[k]]]=vals[(int)tags[k+1]];}
                var parts=new List<Point[]>();List<Point>? current=null;long x=0,y=0;int i=0;
                while(i<geo.Count){var command=geo[i++];int id=(int)(command&7);var count=command>>3;if(count==0||count>1000000)throw new InvalidDataException("MVT command count");if(id==7){if(current!=null&&current.Count>0){current.Add(current[0]);}continue;}if(id!=1&&id!=2)throw new InvalidDataException("Unsupported MVT command");
                    for(ulong j=0;j<count;j++){if(i+1>=geo.Count)throw new InvalidDataException("MVT coordinates");x+=Zig(geo[i++]);y+=Zig(geo[i++]);if(id==1||current==null){if(current?.Count>=2)parts.Add(current.ToArray());current=[];}current.Add(new Point(x,y));}}
                if(current?.Count>=2)parts.Add(current.ToArray());if(parts.Count>0)result.Add(new(name,type,extent,props,parts));
            }
        }return result;
    }
}
internal sealed class FantasyMap : IDisposable
{
    const int ChunkSize=512, MaxCachedChunks=160;
    // Sample adjacent terrain under each fractional edge, instead of blending
    // two transparent tile borders with the meadow underneath.
    const int Gutter=1, RasterSize=ChunkSize+2*Gutter;
    readonly Dictionary<string,BitmapSource?> textures=new();
    readonly Dictionary<string,BitmapSource> winterTextures=new();
    bool snowCover;
    internal void SetSnowCover(bool enabled)
    {
        if(snowCover==enabled)return;
        if(enabled && winterTextures.Count==0){
            foreach(var key in new[]{"fantasy_meadow_pattern","fantasy_lush_meadow_pattern","fantasy_forest_floor_pattern"})
                if(textures[key] is {} image)winterTextures[key]=WinterGround.Cover(image,false);
        }
        snowCover=enabled;
        chunks.Clear();waterMasks.Clear();
        recency.Clear();
        changed();
    }
    readonly Dictionary<(int zoom,int x,int y),BitmapSource> chunks=new();
    readonly Dictionary<(int,int,int),Geometry> waterMasks=new();
    static DrawingBrush RippleBrush(){
        var art=new DrawingGroup();
        using(var dc=art.Open()){
            for(int i=0;i<23;i++){
                double len=4+i%14;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(50+i%4*30),198,232,255)),null,new Point(i*47%108+len/2,i*29%125+.8),len/2,.8);
            }
        }
        var tile=new Rect(0,0,128,128);
        var pattern=new DrawingBrush(art){ViewboxUnits=BrushMappingMode.Absolute,ViewportUnits=BrushMappingMode.Absolute,Viewbox=tile,Viewport=tile,TileMode=TileMode.Tile};
        pattern.Freeze();
        return pattern;
    }
    static readonly DrawingBrush Ripples=RippleBrush();
    readonly Dictionary<(int zoom,int x,int y),long> recency=new();
    readonly TerrainRasterWorker rasterWorker=new();
    readonly List<MapFeature> previewFeatures=PreviewFeatures();
    bool rasterBusy;
    Task? pendingRaster;
    long touch,rendered;
    DateTime rasterRetry;
    internal int CachedChunks => chunks.Count;
    internal long ChunkRenders => rendered;
    internal bool RasterBusy => rasterBusy;
    public bool PreparingVisibleTerrain {get;private set;}
    readonly Action changed;
    readonly HttpClient http=new(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.All}){Timeout=TimeSpan.FromSeconds(15)};
    readonly CancellationTokenSource lifetime=new();
    readonly SemaphoreSlim slots=new(6);
    readonly Dictionary<(int,int,int),List<MapFeature>> cache=[];
    readonly Dictionary<(int,int,int),DateTime> attempts=[];
    string? template; int maxZoom=14; bool loading,disposed; DateTime nextSource;
    public string? Status {get;private set;}
    public DateTime RetryAt {get;private set;}=DateTime.MaxValue;
    internal JsonObject VillageRoad(GeoPoint point)=>VillageRoadEvidence.Collect(point,cache.OrderBy(tile=>{
        var (z,x,y)=tile.Key;
        double size=Math.Pow(2,z),dx=Math.IEEERemainder(x+.5-(point.Longitude+180)/360*size,size);
        double dy=y+.5-(1-Math.Asinh(Math.Tan(point.Latitude*Math.PI/180))/Math.PI)*size/2;
        return dx*dx+dy*dy;
    }));
    public FantasyMap(UiCatalog catalog,Action changed)
    {
        this.changed=changed;http.DefaultRequestHeaders.UserAgent.ParseAdd($"IRLMMO.Desktop/{UpdateCheck.Current}");
        // Decode each original material once. UiCatalog freezes every bitmap,
        // making it safe to use from either the UI or rasterizer thread.
        foreach(var key in new[]{"fantasy_meadow_pattern","fantasy_lush_meadow_pattern","fantasy_forest_floor_pattern","fantasy_earth_pattern","fantasy_water_pattern","fantasy_road_cobble_warm","fantasy_road_dirt_path"})textures[key]=catalog.Art(key);
    }
    static Uri Provider(string url,Uri? basis=null)
    {
        var u=basis==null?new Uri(url):new Uri(basis,url);
        if(u.Scheme!="https"||!(u.Host=="openfreemap.org"||u.Host.EndsWith(".openfreemap.org",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Unexpected map source");
        return u;
    }
    async Task<byte[]> Fetch(Uri uri,int limit)
    {
        using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,lifetime.Token);response.EnsureSuccessStatusCode();
        using var stream=await response.Content.ReadAsStreamAsync(lifetime.Token);using var ms=new MemoryStream();byte[] buffer=new byte[32768];
        int n;while((n=await stream.ReadAsync(buffer,lifetime.Token))>0){if(ms.Length+n>limit)throw new InvalidDataException("Map response too large");ms.Write(buffer,0,n);}return ms.ToArray();
    }
    async Task Source()
    {
        if(loading||DateTime.UtcNow<nextSource||disposed)return;loading=true;Status="Loading OpenFreeMap terrain…";
        try{
            var styleUri=Provider("https://tiles.openfreemap.org/styles/liberty");var style=JsonNode.Parse(await Fetch(styleUri,4*1024*1024));var src=style.At("sources").At("openmaptiles")??throw new InvalidDataException("OpenMapTiles source missing");
            var baseUri=styleUri;if(src.At("url")!=null){baseUri=Provider(src.Str("url"),styleUri);src=JsonNode.Parse(await Fetch(baseUri,1024*1024))??throw new InvalidDataException("TileJSON missing");}
            var url=(src.At("tiles") as JsonArray)?.FirstOrDefault()?.GetValue<string>()??throw new InvalidDataException("Vector tile URL missing");
            // Keep literal placeholders, only resolve template after substituting coordinates.
            var sample=Provider(url.Replace("{z}","0").Replace("{x}","0").Replace("{y}","0"),baseUri);
            if(!url.Contains("{z}")||!url.Contains("{x}")||!url.Contains("{y}"))throw new InvalidDataException("Unsupported tile template");
            template=url.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?url:new Uri(baseUri,url.Replace("{","IRLMBRACEOPEN").Replace("}","IRLMBRACECLOSE")).AbsoluteUri.Replace("IRLMBRACEOPEN","{").Replace("IRLMBRACECLOSE","}");
            maxZoom=Math.Clamp(src.Int("maxzoom",14),0,22);Status=null;
        }catch(Exception){Status="Map source unavailable — retrying";nextSource=DateTime.UtcNow.AddSeconds(30);}finally{loading=false;if(!disposed)changed();}
    }
    async Task Load((int z,int x,int y) key)
    {
        bool acquired=false;try{await slots.WaitAsync(lifetime.Token);acquired=true;var u=Provider(template!.Replace("{z}",key.z.ToString()).Replace("{x}",key.x.ToString()).Replace("{y}",key.y.ToString()));var data=await Fetch(u,12*1024*1024);
            var decoded=await Task.Run(()=>Mvt.Decode(data),lifetime.Token);if(disposed)return;if(cache.Count>=96)cache.Remove(cache.Keys.First());cache[key]=decoded;Status=null;
        }catch(Exception){Status="Vector tiles unavailable — retrying";}finally{if(acquired)slots.Release();if(!disposed)changed();}
    }
    public void Draw(DrawingContext dc,Point camera,Point focus,double w,double h,int zoom,bool preview)
    {
        if(disposed||w<=0||h<=0)return;
        RetryAt=DateTime.MaxValue;PreparingVisibleTerrain=false;
        // All chunks share the same pixel grid. Moving the camera changes only
        // their screen positions, not their geometry, brush origins or pixels.
        // Keep fractional shifts in sync with projected actors at walking speed.
        double left=camera.X-focus.X,top=camera.Y-focus.Y;
        Brush meadow=Pattern("fantasy_meadow_pattern",256,new Point(-left,-top),"#9EAF69",winter:snowCover);
        dc.DrawRectangle(meadow,null,new Rect(0,0,w,h));
        if(!preview&&template==null){_=Source();if(!loading)RetryAt=nextSource;return;}
        int worldChunks=1<<zoom;
        int x0=(int)Math.Floor(left/ChunkSize),x1=(int)Math.Floor((left+w-.001)/ChunkSize),y0=(int)Math.Floor(top/ChunkSize),y1=(int)Math.Floor((top+h-.001)/ChunkSize);
        // Visible chunks first; prefetch one chunk beyond the viewport only
        // once all currently visible chunks are present.
        var needed=new List<(int x,int y,bool visible,double distance)>();
        for(int x=x0-1;x<=x1+1;x++)for(int y=y0-1;y<=y1+1;y++)
        {
            if(y<0||y>=worldChunks)continue;
            bool visible=x>=x0&&x<=x1&&y>=y0&&y<=y1;
            var key=(zoom,(x%worldChunks+worldChunks)%worldChunks,y);
            if(chunks.TryGetValue(key,out var bitmap))
            {
                recency[key]=++touch;
                if(visible){
                    dc.DrawImage(bitmap,new Rect(x*ChunkSize-left-Gutter,y*ChunkSize-top-Gutter,RasterSize,RasterSize));
                    double night=SceneSun.Darkness(WorldLight.Minute);
                    if(night>0 && waterMasks.TryGetValue(key,out var water)){
                        dc.PushTransform(new TranslateTransform(x*ChunkSize-left,y*ChunkSize-top));
                        dc.PushClip(new RectangleGeometry(new Rect(0,0,ChunkSize,ChunkSize)));
                        dc.PushOpacity(.72*night);
                        dc.DrawGeometry(Ripples,null,water);
                        dc.Pop();dc.Pop();dc.Pop();
                    }
                }
            }
            else needed.Add((x,y,visible,(x*ChunkSize+ChunkSize/2-camera.X)*(x*ChunkSize+ChunkSize/2-camera.X)+(y*ChunkSize+ChunkSize/2-camera.Y)*(y*ChunkSize+ChunkSize/2-camera.Y)));
        }
        PreparingVisibleTerrain=needed.Any(n=>n.visible);
        if(rasterBusy)return;
        if(DateTime.UtcNow<rasterRetry){RetryAt=rasterRetry;return;}
        // Build only the most useful available chunk. Tile downloads are
        // separately asynchronous; a missing source tile cannot block pan.
        foreach(var item in needed.OrderByDescending(n=>n.visible).ThenBy(n=>n.distance))
        {
            var key=(zoom,(item.x%worldChunks+worldChunks)%worldChunks,item.y);
            int gx=key.Item2,gy=key.Item3;
            if(preview)
            {
                var anchor=WorldMap.Pixel(new GeoPoint(48.4284,-123.3656),zoom);
                var scale=Math.Pow(2,zoom-18);
                pendingRaster=PublishChunkAsync(key,previewFeatures,1,new Point(anchor.X-gx*ChunkSize,anchor.Y-gy*ChunkSize),scale,preview:true);
                break;
            }
            int z=Math.Min(zoom,maxZoom),factor=1<<(zoom-z);
            var source=(z,gx/factor,gy/factor);
            if(cache.TryGetValue(source,out var features))
            {
                pendingRaster=PublishChunkAsync(key,features,512.0*factor,new Point(-(gx%factor)*ChunkSize,-(gy%factor)*ChunkSize),1,preview:false);
                break;
            }
            if(!attempts.TryGetValue(source,out var at)||DateTime.UtcNow-at>TimeSpan.FromSeconds(30))
            {
                if(attempts.Count>512)attempts.Clear();at=DateTime.UtcNow;attempts[source]=at;_=Load(source);
            }
            if(at.AddSeconds(30)<RetryAt)RetryAt=at.AddSeconds(30);
        }
    }
    async Task PublishChunkAsync((int zoom,int x,int y) key,List<MapFeature> features,double span,Point offset,double previewScale,bool preview)
    {
        rasterBusy=true;
        try
        {
            var winter=snowCover;
            Geometry? water=null;
            var image=await rasterWorker.RenderAsync(()=>RasterChunk(key,features,span,offset,previewScale,preview,winter,g=>water=g));
            if(disposed||winter!=snowCover)return;
            if(chunks.Count>=MaxCachedChunks)
            {
                var victim=recency.MinBy(p=>p.Value).Key;chunks.Remove(victim);waterMasks.Remove(victim);recency.Remove(victim);
            }
            if(water!=null)waterMasks[key]=water;
            chunks[key]=image;recency[key]=++touch;rendered++;
        }
        catch(Exception){if(!disposed){rasterRetry=DateTime.UtcNow.AddSeconds(2);RetryAt=rasterRetry;}}
        finally{rasterBusy=false;if(!disposed)changed();}
    }
    BitmapSource RasterChunk((int zoom,int x,int y) key,List<MapFeature> features,double span,Point offset,double previewScale,bool preview,bool winter,Action<Geometry> publishWater)
    {
        var visual=new DrawingVisual();
        var origin=new Point(-key.x*(double)ChunkSize,-key.y*(double)ChunkSize);
        using(var dc=visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(Gutter,Gutter));
            dc.DrawRectangle(Pattern("fantasy_meadow_pattern",256,origin,"#9EAF69",winter:winter),null,new Rect(-Gutter,-Gutter,RasterSize,RasterSize));
            // Road strokes and labels can extend outside a feature's extent:
            // include a border so cached chunks join without broken roads.
            double ppm=512*Math.Pow(2,key.zoom)/(2*Math.PI*6378137);
            double margin=Math.Max(160,12*ppm);
            var selection=new Rect(-margin,-margin,ChunkSize+2*margin,ChunkSize+2*margin);
            Point Project(Point p,int extent)=>preview?new Point(offset.X+p.X*previewScale,offset.Y+p.Y*previewScale):new Point(offset.X+p.X/extent*span,offset.Y+p.Y/extent*span);
            var local=features.Where(f=>{
                if(f.Bounds.IsEmpty)return false;
                var a=Project(f.Bounds.TopLeft,f.Extent);var b=Project(f.Bounds.BottomRight,f.Extent);
                return selection.IntersectsWith(new Rect(a,b));
            }).ToList();
            var water=new GeometryGroup{FillRule=FillRule.Nonzero};
            foreach(var f in local.Where(f=>f.Layer=="water"&&f.Type==3))water.Children.Add(Shape(f,Project,true));
            if(water.Children.Count>0){water.Freeze();publishWater(water);}
            Paint(dc,local,Project,origin,key.zoom,winter);
            dc.Pop();
        }
        var bmp=new RenderTargetBitmap(RasterSize,RasterSize,96,96,PixelFormats.Pbgra32);
        bmp.Render(visual);bmp.Freeze();return bmp;
    }
    // Offline smoke tests can wait for the same asynchronous chunks displayed
    // in the real client, instead of capturing the initial loading background.
    internal async Task WarmPreviewAsync(Point camera,Point focus,double w,double h,int zoom)
    {
        for(int i=0;i<100&&!disposed;i++)
        {
            long previous=rendered;var drawing=new DrawingGroup();
            using(var dc=drawing.Open())Draw(dc,camera,focus,w,h,zoom,true);
            if(pendingRaster!=null)await pendingRaster;
            if(rendered==previous&&!rasterBusy)break;
        }
    }
    static List<MapFeature> PreviewFeatures()
    {
        MapFeature F(string layer,int type,string cls,params Point[] points)=>new(layer,type,1,new(){["class"]=cls},[points]);
        return [
            F("landcover",3,"wood",new(-1400,-1000),new(-285,-1000),new(-190,-350),new(-330,-90),new(-590,-200),new(-1400,-100)),
            F("park",3,"park",new(180,-600),new(830,-600),new(790,-170),new(450,-90),new(190,-170)),
            F("water",3,"river",new(420,80),new(590,-15),new(840,20),new(1400,-200),new(1400,1000),new(690,1000),new(750,350),new(440,230)),
            F("landuse",3,"residential",new(-240,-180),new(180,-180),new(210,250),new(-250,330)),
            F("transportation",2,"residential",new(-1300,100),new(-300,100),new(-125,85),new(140,100),new(355,40)),
            F("transportation",2,"residential",new(-125,-1000),new(-125,85),new(-120,360),new(120,600)),
            F("transportation",2,"path",new(140,100),new(245,-120),new(380,-210),new(780,-250)),
            F("transportation",2,"service",new(-125,85),new(-320,-100),new(-390,-320))
        ];
    }
    static Brush Solid(string hex,double opacity=1)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)){Opacity=opacity};
    Brush Pattern(string key,double size,Point origin,string fallback,double opacity=1,bool winter=false)
    {
        var img=winter&&winterTextures.TryGetValue(key,out var snow)?snow:textures.GetValueOrDefault(key);
        if(img==null)return Solid(fallback,opacity);
        return new ImageBrush(img){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(origin.X%size,origin.Y%size,size,size),Stretch=Stretch.Fill,Opacity=opacity};
    }
    static Geometry Shape(MapFeature f,Func<Point,int,Point> project,bool closed)
    {
        var g=new StreamGeometry{FillRule=FillRule.Nonzero};using(var ctx=g.Open())foreach(var path in f.Parts){if(path.Length<2)continue;ctx.BeginFigure(project(path[0],f.Extent),closed,closed);ctx.PolyLineTo(path.Skip(1).Select(p=>project(p,f.Extent)).ToArray(),true,false);}g.Freeze();return g;
    }
    void Paint(DrawingContext dc,List<MapFeature> features,Func<Point,int,Point> project,Point origin,int zoom,bool winter)
    {
        void Fill(Func<MapFeature,bool> predicate,Brush brush,Pen? pen=null){foreach(var f in features.Where(f=>f.Type==3&&predicate(f)))dc.DrawGeometry(brush,pen,Shape(f,project,true));}
        Fill(f=>f.Layer=="landuse",Solid(winter?"#D7EAF9":"#9EAF69",.38));
        Fill(f=>f.Layer=="landuse"&&f.Class is "residential" or "commercial" or "retail",Pattern("fantasy_meadow_pattern",256,origin,"#9EAF69",.90,winter));
        Fill(f=>f.Layer=="landuse"&&f.Class is "agriculture" or "farmland" or "farm" or "allotments",Pattern("fantasy_meadow_pattern",256,origin,"#9EAF69",.88,winter));
        Fill(f=>f.Layer=="park",Pattern("fantasy_lush_meadow_pattern",256,origin,"#7C9856",.96,winter),new Pen(Solid("#5E7C3E",.16),.72));
        Fill(f=>f.Layer=="landcover"&&f.Class is "grass" or "meadow" or "farmland",Pattern("fantasy_lush_meadow_pattern",256,origin,"#7C9856",.90,winter));
        Fill(f=>f.Layer=="landcover"&&f.Class is "wood" or "forest",Pattern("fantasy_forest_floor_pattern",256,origin,"#57734A",.96,winter));
        Fill(f=>f.Layer=="landcover"&&f.Class is "sand" or "rock" or "bare_ground" or "scrub",Pattern("fantasy_earth_pattern",256,origin,"#B4A477",.90));
        Fill(f=>f.Layer=="water",Pattern("fantasy_water_pattern",256,origin,"#34798A",.98),new Pen(Solid("#285F6D",.84),1.6));
        foreach(var f in features.Where(f=>f.Layer=="waterway"&&f.Type==2))dc.DrawGeometry(null,new Pen(Solid("#34798A",.95),f.Class=="river"?7:3.2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},Shape(f,project,false));
        var paved=new GeometryGroup{FillRule=FillRule.Nonzero};var dirt=new GeometryGroup{FillRule=FillRule.Nonzero};double ppm=512*Math.Pow(2,zoom)/(2*Math.PI*6378137);
        foreach(var f in features.Where(f=>f.Layer=="transportation"&&f.Type==2)){
            bool path=f.Class is "path" or "track" or "footway" or "cycleway" or "bridleway";
            double half=f.Class switch{"motorway" or "trunk" or "primary" or "secondary" or "tertiary"=>10.8,"minor" or "street" or "residential" or "living_street"=>8.2,"service" or "pedestrian"=>6.6,"path" or "track" or "footway" or "cycleway" or "bridleway"=>3.4,_=>0};
            if(half==0)continue;var g=Shape(f,project,false).GetWidenedPathGeometry(new Pen(Brushes.White,half*2*ppm){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round});(path?dirt:paved).Children.Add(g);
        }
        dc.DrawGeometry(Pattern("fantasy_road_dirt_path",232,origin,"#A98B5C"),null,dirt);
        dc.DrawGeometry(Pattern("fantasy_road_cobble_warm",184,origin,"#A79A80"),null,paved);
        var names=new HashSet<string>();
        foreach(var f in features.Where(f=>f.Layer=="transportation_name"&&f.Type==2)){
            var name=f.Tags.GetValueOrDefault("name:en",f.Tags.GetValueOrDefault("name",""));if(name.Length==0||!names.Add(name))continue;
            var text=new FormattedText(name,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,Solid("#524A37"),1);
            foreach(var part in f.Parts){if(part.Length<2)continue;var points=part.Select(p=>project(p,f.Extent)).ToArray();var segment=Enumerable.Range(1,points.Length-1).OrderByDescending(i=>(points[i]-points[i-1]).Length).First();var a=points[segment-1];var b=points[segment];
                if((b-a).Length<text.Width+12)continue;var mid=new Point((a.X+b.X)/2,(a.Y+b.Y)/2);var angle=Math.Atan2(b.Y-a.Y,b.X-a.X)*180/Math.PI;if(angle>90)angle-=180;if(angle<-90)angle+=180;dc.PushTransform(new RotateTransform(angle,mid.X,mid.Y));var label=text.BuildGeometry(new Point(mid.X-text.Width/2,mid.Y-text.Height/2));dc.DrawGeometry(null,new Pen(Solid("#EAD9A8",.85),2.5),label);dc.DrawGeometry(Solid("#524A37"),null,label);dc.Pop();break;
            }
        }
    }
    public void Dispose(){disposed=true;lifetime.Cancel();http.Dispose();rasterWorker.Dispose();}
}
