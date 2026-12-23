using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using IRLMMO.Content;

namespace IRLMMO.Desktop;

// The installed tree stays immutable. Switch only at startup or at the login gate.
internal sealed class WindowsPacks(string root,WindowsCatalog catalog)
{
    internal static string Cache=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IRLMMO","Desktop","content",UpdateCheck.Current.ToString());
    sealed class Selection(WindowsPacks? packs)
    {
        internal WindowsPacks? Packs {get;} = packs;
    }
    static volatile Selection active = new(null);
    internal static WindowsPacks? Active => active.Packs;

    // One lazy decoded resource per selection. A reader already in flight keeps
    // its own selection and cannot populate the replacement's cache.
    internal sealed class Resource<T>(Func<WindowsPacks?,T> load)
    {
        // Do not keep a large old pack alive until the player visits that screen again.
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<Selection,Lazy<T>> cache = new();
        Lazy<T> Create(Selection selection) => new(() => load(selection.Packs));
        internal T Value
        {
            get
            {
                var snapshot = active;
                return (cache.TryGetValue(snapshot, out var found) ? found : cache.GetValue(snapshot, Create)).Value;
            }
        }
    }
    internal static string Original(string name)=>Path.Combine(ClientSettings.Installation,"Content","packs",name);
    internal string? Hash(string name)=>catalog.Files.FirstOrDefault(f=>f.Name==name)?.Sha256;
    string ObjectFile(string hash)=>Path.Combine(root,hash+".irlpak");
    internal string Resolve(string name)=>Hash(name) is {} id?ObjectFile(id):Original(name);
    internal Dictionary<string,byte[]>? Documents {get;private set;}
    internal CombatEffectPack? Effects {get;private set;}
    internal long Revision=>catalog.Revision;
    static string Pointer(string dir)=>Path.Combine(dir,"current.json");

    internal static WindowsPacks? Load(string dir,string pem)
    {
        if(pem.Length==0||!File.Exists(Pointer(dir)))return null;
        try
        {
            if(new FileInfo(Pointer(dir)).Length>14000)return null;
            var c=WindowsCatalog.Verify(File.ReadAllBytes(Pointer(dir)),pem,UpdateCheck.Current.ToString());
            var packs=new WindowsPacks(dir,c);
            packs.Validate(false);
            return packs;
        }
        catch(Exception){return null;} // A damaged local cache must never block login.
    }
    internal static void Activate() => Select(Load(Cache,UpdateCheck.PublicKey()));

