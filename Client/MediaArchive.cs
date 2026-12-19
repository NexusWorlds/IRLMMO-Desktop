using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace IRLMMO.Desktop;

// Only load the requested image, cue or music block. The embedded digest binds the
// group, key, offset, lengths and stored hash before the first file is opened.
internal static class MediaArchive
{
    sealed record Entry(string Group, long Start, int Size, int Length, string Hash);
    static readonly WindowsPacks.Resource<(WindowsPacks? Packs, Dictionary<string,Entry> Index)> source =
        new(packs => (packs,Load(packs)));
    static Dictionary<string,Entry> Index=>source.Value.Index;
    internal static IEnumerable<string> Keys => Index.Keys;
    internal static bool Has(string key) => Index.ContainsKey(key);
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    static Dictionary<string, Entry> Load(WindowsPacks? packs)
    {
        using var pin = new StreamReader(typeof(MediaArchive).Assembly.GetManifestResourceStream("media.sha256")!);
        var data = File.ReadAllBytes(packs?.Resolve("media.index")??WindowsPacks.Original("media.index"));
        if (Hash(data) != (packs?.Hash("media.index")?.ToLowerInvariant()??pin.ReadToEnd().Trim())) throw new InvalidDataException("Incorrect media index");
        using var reader = new StringReader(Encoding.UTF8.GetString(data));
        if (reader.ReadLine() != "IRMM1") throw new InvalidDataException("Unsupported media index");
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        while (reader.ReadLine() is string line)
        {
            var p = line.Split('|');
            var item = new Entry(p[0], long.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]), p[5]);
            if (item.Start < 5 || item.Size is < 1 or > 33554432 || item.Length is < 1 or > 33554432)
                throw new InvalidDataException("Invalid media range");
            entries.Add(p[1], item);
        }
        return entries;
    }

    internal static byte[] Read(string key)
    {
        var (packs,index) = source.Value;
        if (!index.TryGetValue(key, out var entry)) throw new FileNotFoundException(key);
        return Read(packs?.Resolve(entry.Group+".irlpak") ?? WindowsPacks.Original(entry.Group+".irlpak"),entry,key);
    }
    internal static void Validate(WindowsPacks packs)
    {
        var before=Load(null);
        var after=Load(packs);
        static string Identity(KeyValuePair<string,Entry> e)=>e.Value.Group+":"+
            (e.Value.Group=="music"?e.Key[..e.Key.LastIndexOf('/')]:e.Key);
        if(!before.Select(Identity).ToHashSet().SetEquals(after.Select(Identity)))
            throw new InvalidDataException("Media keys changed.");
        foreach(var track in after.Where(p=>p.Value.Group=="music").GroupBy(Identity))
        {
            string prefix=track.First().Key;
            prefix=prefix[..(prefix.LastIndexOf('/')+1)];
            for(int i=0;i<track.Count();i++)
                if(!after.TryGetValue(prefix+i,out var block)||block.Length%4!=0)throw new InvalidDataException("Music block missing.");
        }
        foreach(var (key,entry) in after)
            if(packs.Hash(entry.Group+".irlpak")!=null || before.GetValueOrDefault(key)!=entry)
                Read(packs.Resolve(entry.Group+".irlpak"),entry,key);
    }

    static byte[] Read(string path,Entry entry,string key)
    {
        using var file = File.OpenRead(path);
        if (entry.Start > file.Length - entry.Size) throw new InvalidDataException(key);
        file.Position = entry.Start;
        var data = new byte[entry.Size];
        file.ReadExactly(data);
        if (Hash(data) != entry.Hash) throw new InvalidDataException("Corrupt packed media " + key);
        using var compressed = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        var decoded = new byte[entry.Length];
        compressed.ReadExactly(decoded);
        if (compressed.ReadByte() != -1) throw new InvalidDataException(key);
        return decoded;
    }
    internal static MemoryStream Open(string key) => new(Read(key), writable: false);
}
