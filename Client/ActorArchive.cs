using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// Resolve one verified snapshot per login, including the Java renderer.
internal sealed class ActorArchive
{
    private readonly byte[] data;
    private readonly Dictionary<string,(int offset,int size,int length)> entries = new();
    private static readonly WindowsPacks.Resource<ActorArchive> pets = new(packs => Load(packs,"pets",240));

    private static readonly WindowsPacks.Resource<ActorArchive> enemies = new(packs => Load(packs,"enemies",903));
    private static readonly WindowsPacks.Resource<ActorArchive> inventory = new(packs => Load(packs,"inventory",489));

    internal static string Pin(string name,WindowsPacks? packs)
    {
        if(packs?.Hash(name+".irlpak") is {} digest)return digest.ToLowerInvariant();
        return OriginalPin(name);
    }
    static string OriginalPin(string name)
    {
        using var source = typeof(ActorArchive).Assembly.GetManifestResourceStream(name+".sha256")
            ?? throw new InvalidDataException("Missing actor pack pin");
        using var reader = new StreamReader(source);
        return reader.ReadToEnd().Trim();
    }

    static ActorArchive Load(WindowsPacks? packs,string name,int count)
    {
        var path = packs?.Resolve(name+".irlpak") ?? WindowsPacks.Original(name+".irlpak");
        using var file=File.OpenRead(path);
        if(file.Length is <12 or >50331648) throw new InvalidDataException("Actor pack length");
        var buffer=new byte[(int)file.Length];
        file.ReadExactly(buffer);
        return new ActorArchive(buffer,packs?.Hash(name+".irlpak")?.ToLowerInvariant() ?? OriginalPin(name),count);
    }

    internal static void Validate(string name,int count,string path,string digest)
    {
        var baseline=new ActorArchive(File.ReadAllBytes(WindowsPacks.Original(name+".irlpak")),OriginalPin(name),count);
        var next=new ActorArchive(File.ReadAllBytes(path),digest,count);
        if(!baseline.entries.Keys.ToHashSet().SetEquals(next.entries.Keys))throw new InvalidDataException("Actor keys changed.");
        foreach(var pair in next.entries)
        {
            using var data=next.Read(pair.Value);
            if(name=="avatar")continue;
            using var original=baseline.Read(baseline.entries[pair.Key]);
            var a=UiCatalog.Decode(original);
            var b=UiCatalog.Decode(data);
            if(a.PixelWidth!=b.PixelWidth||a.PixelHeight!=b.PixelHeight)throw new InvalidDataException("Actor dimensions changed.");
        }
    }