    // Last local launch or login switch. Purely diagnostic, never an installation pointer.
    internal static void RecordSelection(string? folder=null)
    {
        string? temp=null;
        try{
            var dir=folder??Path.GetDirectoryName(Cache)!;
            Directory.CreateDirectory(dir);
            var path=Path.Combine(dir,"last-selection.json");
            temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,System.Text.Json.JsonSerializer.Serialize(new {
                Build=UpdateCheck.Current.ToString(),Revision=Active?.Revision??0L,At=DateTimeOffset.UtcNow
            }));
            File.Move(temp,path,true);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            if(temp!=null)try{File.Delete(temp);}catch(Exception){ }
        }
    }
    internal static void Select(WindowsPacks? packs)
    {
        CombatEffectPack.SelectForLaunch(packs?.Effects);
        active=new(packs);
    }

    static bool Valid(string path,string sha,long size)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=size)return false;
        using var file=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file))==sha;
    }
    static IEnumerable<string> Contract(JsonNode? node)
    {
        if(node is JsonObject obj)
        {
            if(obj.ContainsKey("id")||obj.ContainsKey("binding"))
                yield return string.Join("|",new[]{"id","kind","binding","when"}.Select(k=>obj[k]?.ToJsonString()));
            foreach(var pair in obj.OrderBy(p=>p.Key,StringComparer.Ordinal))
                foreach(var row in Contract(pair.Value))yield return pair.Key+"/"+row;
        }
        if(node is JsonArray list)
            foreach(var child in list)
                foreach(var row in Contract(child))yield return row;
    }
    internal static void ApplyLayouts(Dictionary<string,byte[]> originals,Dictionary<string,byte[]> layouts)
    {
        if(!originals.Keys.Where(k=>k.StartsWith("ui/",StringComparison.Ordinal)).ToHashSet().SetEquals(layouts.Keys))
            throw new InvalidDataException("Layout file set changed.");
        foreach(var (name,data) in layouts)
        {
            if(data.AsSpan().SequenceEqual(originals[name]))continue;
            var prior=JsonNode.Parse(originals[name])!.AsObject();
            var next=JsonNode.Parse(data)!.AsObject();
            if(!Contract(prior).SequenceEqual(Contract(next)) ||
                new[]{"version","screen","format","images"}.Any(k=>!JsonNode.DeepEquals(prior[k],next[k])))
                throw new InvalidDataException("Layout requires a new client: "+name);
            originals[name]=data;
        }
    }

    void Validate(bool staging)
    {
        foreach(var file in catalog.Files)
            if(!Valid(Resolve(file.Name),file.Sha256,file.Bytes))throw new InvalidDataException("Pack integrity failed.");
        if(Hash("layouts.irlpak") is {} layout)
        {
            Documents=ClientData.Bundled();
            ApplyLayouts(Documents,ClientData.Decode(File.ReadAllBytes(Resolve("layouts.irlpak")),layout.ToLowerInvariant()));
        }
        if(Hash("combat-vfx.irlpak") is {} fx)
        {
            using var stream=File.OpenRead(Resolve("combat-vfx.irlpak"));
            Effects=CombatEffectPack.Read(stream,Convert.FromHexString(fx));
            var docs=Documents??ClientData.Bundled();
            Effects.ValidateSheets(JsonNode.Parse(Encoding.UTF8.GetString(docs["combat-presentation.json"]).TrimStart('\uFEFF'))!);
        }
        // Structural/decode checks at staging. The signed hashes attest the same bytes on relaunch.
        if(!staging)return;
        foreach(var (name,count) in new[]{("avatar",53),("pets",240),("enemies",903),("inventory",489)})
            if(Hash(name+".irlpak") is {} actor)ActorArchive.Validate(name,count,Resolve(name+".irlpak"),actor);
        if(catalog.Files.Any(f=>f.Name is "media.index" or "music.irlpak" or "sounds.irlpak" or "interface.irlpak" or
           "interiors.irlpak" or "crafting.irlpak" or "world.irlpak"))MediaArchive.Validate(this);
    }

    IEnumerable<PackFile> Missing()=>catalog.Files.Where(f=>!Valid(Resolve(f.Name),f.Sha256,f.Bytes));
    internal long Needed()=>Missing().Sum(f=>Enumerable.Range(0,f.Parts.Length)
        .Where(i=>!Valid(ObjectFile(f.Parts[i]),f.Parts[i],f.Size(i))).Sum(i=>f.Size(i)));

    static async Task Atomic(string file,Func<FileStream,Task> write)
    {
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {await write(output); output.Flush(true);}
            File.Move(tmp,file,true);
        }
        finally{File.Delete(tmp);}
    }

    internal static async Task<WindowsPacks> Stage(string dir,string pem,byte[] envelope,Func<string,long,CancellationToken,Task<Stream>> open,
        IProgress<UpdateStep> progress,CancellationToken ct)
    {
        var next=WindowsCatalog.Verify(envelope,pem,UpdateCheck.Current.ToString());
        Directory.CreateDirectory(dir);
        using var gate=new FileStream(Path.Combine(dir,"update.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        var previous=Load(dir,pem);
        if(previous!=null&&previous.Revision>=next.Revision)throw new InvalidDataException("Stale pack revision.");
        if(previous==null&&File.Exists(Pointer(dir))&&new FileInfo(Pointer(dir)).Length<=14000)
        {
            // A damaged pack may be repaired at the same revision, never downgraded.
            WindowsCatalog? saved=null;
            var original=File.ReadAllBytes(Pointer(dir));
            try{saved=WindowsCatalog.Verify(original,pem,next.Build);}catch(Exception){}
            if(saved!=null && (saved.Revision>next.Revision || saved.Revision==next.Revision&&!original.AsSpan().SequenceEqual(envelope)))
                throw new InvalidDataException("Stale or conflicting pack revision.");
        }
        var packs=new WindowsPacks(dir,next);
        long total=packs.Needed(),done=0;
        foreach(var f in packs.Missing())
        {
            for(int i=0;i<f.Parts.Length;i++)
            {
                ct.ThrowIfCancellationRequested();
                var id=f.Parts[i];
                var size=f.Size(i);
                var path=packs.ObjectFile(id);
                if(Valid(path,id,size))continue;
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                var token=timeout.Token;
                using var input=await open(id,size,token);
                var bytes=new byte[(int)size];
                int count=0;
                while(count<size)
                {
                    int n=await input.ReadAsync(bytes.AsMemory(count,Math.Min(131072,bytes.Length-count)),token);
                    if(n==0)throw new EndOfStreamException();
                    count+=n;done+=n;
                    if(count==size||count%131072<n)progress.Report(new("Downloading game content",
                        $"{done/1e6:F2} of {total/1e6:F2} MB",Math.Min(1,done/(double)Math.Max(1,total))));
                }
                if(await input.ReadAsync(new byte[1],token)!=0||Convert.ToHexString(SHA256.HashData(bytes))!=id)
                    throw new InvalidDataException("Invalid content piece.");
                await Atomic(path,file=>file.WriteAsync(bytes,token).AsTask());
            }
            if(f.Parts.Length==1)
            {
                if(f.Parts[0]!=f.Sha256)throw new InvalidDataException("Pack hash mismatch.");
                continue;
            }
            await Atomic(packs.Resolve(f.Name),async output=>{
                foreach(var part in f.Parts)
                {
                    using var input=File.OpenRead(packs.ObjectFile(part));
                    await input.CopyToAsync(output,ct);
                }
            });
        }
        progress.Report(new("Verifying game content","Checking files and compatibility"));
        packs.Validate(true);
        ct.ThrowIfCancellationRequested();
        await Atomic(Pointer(dir),file=>file.WriteAsync(envelope,ct).AsTask());
        foreach(var f in next.Files.Where(f=>f.Parts.Length>1))
            foreach(var part in f.Parts.Where(id=>!next.Files.Any(a=>a.Sha256==id)))
                try{File.Delete(packs.ObjectFile(part));}catch(IOException){}catch(UnauthorizedAccessException){}
        return packs;
    }
}
