using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace IRLMMO.Content;

internal record PackFile(string Name,string Sha256,long Bytes,string[] Parts)
{
    public long Size(int i)
    {
        long step=(Bytes+Parts.Length-1)/Parts.Length;
        return i==Parts.Length-1 ? Bytes-step*i : step;
    }
}

internal record WindowsCatalog(string Format,string Build,long Revision,PackFile[] Files)
{
    internal static WindowsCatalog Verify(byte[] envelope,string pem,string target)
    {
        if(envelope.Length is <1 or >14000)throw new InvalidDataException("Windows content size.");
        using var rsa=RSA.Create();
        rsa.ImportFromPem(pem);
        using var doc=JsonDocument.Parse(envelope);
        var payload=doc.RootElement.GetProperty("payload").GetBytesFromBase64();
        var signature=doc.RootElement.GetProperty("signature").GetBytesFromBase64();
        if(rsa.KeySize<2048 || !rsa.VerifyData(payload,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))
            throw new InvalidDataException("Windows content signature failed.");
        var c=JsonSerializer.Deserialize<WindowsCatalog>(payload,JsonSerializerOptions.Web)!;
        if(c.Format!="irlmmo-windows-packs-v1"||c.Build!=target||c.Revision<=0||c.Files.Length>13||
            c.Files.Select(f=>f.Name).Distinct().Count()!=c.Files.Length||c.Files.Sum(f=>f.Bytes)>536870912)
            throw new InvalidDataException($"Windows content targets {c.Build}. Check the active release ({target}) and catalog.");
        static bool Hash(string s)=>s.Length==64&&s.All(char.IsAsciiHexDigitUpper);
        foreach(var f in c.Files)
        {
            int limit=f.Name switch
            {
                "media.index"=>2, "layouts.irlpak" or "combat-vfx.irlpak"=>16,
                "enemies.irlpak"=>48,
                "avatar.irlpak" or "pets.irlpak" or "inventory.irlpak"=>32,
                "music.irlpak"=>256, "world.irlpak" or "crafting.irlpak" or "interiors.irlpak" or "interface.irlpak" or "sounds.irlpak"=>128,
                _=>0
            };
            if(f.Bytes<12||f.Bytes>limit*1048576L||!Hash(f.Sha256)||f.Parts.Length!=(f.Bytes+8388607)/8388608||!f.Parts.All(Hash))
                throw new InvalidDataException("Unsupported Windows pack descriptor.");
        }
        return c;
    }
}