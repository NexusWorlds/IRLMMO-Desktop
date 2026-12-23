using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed record SeasonOffer(string Id,string Hash,long Bytes,int Lease,bool GuildCourt=false)
{
    internal static SeasonOffer? Parse(JsonNode reply)
    {
        if(reply is not JsonObject obj || !obj.ContainsKey("active"))throw new InvalidDataException();
        if(reply["active"] is not {} active)return null;
        var offer=new SeasonOffer(active.Str("id"),active.Str("sha256"),active.Long("bytes"),active.Int("leaseSeconds"),active.Bool("guildCourt"));
        if(!Regex.IsMatch(offer.Id,@"\A[a-z][a-z0-9_]{0,47}\z")||!Regex.IsMatch(offer.Hash,@"\A[A-F0-9]{64}\z")||
           offer.Bytes is <1 or >33554432 || offer.Lease is <1 or >600)throw new InvalidDataException();
        return offer;
    }
}
internal sealed record SeasonScene(int Snow,bool World,bool Home,bool Guild,Dictionary<string,BitmapSource> Art,string SeasonId="")
{
    bool Enabled(string zone)=>zone switch {"world"=>World,"home"=>Home,"guild"=>Guild,_=>false};
    internal bool SnowCover(string zone)=>SeasonId=="frostlight" && Enabled(zone);
    internal int Intensity(string zone)=>Enabled(zone)?Snow:0;
    internal int FlakeCount(string zone)=>zone=="world"?(Intensity(zone)*7+2)/5:Intensity(zone);
}
internal sealed class SeasonPack(string directory)
{
    static readonly SemaphoreSlim Gate=new(1,1);
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
    internal static async Task<Stream> Download(Uri origin,SeasonOffer offer,CancellationToken token)
    {
        if(origin.Scheme!="https" || origin.UserInfo!="")throw new InvalidDataException();
        return await Client.GetStreamAsync(new Uri(origin,"/content/seasons/"+offer.Hash+".irlseason"),token);
    }

    void RemoveOld(string? keep)
    {
        if(!Directory.Exists(directory))return;
        foreach(var path in Directory.EnumerateFiles(directory)){
            var name=Path.GetFileName(path);
            if(name!=keep+".irlseason"&&Regex.IsMatch(name,@"\A[A-F0-9]{64}[.](irlseason|part)\z"))File.Delete(path);
        }
    }
    internal async Task Clear()
    {
        await Gate.WaitAsync();
        try { RemoveOld(null); }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
        finally { Gate.Release(); }
    }

    internal async Task<SeasonScene> Load(SeasonOffer offer,Func<Task<Stream>> fetch,CancellationToken token)
    {
        await Gate.WaitAsync(token);
        try {
            Directory.CreateDirectory(directory);
            RemoveOld(offer.Hash);
            var path=Path.Combine(directory,offer.Hash+".irlseason");
            var part=Path.Combine(directory,offer.Hash+".part");
            bool Valid(string file){
                if(!File.Exists(file)||new FileInfo(file).Length!=offer.Bytes)return false;
                using var input=File.OpenRead(file);
                return Convert.ToHexString(SHA256.HashData(input))==offer.Hash;
            }
            try {
                if(!Valid(path)){
                    File.Delete(path);
                    using(var input=await fetch())
                    using(var output=new FileStream(part,FileMode.CreateNew,FileAccess.Write)){
                        var buffer=new byte[32768];
                        for(int n;(n=await input.ReadAsync(buffer,token))>0;){
                            if(output.Length+n>offer.Bytes)throw new InvalidDataException();
                            await output.WriteAsync(buffer.AsMemory(0,n),token);
                        }
                    }
                    if(!Valid(part))throw new InvalidDataException();
                }
                var scene=Read(File.Exists(path)?path:part,offer.Id);
                token.ThrowIfCancellationRequested();
                if(!File.Exists(path))File.Move(part,path);
                return scene;
            } catch { File.Delete(path); throw; }
            finally { File.Delete(part); }
        } finally { Gate.Release(); }
    }

    static SeasonScene Read(string path,string id)
    {
        using var zip=ZipFile.OpenRead(path);
        var art=new Dictionary<string,BitmapSource>();
        JsonNode? config=null;
        long pixels=0, budget=33554432;
        foreach(var entry in zip.Entries){
            bool meta=entry.FullName=="scene.json";
            if(entry.Length>(meta?4096:8388608)||(budget-=entry.Length)<0)throw new InvalidDataException();
            using var stream=entry.Open();
            var data=new byte[checked((int)entry.Length)];
            stream.ReadExactly(data);
            if(stream.ReadByte()!=-1)throw new InvalidDataException();
            if(meta){
                if(config!=null)throw new InvalidDataException();
                config=JsonNode.Parse(data)??throw new InvalidDataException();
                continue;
            }
            if(art.Count>=20||!Regex.IsMatch(entry.FullName,@"\Aart/(village_building_[a-z0-9_]{1,40}|home_yard_starter|home_yard_expanded_cottage|guild_hall_courtyard)_v1\.png\z"))
                throw new InvalidDataException();
            using var source=new MemoryStream(data);
            var frame=new PngBitmapDecoder(source,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None).Frames[0];
            if(frame.PixelWidth is <1 or >2048||frame.PixelHeight is <1 or >2048||(pixels+=(long)frame.PixelWidth*frame.PixelHeight)>8000000)
                throw new InvalidDataException();
            var image=new WriteableBitmap(frame);
            image.Freeze();
            art.Add(entry.FullName[4..^4],image);
        }
        if(config==null||config.Int("schema")!=1||config.Str("id")!=id||config["snow"] is not {} snow||
           snow.GetValue<int>() is <0 or >100)throw new InvalidDataException();
        return new(snow.GetValue<int>(),config["world"]!.GetValue<bool>(),config["home"]!.GetValue<bool>(),config["guild"]!.GetValue<bool>(),art,id);
    }
}
