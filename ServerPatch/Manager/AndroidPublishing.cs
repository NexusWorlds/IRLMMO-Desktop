using IRLMMO.Content;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReleaseManager;

internal record AndroidCatalog(string Format,int Build,long Revision,PackFile[] Files)
{
    public PackFile[] Changed=>Files.Where(f=>f.Parts.Length!=0).ToArray();
    public string Summary=>$"Android build {Build}    Revision {Revision}\n"+
        (Changed.Length==0?"Restore all bundled packs. No downloads.":
        $"{Changed.Length} changed {(Changed.Length==1?"file":"files")}    {Math.Ceiling(Changed.Sum(f=>f.Bytes)/10000d)/100:F2} MB from the original build\n"+string.Join(", ",Changed.Select(f=>f.Name)));
}
internal record ContentReview(string Source,string Id,string? Previous,AndroidCatalog? Catalog,WindowsCatalog? Windows,
    string? DesktopId,int Shared)
{
    internal string Summary=>string.Join("\n",new[]{Catalog?.Summary,AndroidPublishing.Describe(Windows),
        Shared>0?$"{Shared} shared transfer {(Shared==1?"piece":"pieces")} stored once.":null}.Where(s=>s!=null));
}

internal static class AndroidPublishing
{
    static readonly string[] Names={"avatar.irlpak","pets.irlpak","enemies.irlpak","inventory.irlpak","combat-vfx.irlpak",
        "documents.irlpak","media.index","world.irlpak","crafting.irlpak","interiors.irlpak","interface.irlpak","music.irlpak","sounds.irlpak"};
    public static string Key(string root)=>Path.Combine(root,"android-content-public.pem");
    public static string Active(string root)=>Path.Combine(root,"android.json");
    static string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
    static bool Digest(string h)=>h.Length==64 && h.All(char.IsAsciiHexDigitUpper);
    static AndroidCatalog Parse(string root,byte[] raw)
    {
        if(raw.Length is <1 or >16384)throw new InvalidDataException("Android catalog size");
        using var rsa=Publishing.OpenKey(File.ReadAllText(Key(root)));
        using var doc=JsonDocument.Parse(raw);
        var b=doc.RootElement.GetProperty("payload").GetBytesFromBase64();
        var s=doc.RootElement.GetProperty("signature").GetBytesFromBase64();
        if(!rsa.VerifyData(b,s,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
            throw new InvalidDataException("Invalid signature. Check the pinned Android key.");
        var data=JsonSerializer.Deserialize<AndroidCatalog>(b,Publishing.Json)!;
        if(data.Format!="irlmmo-android-packs-v1"||data.Build<=0||data.Revision<=0||data.Files.Length!=Names.Length||
            !Names.ToHashSet().SetEquals(data.Files.Select(f=>f.Name))||data.Files.Sum(f=>f.Bytes)>536870912)
            throw new InvalidDataException("Incompatible Android catalog.");
        foreach(var f in data.Files)
        {
            int limit=f.Name switch{"media.index"=>2,"documents.irlpak"=>8,"combat-vfx.irlpak"=>16,
                "enemies.irlpak"=>48, "avatar.irlpak" or "inventory.irlpak" or "pets.irlpak"=>32,_=>128};
            if(!Digest(f.Sha256)||f.Bytes<12||f.Bytes>limit*1048576L||
               (f.Parts.Length!=0&&f.Parts.Length!=(f.Bytes+8388607)/8388608)||!f.Parts.All(Digest))
                throw new InvalidDataException("Invalid signed descriptor for "+f.Name);
        }
        return data;
    }
    internal static AndroidCatalog? Current(string root)=>File.Exists(Active(root))?Parse(root,File.ReadAllBytes(Active(root))):null;
    static byte[] Entry(ZipArchive z,string name,long expected)
    {
        var e=z.GetEntry(name)??throw new InvalidDataException("Missing "+name);
        if(e.Length<1||e.Length>expected||(name is not ("android.json" or "windows.json")&&e.Length!=expected))throw new InvalidDataException("Wrong length for "+name);
        using var src=e.Open();
        var b=new byte[(int)e.Length];
        src.ReadExactly(b);
        if(src.ReadByte()!=-1)throw new InvalidDataException("Overlong "+name);
        return b;
    }
    static void Atomic(string path,byte[] bytes)
    {
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            File.Move(tmp,path,true);
        }
        finally {File.Delete(tmp);}
    }
    internal static string? Describe(WindowsCatalog? w)=>w==null?null:
        $"Windows {w.Build}    Revision {w.Revision}\n"+(w.Files.Length==0?"Restore bundled Windows packs. No downloads.":
        $"{Math.Ceiling(w.Files.Sum(f=>f.Bytes)/10000d)/100:F2} MB from the original build    "+string.Join(", ",w.Files.Select(f=>f.Name)));

    internal static WindowsCatalog? Desktop(string root)
    {
        var path=Path.Combine(root,"manifest.json");
        if(!File.Exists(path))return null;
        var key=Path.Combine(root,"windows-public.pem");
        var active=Publishing.Inspect(path,key);
        var raw=JsonNode.Parse(File.ReadAllBytes(path))!["content"];
        return raw==null?null:WindowsCatalog.Verify(JsonSerializer.SerializeToUtf8Bytes(raw),File.ReadAllText(key),active.Release.Version);
    }
    internal static ContentReview Inspect(string root,string source,ContentReview? commit=null)
    {
        using var z=ZipFile.OpenRead(source);
        bool win=z.GetEntry("windows.json")!=null,mobile=z.GetEntry("android.json")!=null;
        if(!win&&!mobile)throw new InvalidDataException("Select a signed content ZIP.");
        using var desktopLock=!win||commit==null?null:new FileStream(Path.Combine(root,"publish.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        using var mobileLock=!mobile||commit==null?null:new FileStream(Path.Combine(root,".android-publish.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        byte[] bytes=mobile?Entry(z,"android.json",16384):[];
        var next=mobile?Parse(root,bytes):null;
        var current=mobile&&File.Exists(Active(root))?File.ReadAllBytes(Active(root)):null;
        if(current!=null)
        {
            var old=Parse(root,current);
            if(next!.Build<old.Build||next.Build==old.Build&&next.Revision<=old.Revision)
                throw new InvalidDataException("Android content already published or older. Sign a fresh revision.");
        }
        var path=Path.Combine(root,"manifest.json");
        string? previous=null;
        WindowsCatalog? desktop=null;
        byte[] windows=[],prior=[],pending=[];
        if(win)
        {
            if(!File.Exists(path))throw new InvalidDataException("Publish the matching signed Windows app first.");
            var key=Path.Combine(root,"windows-public.pem");
            var snapshot=Publishing.Inspect(path,key);
            prior=File.ReadAllBytes(path);
            previous=Hash(prior);
            if(previous!=snapshot.Id)throw new InvalidDataException("Windows feed changed. Review again.");
            windows=Entry(z,"windows.json",14000);
            desktop=WindowsCatalog.Verify(windows,File.ReadAllText(key),snapshot.Release.Version);
            if(Desktop(root)?.Revision>=desktop.Revision)
                throw new InvalidDataException("Windows content already published or older. Sign a fresh revision.");
            if(next!=null&&desktop.Revision!=next.Revision)throw new InvalidDataException("Mismatched transfer revisions.");
            var doc=JsonNode.Parse(prior)!;
            doc["content"]=JsonNode.Parse(windows);
            pending=JsonSerializer.SerializeToUtf8Bytes(doc);
            if(pending.Length>16384)throw new InvalidDataException("Release manifest too large.");
        }
        var androidFiles=next?.Changed??[];
        var windowsFiles=desktop?.Files??[];
        int shared=androidFiles.SelectMany(f=>f.Parts).Intersect(windowsFiles.SelectMany(f=>f.Parts)).Count();
        var review=new ContentReview(source,Hash(bytes)+Hash(windows),current==null?null:Hash(current),next,desktop,previous,shared);
        if(commit!=null&&(review.Id!=commit.Id||review.Previous!=commit.Previous||source!=commit.Source||previous!=commit.DesktopId))
            throw new InvalidDataException("Release changed since validation. Review again.");
        var files=androidFiles.Concat(windowsFiles).ToList();
        var allowed=files.SelectMany(f=>f.Parts).Select(id=>"packs/"+id+".irlpak").ToHashSet();
        if(mobile)allowed.Add("android.json");
        if(win)allowed.Add("windows.json");
        if(allowed.Count!=z.Entries.Count||!allowed.SetEquals(z.Entries.Select(e=>e.FullName)))
            throw new InvalidDataException("Unexpected or duplicate transfer entries.");
        string folder=Path.Combine(root,"packs");
        if(commit!=null)Directory.CreateDirectory(folder);
        var staged=new HashSet<string>();
        foreach(var f in files)
        {
            using var whole=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for(int i=0;i<f.Parts.Length;i++)
            {
                var id=f.Parts[i];
                var piece=Entry(z,"packs/"+id+".irlpak",f.Size(i));
                if(Hash(piece)!=id)throw new InvalidDataException("Corrupt transfer for "+f.Name);
                whole.AppendData(piece);
                if(commit!=null&&staged.Add(id))
                {
                    var file=Path.Combine(folder,id+".irlpak");
                    if(!File.Exists(file)||new FileInfo(file).Length!=piece.Length||Hash(File.ReadAllBytes(file))!=id)Atomic(file,piece);
                }
            }
            if(Convert.ToHexString(whole.GetHashAndReset())!=f.Sha256)throw new InvalidDataException("Reassembly failed for "+f.Name);
        }
        if(commit!=null)
        {
            if(current!=null)
                Atomic(Path.Combine(Directory.CreateDirectory(Path.Combine(root,"android-history")).FullName,review.Previous+".json"),current);
            if(win)
            {
                Atomic(Path.Combine(Directory.CreateDirectory(Path.Combine(root,"history")).FullName,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".json"),prior);
                Atomic(path,pending);
            }
            try{if(mobile)Atomic(Active(root),bytes);}
            catch
            {
                if(win)Atomic(path,prior);
                throw;
            }
        }
        return review;
    }
    internal static Task<string> Test(HttpClient http,Uri host,byte[] active,AndroidCatalog catalog)=>
        Test(http,host,active,catalog.Changed,false);
    internal static async Task<string> Test(HttpClient http,Uri host,byte[] active,PackFile[] files,bool windows)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct=timeout.Token;
        try
        {
            using var response=await http.GetAsync(new Uri(host,windows?"/desktop/manifest.json":"/content/android/manifest.json"),HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode!=200)return $"manifest HTTP {(int)response.StatusCode}";
            using var stream=await response.Content.ReadAsStreamAsync(ct);
            var raw=new byte[active.Length];
            await stream.ReadExactlyAsync(raw,ct);
            if(!raw.SequenceEqual(active)||await stream.ReadAsync(new byte[1],ct)!=0)return "different manifest";
            foreach(var f in files)
            {
                for(int i=0;i<f.Parts.Length;i++)
                {
                    using var p=await http.GetAsync(new Uri(host,(windows?"/desktop/packs/":"/content/packs/")+f.Parts[i]+".irlpak"),HttpCompletionOption.ResponseHeadersRead,ct);
                    if((int)p.StatusCode!=200)return $"{f.Name} HTTP {(int)p.StatusCode}";
                    if(p.Content.Headers.ContentLength is long n&&n!=f.Size(i))return f.Name+" size mismatch";
                    using var body=await p.Content.ReadAsStreamAsync(ct);
                    await body.ReadExactlyAsync(new byte[12],ct);
                }
            }
            return "OK";
        }
        catch(OperationCanceledException){return "timeout";}
        catch(Exception e) when(e is IOException or HttpRequestException){return "read failed";}
    }
}
