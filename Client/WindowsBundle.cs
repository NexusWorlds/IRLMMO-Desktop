using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace IRLMMO.Desktop;

// Shared by the offline signer and launcher. Tree identity is independent of ZIP
// timestamps, order and compression. The signature covers both archive and tree.
internal static class WindowsBundle
{
    internal const string Format = "windows-zip-v1";
    internal const long Limit = 1L << 30;
    const int MaxFiles = 4096;
    static readonly string[] Required = [
        "IRLMMO.Desktop.exe","IRLMMO.Desktop.dll","IRLMMO.Desktop.runtimeconfig.json","IRLMMO.Desktop.deps.json",
        "client-settings.json","Content/ui/Account.editor.json","Content/packs/media.index","Content/packs/client.irlpak",
        "Content/packs/avatar.irlpak","Content/packs/pets.irlpak","Content/packs/enemies.irlpak","Content/packs/inventory.irlpak",
        "Content/packs/world.irlpak","Content/packs/interiors.irlpak","Content/packs/crafting.irlpak",
        "Content/packs/interface.irlpak","Content/packs/music.irlpak","Content/packs/sounds.irlpak",
        "Content/licenses/SPINE_RUNTIMES_LICENSE.txt","Content/avatar/layerlab/ASSET_NOTICE.txt","Content/creatures/ASSET_NOTICE.txt"
    ];