    private ActorArchive(byte[] bytes,string digest,int count)
    {
        data=bytes;
        if(!SHA256.HashData(bytes).AsSpan().SequenceEqual(Convert.FromHexString(digest)))
            throw new InvalidDataException("Actor pack integrity check failed");
        int pos=0;
        int Next() {
            int value=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(pos,4));
            pos+=4;
            return value;
        }
        if(Next()!=0x49524150 || Next()!=1 || Next()!=count)
            throw new InvalidDataException("Unsupported actor pack");
        for(int i=0;i<count;i++)
        {
            if(bytes.Length-pos<40)throw new InvalidDataException("Short actor entry");
            string id=Convert.ToHexString(bytes.AsSpan(pos,32));
            pos+=32;
            int length=Next(), size=Next();
            if(length is <1 or >8388608 || size<1 || size>bytes.Length-pos || !entries.TryAdd(id,(pos,size,length)))
                throw new InvalidDataException("Invalid actor entry");
            pos+=size;
        }
        if(pos!=bytes.Length)throw new InvalidDataException("Unexpected actor data");
    }

    internal static Stream OpenImage(string root,string fullPath)
    {
        var path=Path.GetRelativePath(root,fullPath).Replace('\\','/');
        if(path.StartsWith("creatures/enemies/",StringComparison.Ordinal))return enemies.Value.Open(path);
        return path.StartsWith("creatures/pets/",StringComparison.Ordinal) ||
            path.StartsWith("creature-spine-frames/",StringComparison.Ordinal)
            ? pets.Value.Open(path) : File.OpenRead(fullPath);
    }

    internal static MemoryStream? Icon(string name)
    {
        if(!(name.StartsWith("icon_",StringComparison.Ordinal) || name.StartsWith("pack_",StringComparison.Ordinal) ||
             name is "home_furniture_wardrobe_v1" or "home_furniture_weapons_rack_v1" or
                     "home_furniture_jewelry_stand_v1" or "ability_mage_stillglass_ward"))return null;
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("inventory/"+name)));
        var archive=inventory.Value;
        return archive.entries.TryGetValue(id,out var entry) ? archive.Read(entry) : null;
    }

    internal MemoryStream Open(string path)
    {
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        if(!entries.TryGetValue(id,out var entry))throw new FileNotFoundException(path);
        return Read(entry);
    }

    private MemoryStream Read((int offset,int size,int length) entry)
    {
        using var raw=new MemoryStream(data,entry.offset,entry.size,false);
        using var z=new ZLibStream(raw,CompressionMode.Decompress);
        var bytes=new byte[entry.length];
        z.ReadExactly(bytes);
        if(z.ReadByte()!=-1)throw new InvalidDataException("Oversized actor entry");
        return new MemoryStream(bytes,false);
    }

    internal static void Test(Action<bool,string> check)
    {
        var avatar=Load(WindowsPacks.Active,"avatar",53);
        using var atlas=avatar.Open("avatar/layerlab/fantasy_character.atlas");
        using var text=new StreamReader(atlas);
        var pages=text.ReadToEnd().Split('\n',StringSplitOptions.TrimEntries).Where(p=>p.EndsWith(".webp")).ToArray();
        foreach(var name in pages) {
            using var png=avatar.Open("avatar/layerlab/"+name+".png");
            if(png.ReadByte()!=137)throw new InvalidDataException(name);
        }
        foreach(var suffix in new[]{"","2","3","4"})using(var custom=avatar.Open("avatar/layerlab/custom_equipment"+suffix+".png"))check(custom.ReadByte()==137,"packed custom equipment page");
        check(pages.Length==47,"Packed avatar includes every live texture");
        var corrupt=(byte[])avatar.data.Clone();
        corrupt[^1]^=1;
        bool rejected=false;
        try { _=new ActorArchive(corrupt,Pin("avatar",WindowsPacks.Active),53); } catch(InvalidDataException){rejected=true;}
        check(rejected,"Altered avatar pack rejected");
        string root=Path.Combine(ClientSettings.Installation,"Content");
        int count=0, enemyCount=0, bossCount=0;
        var enemyKeys=new HashSet<string>();
        foreach(string index in new[]{"creatures/creature_visual_catalog.json","creature-spine-frames/index.json"}) {
            var catalog=System.Text.Json.Nodes.JsonNode.Parse(ClientData.Text(index));
            foreach(var pet in catalog.Rows("entries")) {
                string dir=pet.Str("assetRoot");
                bool enemy=dir.StartsWith("creatures/enemies/",StringComparison.Ordinal);
                if(enemy) {
                    enemyCount++;
                    if(pet.Str("avatarCategory")=="boss")bossCount++;
                }
                if(!enemy && !dir.StartsWith("creature-spine-frames/") && !(dir.StartsWith("creatures/pets/") && pet.Str("renderer")=="sprite_sheet"))continue;
                foreach(var animation in pet.At("animations")!.AsObject()) {
                    var info=animation.Value;
                    var key=dir+"/"+info.Str("asset");
                    if(enemy && !enemyKeys.Add(key))continue;
                    using var image=OpenImage(root,Path.Combine(root,key));
                    var bitmap=UiCatalog.Decode(image);
                    int w=info.Int("frameWidth"), h=info.Int("frameHeight"), cols=info.Int("columns");
                    if(w<=0 || h<=0 || cols<=0 || bitmap.PixelWidth<w*cols || bitmap.PixelHeight/h*cols<info.Int("frameCount"))
                        throw new InvalidDataException(key);
                    if(!enemy)count++;
                }
            }
        }
        check(enemyCount==188 && bossCount==30 && enemyKeys.Count==903,"Enemy and boss archives resolve all unique animation grids");
        var icons=inventory.Value;
        foreach(var entry in icons.entries.Values) {
            using var image=icons.Read(entry);
            var bitmap=UiCatalog.Decode(image);
            if(bitmap.PixelWidth<=0 || bitmap.PixelHeight<=0)throw new InvalidDataException("Invalid inventory image");
        }
        check(icons.entries.Count==489,"All packed inventory images decode");
        var catalogUi=new UiCatalog();
        static byte[] Pixels(BitmapSource source){
            var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            var pixels=new byte[bitmap.PixelHeight*bitmap.PixelWidth*4];
            bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
            return pixels;
        }
        string[] parts=["snow","frame","scarf","hat","heart"];
        for(int i=0;i<parts.Length;i++){
            var key="inventory.frostlight."+parts[i];
            const string file="Projects.editor.json";
            var node=catalogUi.Node(file,"guildProject_icon"+i);
            var item=catalogUi.Art(key);
            var menu=catalogUi.Image(file,node.Str("art"));
            check(item!=null&&menu!=null&&item.PixelWidth==menu.PixelWidth&&item.PixelHeight==menu.PixelHeight&&
                Pixels(item).SequenceEqual(Pixels(menu)),"Inventory matches guild project artwork: "+key);
        }
        foreach(var key in new[]{"inventory.frostlight.lights","inventory.frostlight.bell_wreath","inventory.frostlight.garland","inventory.frostlight.stockings",
            "inventory.material.herb.wild","companion.pet.bat","icon_inventory_fallback_material",
            "equipment.armor.offhand.shield.warrior_initiate","home_furniture_wardrobe_v1","pack_scroll_magic1_b4a46f18ea2eaeb0"})
            check(catalogUi.Art(key)!=null,"Packed icon key resolves: "+key);
        check(catalogUi.Image("Inventory.layout.json","inv_major_healing_tonic")!=null,"Embedded inventory marker resolves from the pack");
        check(count==240,"All 180 pet sheets and 60 baked Spine animations decode at their catalogue dimensions");
    }
}
