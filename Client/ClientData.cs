using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IRLMMO.Desktop;

// Distribution uses a single pinned in-memory catalog. Never probe loose content,
// even when somebody places a file alongside the installation.
internal static class ClientData
{
    const int Limit = 16 * 1024 * 1024;
    static readonly Lazy<Dictionary<string,byte[]>> Catalog = new(Bundled);

    internal static Dictionary<string,byte[]> Bundled()
    {
        using var pin = new StreamReader(typeof(ClientData).Assembly.GetManifestResourceStream("client.sha256")!);
        using var file = File.OpenRead(Path.Combine(ClientSettings.Installation,"Content","packs","client.irlpak"));
        if(file.Length is < 13 or > Limit)throw new InvalidDataException("Invalid client data length.");
        var bytes=new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return Decode(bytes,pin.ReadToEnd().Trim());
    }

    internal static Dictionary<string,byte[]> Decode(byte[] data,string expected)
    {
        if(Convert.ToHexStringLower(SHA256.HashData(data))!=expected || !data.AsSpan(0,8).SequenceEqual("IRDATA01"u8))
            throw new InvalidDataException("Client data does not match this build. Reinstall the signed Windows release.");
        int length=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8,4));
        if(length is < 1 or > Limit)throw new InvalidDataException("Invalid client catalog length.");
        using var input=new MemoryStream(data,12,data.Length-12,false);
        using var z=new ZLibStream(input,CompressionMode.Decompress);
        byte[] buffer=new byte[length];
        z.ReadExactly(buffer);
        if(z.ReadByte()!=-1)throw new InvalidDataException("Oversized client catalog.");
        return JsonSerializer.Deserialize<Dictionary<string,byte[]>>(buffer)??throw new InvalidDataException("Missing client data.");
    }

    internal static byte[] Bytes(string name)=>(WindowsPacks.Active?.Documents ?? Catalog.Value).TryGetValue(name.Replace('\\','/'),out var bytes)
        ? bytes : throw new InvalidDataException("Missing packaged document: "+name);
    internal static string Text(string name)=>Encoding.UTF8.GetString(Bytes(name)).TrimStart('\uFEFF');

    internal static void Test(Action<bool,string> check)
    {
        byte[] data=File.ReadAllBytes(Path.Combine(ClientSettings.Installation,"Content","packs","client.irlpak"));
        string hash=Convert.ToHexStringLower(SHA256.HashData(data));
        data[^1]^=1;
        bool refused=false;
        try { Decode(data,hash); } catch(InvalidDataException){refused=true;}
        check(refused,"Client data rejects changed bytes before decompression");
        check(Text("client-settings.json").Contains("https://") && Text("ui/Account.editor.json").Contains("account98"),
            "Pack contains endpoint and shared account scene");
        var layout=Text("test_dungeon/dungeon.json");
        var linked=Text("test_dungeon/linked-content.json");
        check(!new[]{"reward","loot","stats","serverMechanics","abilities","healthMultiplier","encounters","gold","experience"}
            .Any(key=>layout.Contains("\""+key+"\"",StringComparison.OrdinalIgnoreCase) || linked.Contains("\""+key+"\"",StringComparison.OrdinalIgnoreCase)),
            "Bundled dungeon projection omits combat rules and rewards");
        check(DungeonMap.BundledHash().Length==64 && DungeonMap.BundledHash()!=Convert.ToHexStringLower(SHA256.HashData(Bytes("test_dungeon/dungeon.json"))),
            "Staff protocol retains the original layout fingerprint independently of rendering data");
    }
}