    static void CheckName(string name)
    {
        if (name.Length is 0 or > 200 || name.Any(c=>!char.IsAsciiLetterOrDigit(c) && !"._-$/".Contains(c)))
            throw new InvalidDataException("Invalid package path.");
        foreach(var part in name.Split('/'))
        {
            var stem=part.Split('.')[0].ToUpperInvariant();
            if (stem.Length==0 || part.EndsWith('.') || stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                (stem.Length==4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsAsciiDigit(stem[3])))
                throw new InvalidDataException("Reserved package path.");
        }
        bool valid = name.StartsWith("Content/",StringComparison.Ordinal)
            ? name=="Content/ui/Account.editor.json" || Path.GetExtension(name) is ".irlpak" or ".index" or ".txt" or ".class" or ".jar"
            : !name.Contains('/') && (name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) ||
                name is "IRLMMO.Desktop.exe" or "IRLMMO.Desktop.deps.json" or "IRLMMO.Desktop.runtimeconfig.json"
                     or "client-settings.json" or "License-Notices.txt");
        if (!valid) throw new InvalidDataException("Unexpected release file " + name);
    }

    internal static void Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Linked release paths are forbidden.");
    }

    static IEnumerable<string> Files(string dir)
    {
        Plain(dir);
        foreach (var child in Directory.EnumerateFileSystemEntries(dir))
        {
            Plain(child);
            if (Directory.Exists(child)) { foreach(var f in Files(child)) yield return f; }
            else yield return child;
        }
    }

    internal static string Tree(string root, ZipArchive? output, CancellationToken ct)
    {
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        var buffer=new byte[131072];
        foreach(var path in Files(root).OrderBy(p=>Path.GetRelativePath(root,p).Replace('\\','/'),StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var name=Path.GetRelativePath(root,path).Replace('\\','/');
            if (output!=null && name=="IRLMMO.Desktop.pdb") continue;
            CheckName(name);
            if((name is "Content/ui/Account.editor.json" or "client-settings.json") &&
               (new FileInfo(path).Length!=2 || File.ReadAllText(path)!="{}"))
                throw new InvalidDataException("Loose client configuration is not permitted.");
            using var file=File.OpenRead(path);
            if (!seen.Add(name) || seen.Count>MaxFiles || file.Length>Limit-total) throw new InvalidDataException("Invalid release size or duplicate.");
            total+=file.Length;
            digest.AppendData(Encoding.UTF8.GetBytes(name+"\0"+file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\0"));
            using var entry=output?.CreateEntry(name,name.EndsWith(".irlpak")?CompressionLevel.NoCompression:CompressionLevel.Fastest).Open();
            int n;
            while ((n=file.Read(buffer))>0)
            {
                ct.ThrowIfCancellationRequested();
                digest.AppendData(buffer,0,n);
                entry?.Write(buffer,0,n);
            }
        }
        foreach(var name in Required) if(!seen.Contains(name)) throw new InvalidDataException("Missing "+name);
        return Convert.ToHexString(digest.GetHashAndReset());
    }

    internal static void Extract(Stream input, string fresh, CancellationToken ct, Action<double> report)
    {
        using var archive=new ZipArchive(input,ZipArchiveMode.Read,leaveOpen:true);
        if(archive.Entries.Count is 0 or > MaxFiles) throw new InvalidDataException("Invalid file count.");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0,done=0;
        foreach(var item in archive.Entries)
        {
            CheckName(item.FullName);
            if(!seen.Add(item.FullName) || item.Length<0 || item.Length>Limit-total ||
                (item.ExternalAttributes & 0x400)!=0 || ((item.ExternalAttributes>>16)&0xf000)==0xa000)
                throw new InvalidDataException("Invalid release entry.");
            total+=item.Length;
        }
        foreach(var name in Required) if(!seen.Contains(name)) throw new InvalidDataException("Missing "+name);
        var buffer=new byte[131072];
        long last=0;
        foreach(var item in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var path=Path.Combine(fresh,item.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var src=item.Open();
            using var dst=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            long remaining=item.Length;
            int n;
            while((n=src.Read(buffer))>0)
            {
                ct.ThrowIfCancellationRequested();
                if(n>remaining) throw new InvalidDataException("Oversized entry.");
                dst.Write(buffer,0,n);
                remaining-=n;
                done+=n;
                if(Environment.TickCount64-last>=75 || done==total)
                {
                    last=Environment.TickCount64;
                    report((double)done/total);
                }
            }
            if(remaining!=0) throw new InvalidDataException("Truncated entry.");
        }
    }

    // Only inspect our local publication or the running, verified child.
    internal static void ValidatePacks(string root, Assembly client)
    {
        var folder=Path.Combine(root,"Content","packs");
        foreach (var name in new[]{"avatar","pets","enemies","inventory","media","client"})
        {
            using var pin=new StreamReader(client.GetManifestResourceStream(name+".sha256") ?? throw new InvalidDataException(name));
            using var file=File.OpenRead(Path.Combine(folder,name+(name=="media"?".index":".irlpak")));
            if(!Convert.ToHexString(SHA256.HashData(file)).Equals(pin.ReadToEnd().Trim(),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Pack does not match this client: "+name);
        }
        var lines=File.ReadAllLines(Path.Combine(folder,"media.index"));
        if(lines.FirstOrDefault()!="IRMM1") throw new InvalidDataException("Media index format.");
        var groups=lines.Skip(1).Select(row=>row.Split('|')).ToLookup(p=>p[0]);
        var block=new byte[131072];
        foreach(var name in new[]{"world","interiors","crafting","interface","sounds","music"})
        {
            using var file=File.OpenRead(Path.Combine(folder,name+".irlpak"));
            file.ReadExactly(block,0,5);
            if(!block.AsSpan(0,5).SequenceEqual("IRMM1"u8) || !groups.Contains(name)) throw new InvalidDataException(name);
            foreach(var p in groups[name])
            {
                if(p.Length!=6 || long.Parse(p[2])!=file.Position) throw new InvalidDataException(name);
                int left=int.Parse(p[3]);
                if(left is <1 or >33554432) throw new InvalidDataException(name);
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                while(left>0)
                {
                    int n=Math.Min(left,block.Length);
                    file.ReadExactly(block,0,n);
                    hash.AppendData(block,0,n);
                    left-=n;
                }
                if(!Convert.ToHexString(hash.GetHashAndReset()).Equals(p[5],StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Damaged "+name+" pack.");
            }
            if(file.Position!=file.Length) throw new InvalidDataException("Unexpected trailing data.");
        }
    }
}
