using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.Content;

namespace IRLMMO.Desktop;

internal static class PackTests
{
    internal static async Task Run(RSA key,Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory("IRLMMO-Packs-");
        string pem=key.ExportSubjectPublicKeyInfoPem(),build=UpdateCheck.Current.ToString();
        byte[] Sign(long revision,PackFile[] files,string? version=null)
        {
            var payload=JsonSerializer.SerializeToUtf8Bytes(new WindowsCatalog("irlmmo-windows-packs-v1",version??build,revision,files),JsonSerializerOptions.Web);
            var signature=key.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
            return JsonSerializer.SerializeToUtf8Bytes(new{payload,signature});
        }
        // Signed override descriptors must agree with ActorArchive's 48 MiB limit.
        void VerifySize(string name,long bytes,bool accepted){
            var hash=new string('A',64);
            var f=new PackFile(name,hash,bytes,Enumerable.Repeat(hash,(int)((bytes+8388607)/8388608)).ToArray());
            bool ok;
            try{WindowsCatalog.Verify(Sign(1,[f]),pem,build);ok=true;}
            catch(InvalidDataException){ok=false;}
            check(ok==accepted,$"Pack descriptor {name} {bytes}");
        }
        VerifySize("enemies.irlpak",42233226,true);
        VerifySize("enemies.irlpak",48L*1048576,true);
        VerifySize("enemies.irlpak",48L*1048576+1,false);
        VerifySize("inventory.irlpak",32L*1048576+1,false);
        var parts=new Dictionary<string,byte[]>();
        PackFile Pack(string name,byte[] data)
        {
            string Hash(byte[] d)=>Convert.ToHexString(SHA256.HashData(d));
            var step=(int)Math.Ceiling(data.Length/Math.Ceiling(data.Length/8388608d));
            var hashes=new List<string>();
            for(int i=0;i<data.Length;i+=step)
            {
                var piece=data[i..Math.Min(data.Length,i+step)];
                parts[Hash(piece)]=piece;
                hashes.Add(Hash(piece));
            }
            return new(name,Hash(data),data.Length,hashes.ToArray());
        }
        int calls=0;
        var original=WindowsPacks.Active;
        async Task Stage(byte[] envelope,int fail=0)=>WindowsPacks.Select(await WindowsPacks.Stage(dir.FullName,pem,envelope,(id,size,ct)=>{
            calls++;
            return Task.FromResult<Stream>(new MemoryStream(calls==fail?new byte[12]:parts[id]));
        },new Progress<UpdateStep>(),CancellationToken.None));
        async Task Reject(byte[] bytes,string label,int fail=0)
        {
            bool refused=false;
            try{await Stage(bytes,fail);}catch(Exception e) when(e is InvalidDataException or IOException or JsonException){refused=true;}
            check(refused,label);
        }
        try
        {
            using var stream=CombatEffectPack.Resource("combat-vfx.irlpak");
            using var output=new MemoryStream();
            stream.CopyTo(output);
            var fx=Pack("combat-vfx.irlpak",output.ToArray());
            var first=Sign(1,[fx]);
            await Reject(Sign(1,[fx],"0.0.1"),"Packs reject wrong build");
            await Reject(Sign(1,[fx with{Name="client.irlpak"}]),"Packs cannot replace client settings");
            await Reject(Sign(1,[fx,fx]),"Packs reject duplicate entries");
            var bad=System.Text.Json.Nodes.JsonNode.Parse(first)!;
            bad["signature"]=Convert.ToBase64String(new byte[256]);
            await Reject(JsonSerializer.SerializeToUtf8Bytes(bad),"Packs reject invalid signature");
            var oldSheets=CombatFeedback.Sheets;
            var oldMedia=MediaArchive.Keys;
            await Stage(first);
            WindowsPacks.RecordSelection(dir.FullName);
            using(var observation=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir.FullName,"last-selection.json")))){
                var row=observation.RootElement;
                check(row.GetProperty("Build").GetString()==build&&row.GetProperty("Revision").GetInt64()==1&&
                      row.GetProperty("At").GetDateTimeOffset()<=DateTimeOffset.UtcNow&&row.EnumerateObject().Count()==3,
                      "Local editor observation includes only the active build, revision and time");
            }
            check(CombatEffectPack.Installed==WindowsPacks.Active!.Effects && oldSheets!=CombatFeedback.Sheets,
                "Login replaces a warm effects cache");
            WindowsPacks? Read()=>WindowsPacks.Load(dir.FullName,pem);
            check(Read()?.Effects?.Count==34,"Verified signed effects on cold launch");
            await Reject(first,"Pack replay blocked");
            var media=Pack("world.irlpak",File.ReadAllBytes(WindowsPacks.Original("world.irlpak")));
            var index=Pack("media.index",File.ReadAllBytes(WindowsPacks.Original("media.index")));
            var second=Sign(2,[media,index]);
            calls=0;
            await Reject(second,"Short download refused",2);
            check(Read()?.Revision==1&&WindowsPacks.Active?.Revision==1,"Partial update keeps active revision");
            calls=0;
            await Stage(second);
            check(oldMedia!=MediaArchive.Keys&&WindowsPacks.Active?.Effects==null,"Login reloads the media index and restores effects");
            check(calls==media.Parts.Length&&Read()?.Revision==2&&Read()?.Effects==null,"Resume skips first complete piece and restores bundled effects");
            var docs=ClientData.Bundled();
            var ui=docs.Where(p=>p.Key.StartsWith("ui/")).ToDictionary(p=>p.Key,p=>p.Value);
            WindowsPacks.ApplyLayouts(docs,ui);
            ui["ui/Account.editor.json"]="{}"u8.ToArray();
            bool blocked=false;
            try{WindowsPacks.ApplyLayouts(docs,ui);}catch(InvalidDataException){blocked=true;}
            check(blocked,"Incompatible account layout rejected");
            File.WriteAllBytes(Read()!.Resolve("world.irlpak"),[1]);
            check(Read()==null,"Tampered cache falls back to installation");
            await Reject(first,"Damage cannot downgrade a verified revision");
            await Reject(Sign(2,[]),"Damage cannot replace a revision with different content");
            await Stage(second);
            check(Read()?.Revision==2,"An identical offer repairs a damaged pack at the same revision");
            calls=0;
            await Stage(Sign(3,[]));
            check(calls==0&&Read()?.Revision==3,"Signed bundled restore needs no downloads");
            var account="ui/Account.editor.json";
            ui[account]=System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(docs[account])
                .Replace("Valley at dusk","Valley at dusk fixture",StringComparison.Ordinal));
            var json=JsonSerializer.SerializeToUtf8Bytes(ui);
            using var content=new MemoryStream();
            content.Write("IRDATA01"u8);
            content.Write(BitConverter.GetBytes(json.Length));
            using(var compressed=new System.IO.Compression.ZLibStream(content,System.IO.Compression.CompressionLevel.Optimal,true))
                compressed.Write(json);
            var layouts=Pack("layouts.irlpak",content.ToArray());
            var sounds=Pack("sounds.irlpak",File.ReadAllBytes(WindowsPacks.Original("sounds.irlpak")));
            var icons=Pack("inventory.irlpak",File.ReadAllBytes(WindowsPacks.Original("inventory.irlpak")));
            var oldAccount=ClientData.Bytes(account);
            var catalogs=UiCatalog.ForLogin();
            string AccountLayout()=>catalogs.Value.Document("Account.editor.json").ToJsonString();
            var warm=AccountLayout();
            await Stage(Sign(4,[layouts,sounds,icons,index]));
            var loaded=Read()!;
            check(AccountLayout()!=warm&&AccountLayout().Contains("Valley at dusk fixture"),
                "Updater and login see the new editor document without restarting");
            check(loaded.Documents![account].AsSpan().SequenceEqual(ui[account])&&!ui[account].AsSpan().SequenceEqual(docs[account])&&
                loaded.Documents["client-settings.json"].AsSpan().SequenceEqual(docs["client-settings.json"]),"UI update keeps pinned client settings");
            check(loaded.Hash("inventory.irlpak")==icons.Sha256&&loaded.Hash("sounds.irlpak")==sounds.Sha256,"Inventory and audio stage together");
            await Reject(Sign(5,[sounds with{Sha256=new string('0',64)}]),"Reassembled digest mismatch rejected");
            check(Read()?.Revision==4&&ClientData.Bytes(account).AsSpan().SequenceEqual(ui[account]),
                "Login replaced a warm layout and a failed update retained it");
            calls=0;
            await Stage(Sign(5,[]));
            check(calls==0&&AccountLayout()==warm&&ClientData.Bytes(account).AsSpan().SequenceEqual(oldAccount),
                "Same-process bundled restore replaces the layout without downloading");
        }
        finally{WindowsPacks.Select(original);dir.Delete(true);}
    }
}