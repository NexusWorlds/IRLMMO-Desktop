using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal static class SeasonTests
{
    static void CheckSnow(Action<bool,string> check, SeasonScene winter)
    {
        var origin=new SnowCamera(new Point(200,100),new Point(160,120),1024);
        var camera=origin;
        var layer=new SeasonLayer(_=>{},()=>camera);
        var box=new Rect(0,0,320,240);
        layer.Measure(box.Size);
        layer.Arrange(box);
        byte[] Render(SeasonScene? scene,string zone,long time) {
            layer.UpdateWeather(scene,zone,time);
            layer.UpdateLayout();
            var target=new RenderTargetBitmap(320,240,96,96,PixelFormats.Pbgra32);
            target.Render(layer);
            var pixels=new byte[320*240*4];
            target.CopyPixels(pixels,320*4,0);
            return pixels;
        }
        var first=Render(winter,"world",12000);
        int edge=0,centre=0;
        for(int i=0;i<first.Length;i+=4){
            // Premultiplied red composited over white. The rim must be distinct even on a white roof.
            if(first[i+3]-first[i+2]>=75&&first[i]>first[i+2])edge++;
            if(first[i+2]>210)centre++;
        }
        check(!layer.IsHitTestVisible&&edge>250&&centre>180,"Frostlight has visible blue edges and bright centres over white without intercepting input");
        camera=origin with {Target=new Point(230,88)};
        var moved=Render(winter,"world",12000);
        int matches=0;
        for(int y=6;y<222;y++)for(int x=36;x<314;x++){
            int source=(y*320+x)*4+3;
            if(first[source]>160&&Math.Abs(first[source]-moved[source+(12*320-30)*4])<=2)matches++;
        }
        check(matches>160&&!first.SequenceEqual(moved),"camera translates rendered snow with the ground at frozen time");
        camera=origin;
        check(first.SequenceEqual(Render(winter,"world",12000)),"returning to the same camera restores the field");
        check(new SnowCamera(new Point(1,100),default,1024).ShiftFrom(new(new Point(1023,100),default,1024))==new Vector(-2,0)
            &&new SnowCamera(new Point(400,200),origin.Focus,2048).ShiftFrom(origin)==default,
            "weather projection crosses the map seam and zooms without changing the target");
        var yard=new SnowCamera(default,new Point(13,28));
        check(yard.ShiftFrom(new(default,new Point(43,16)))==new Vector(-30,12)&&yard.ShiftFrom(yard)==default,
            "yard snow tracks the projected origin and stops at the clamped edge");
        check(!first.SequenceEqual(Render(winter,"world",12500)),"flakes move between two half-second captures");
        check(Render(winter,"home",13000).Any(b=>b!=0)&&Render(winter,"guild",13500).Any(b=>b!=0)
            &&Render(winter,"tavern",14000).All(b=>b==0)&&Render(winter with {Snow=0},"world",14500).All(b=>b==0)
            &&Render(winter,"world",15000).Any(b=>b!=0)&&Render(null,"world",15500).All(b=>b==0),
            "outdoor snowfall clears indoors, at zero intensity and on lease expiry");
    }
    internal static async Task Run(Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory("season-");
        try {
            var cache=new SeasonPack(dir.FullName);
            using var fixture=new MemoryStream();
            using(var zip=new ZipArchive(fixture,ZipArchiveMode.Create,true)){
                using var writer=new StreamWriter(zip.CreateEntry("scene.json").Open());
                writer.Write("""{"schema":1,"id":"christmas","snow":60,"world":true,"home":true,"guild":false}""");
            }
            var data=fixture.ToArray();
            var hash=Convert.ToHexString(SHA256.HashData(data));
            var offer=SeasonOffer.Parse(new JsonObject {["active"]=new JsonObject {
                ["id"]="christmas",["sha256"]=hash,["bytes"]=data.Length,["leaseSeconds"]=300}})!;
            int calls=0;
            Task<Stream> Fetch(){calls++; return Task.FromResult<Stream>(new MemoryStream(data));}
            var scene=await cache.Load(offer,Fetch,default);
            check(scene.Intensity("world")==60&&scene.Intensity("home")==60&&scene.Intensity("guild")==0&&scene.Intensity("tavern")==0,"season weather respects outdoor scopes");
            await cache.Load(offer,Fetch,default);
            var winter=scene with {SeasonId="frostlight",Guild=true};
            CheckSnow(check,winter);
            check(winter.FlakeCount("world")==84&&winter.FlakeCount("home")==60&&winter.FlakeCount("guild")==60
                &&winter.FlakeCount("")==0&&(winter with {Snow=100}).FlakeCount("world")==140
                &&(winter with {Snow=72}).FlakeCount("world")==101,"denser world snow without changing yard counts");
            check(!scene.SnowCover("world")&&winter.SnowCover("home")&&winter.SnowCover("guild")
                &&!winter.SnowCover("tavern")&&!(winter with {World=false}).SnowCover("world")
                &&(winter with {World=false}).FlakeCount("world")==0&&(winter with {Snow=0}).SnowCover("world")
                &&(winter with {Snow=0}).FlakeCount("world")==0,"Frostlight ground follows zone and is independent of motion");
            check(calls==1,"verified seasonal archive reused");
            File.WriteAllText(Path.Combine(dir.FullName,"inventory.irlpak"),"keep");
            await cache.Clear();
            check(dir.GetFiles().Single().Name=="inventory.irlpak" && SeasonOffer.Parse(new JsonObject{["active"]=null})==null,"season ending preserves permanent files");
            data[0]^=1;
            bool rejected=false;
            try { await cache.Load(offer,Fetch,default); } catch(InvalidDataException){rejected=true;}
            check(rejected&&dir.GetFiles().Length==1,"invalid seasonal transfer removed");
            if(Environment.GetEnvironmentVariable("IRLMMO_SEASON_SAMPLE") is {} path){
                using var bundle=ZipFile.OpenRead(path);
                using var input=bundle.GetEntry("definition.json")!.Open();
                var meta=JsonNode.Parse(input)!;
                var exported=SeasonOffer.Parse(new JsonObject{["active"]=new JsonObject{
                    ["id"]=meta.Str("id"),["sha256"]=meta.Str("sha256"),["bytes"]=meta.Long("bytes"),["leaseSeconds"]=300}})!;
                var sample=await cache.Load(exported,()=>Task.FromResult(bundle.GetEntry(exported.Hash+".irlseason")!.Open()),default);
                check(sample.Art.Count==20&&sample.Art.Values.All(i=>i.IsFrozen)&&sample.Intensity("guild")==60,"editor Christmas preview pack with all 20 images");
            }
        } finally {dir.Delete(true);}
    }
}
