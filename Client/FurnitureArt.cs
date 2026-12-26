using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json;
using IRLMMO.Walls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal static class FurnitureArt
{
    const string Prefix="item.home.furniture.";
    sealed record Book(Dictionary<string,JsonNode> Items, Dictionary<string,WallRun[]> Walls);
    static readonly WindowsPacks.Resource<Book> Catalog=new(_=>Load());
    internal static WallRun[] Runs(string asset)=>Catalog.Value.Walls.GetValueOrDefault(asset)??[];
    static readonly WindowsPacks.Resource<Dictionary<string,BitmapSource>> Cache=new(_=>new());
    static Book Load(){
        try {
            var doc=JsonNode.Parse(MediaArchive.Read("furniture/catalog.json"));
            if(doc.Int("schema")!=1||doc==null)return new([],[]);
            var all=new Dictionary<string,JsonNode>();
            foreach(var row in doc.Rows("entries")){
                var key=row.Str("id");
                if(!key.StartsWith(Prefix,StringComparison.Ordinal)||row.Int("width") is <5 or >1500 ||
                   row.Int("depth") is <5 or >1500||row.Int("liftCm") is <-700 or >700||row["art"] is not JsonArray {Count:4})continue;
                row["key"]=key;all.Add(key,row);
            }
            var runs=doc["wallRuns"]?.Deserialize<Dictionary<string,int[][]>>()??[];
            return new(all,runs.ToDictionary(k=>k.Key,k=>WallRun.Read(k.Value)));
        } catch(Exception){return new([],[]);}
    }
    internal static JsonNode? Find(string key)=>key.StartsWith(Prefix,StringComparison.Ordinal)?Catalog.Value.Items.GetValueOrDefault(key):null;
    internal static WallRun? Wall(string asset,JsonNode? art,Point anchor,double angle)=>
        art.Bool("wall")?WallRun.At(Runs(asset),(int)anchor.X,(int)anchor.Y,(int)angle):null;
    internal static Vector Offset(string asset,JsonNode? art,Point anchor,double angle)=>
        Wall(asset,art,anchor,angle)?.Offset(art.Int("liftCm"))??new Vector(0,art.Str("rotation")=="upright"?art.Int("liftCm"):0);
    internal static int Facing(JsonNode row,double angle)=>row.Str("rotation")=="directional"?((int)((angle%360+405)%360))/90:0;
    internal static BitmapSource? Image(string key,double angle=0){
        if(Find(key) is not {} row)return null;
        try {
            var art=row["art"]!;
            string hash=art[Facing(row,angle)]!.GetValue<string>();
            if(hash=="")hash=art[0]!.GetValue<string>();
            var cache=Cache.Value;
            lock(cache){
                if(cache.TryGetValue(hash,out var old))return old;
                var page=JsonNode.Parse(MediaArchive.Read($"furniture/page{Convert.ToInt32(hash[..1],16)}.json"));
                var bytes=Convert.FromBase64String(page.Str(hash));
                if(bytes.Length>3145728||hash!=Convert.ToHexString(SHA256.HashData(bytes)))return null;
                using var stream=new MemoryStream(bytes);
                var frame=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None).Frames[0];
                if(frame.PixelWidth>1024||frame.PixelHeight>1024)return null;
                var image=new WriteableBitmap(frame); image.Freeze();
                if(cache.Values.Sum(v=>v.PixelWidth*v.PixelHeight)+image.PixelWidth*image.PixelHeight>6291456)cache.Clear();
                return cache[hash]=image;
            }
        }catch(Exception){return null;}
    }
    internal static byte GlowAlpha(JsonNode row,long elapsedMs,double phase=0){
        int brightness=Math.Clamp(row.Int("brightnessPercent",100),0,200);
        brightness=(int)(brightness+(Math.Clamp(row.Int("nightBrightnessPercent",brightness),0,200)-brightness)*phase);
        if(brightness==0||row.Str("glow")=="none")return 0;
        int pulse=135+(int)(32*Math.Sin(elapsedMs/600d));
        return (byte)Math.Min(255,pulse*brightness/100);
    }
    internal static bool Draw(DrawingContext dc,string key,Point center,double scale,double angle,WallRun? wall=null){
        if(Find(key) is not {} row||Image(key,angle) is not {} image)return false;
        var w=row.Int("width")*scale;var h=row.Int("depth")*scale;
        int facing=Facing(row,angle);
        if(facing%2==1&&row.Bool("swapAxes"))(w,h)=(h,w);
        else if(facing!=0&&row["art"]![facing]!.ToString()!="")w=Math.Min(2*w,h*image.PixelWidth/image.PixelHeight);
        dc.PushTransform(new TranslateTransform(center.X,center.Y));
        if(row.Str("rotation")=="rotate")dc.PushTransform(new RotateTransform(-angle));
        var lift=row.Int("liftCm");
        var offset=wall?.Offset(lift)??new Vector(0,lift);
        dc.PushTransform(new TranslateTransform(offset.X*scale,-offset.Y*scale));
        var light=row.Str("glow") switch {
            "firelight"=>Color.FromRgb(255,173,51),"arcane"=>Color.FromRgb(192,85,255),
            "frost"=>Color.FromRgb(97,221,255),"nature"=>Color.FromRgb(106,240,130),_=>Colors.Transparent};
        byte alpha=light.A>0?(byte)(GlowAlpha(row,SceneSun.Steady?0:Environment.TickCount64,SceneSun.Darkness(WorldLight.Minute))*SceneSun.Power):(byte)0;
        if(alpha>0){
            double radius=Math.Max(w,h)*.775;
            var outside=light;outside.A=0;light.A=alpha;
            dc.DrawRectangle(new RadialGradientBrush(light,outside),null,new Rect(-radius,-radius,radius*2,radius*2));
        }
        if(wall is {Side:not 0} r)dc.PushTransform(new MatrixTransform(r.Plane(key)));
        dc.DrawImage(image,new Rect(-w/2,-h/2,w,h));
        if(wall is {Side:not 0})dc.Pop();
        dc.Pop();
        if(row.Str("rotation")=="rotate")dc.Pop();
        dc.Pop();
        return true;
    }
}
