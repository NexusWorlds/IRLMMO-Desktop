using System.IO;
using System.Security.Cryptography;

namespace IRLMMO.Desktop;

// Compiled only into the isolated rehearsal launcher. Production builds never
// read a release feed from command line arguments or a local directory.
internal static class Rehearsal
{
    public static async Task Main(string[] args)
    {
        string feed=args[0], root=args[1];
        var handler=new SelfTest.FakeHandler { Handle=request=>
        {
            if(request.RequestUri?.AbsolutePath!="/desktop/manifest.json" || request.Headers.Authorization!=null)
                throw new InvalidDataException("Unexpected network request.");
            return Task.FromResult(SelfTest.Json(File.ReadAllText(Path.Combine(feed,"manifest.json"))));
        }};
        using var api=new GameApi("https://test.invalid",handler,"rehearsal");
        var settings=new ClientSettings("https://test.invalid","/desktop/manifest.json",true);
        var decision=await UpdateCheck.CheckAsync(api,settings,new Progress<string>(),default,UpdateCheck.PublicKey());
        if(decision.AllowLogin || decision.Release is not { Effects: {} effects } release)
            throw new InvalidDataException("The rehearsal requires a signed newer client with a pack.");
        var version=UpdateCheck.Parse(release.Version);
        var path=Path.Combine(feed,"releases",release.Sha256+".zip");
        var packPath=Path.Combine(feed,"packs",effects.Sha256+".irlpak");
        int downloads=0,started=0;
        async Task Install() => await UpdateCheck.Install(root,release,token=>
        {
            downloads++;
            return Task.FromResult<Stream>(File.OpenRead(path));
        },async (file,token)=>
        {
            if(!Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!,"Content","packs")))
                throw new InvalidDataException("Missing package files");
            await UpdateCheck.Boot(file,version,token,probe:true,full:true);
            started++;
        },_=>{},default,decision.Envelope);
        Directory.CreateDirectory(root);
        var marker=Path.Combine(root,"current.txt");
        File.WriteAllText(marker,UpdateCheck.Current.ToString());
        try {
            await UpdateCheck.Install(root,release with {TreeSha256=new string('0',64)},
                _=>Task.FromResult<Stream>(File.OpenRead(path)),(_,_)=>throw new Exception("Unverified tree started"),_=>{},default);
            throw new Exception("Bad signed tree accepted");
        } catch(InvalidDataException) {}
        if(File.ReadAllText(marker)!=UpdateCheck.Current.ToString())throw new Exception("Tree failure changed pointer.");
        try {
            await UpdateCheck.Install(root,release,_=>{downloads++;return Task.FromResult<Stream>(File.OpenRead(path));},
                (file,_)=>throw new IOException("offline failed startup"),_=>{},default);
            throw new Exception("Boot failure accepted");
        } catch(IOException) {}
        if(File.ReadAllText(marker)!=UpdateCheck.Current.ToString())throw new Exception("Boot failure changed pointer.");
        await Install();
        await Install();
        if(downloads!=1 || started!=2 || File.ReadAllText(Path.Combine(root,"current.txt"))!=release.Version)
            throw new InvalidDataException("Promotion or repeat launch failed.");
        Console.WriteLine($"PASS signed {UpdateCheck.Current} to {version}, rollback, two login probes, one successful full download.");
        if(!await UpdateCheck.Resume(root,_=>{},default,(file,v,ct)=>UpdateCheck.Boot(file,v,ct,probe:true,full:true)))
            throw new Exception("Original launcher did not reopen installed release.");
        Console.WriteLine("PASS original launcher verifies and reopens promoted version.");
        var extracted=Path.Combine(root,release.Version,release.Sha256,"client");
        File.AppendAllText(Path.Combine(extracted,"Content","packs","media.index"),"changed");
        if(await UpdateCheck.Resume(root,_=>{},default,(_,_,_)=>throw new Exception("Resumed damaged cache")))
            throw new Exception("Cache validation missing");
        try {
            await UpdateCheck.Boot(Path.Combine(extracted,"IRLMMO.Desktop.dll"),version,default,probe:true,full:true);
            throw new Exception("Modified media index accepted.");
        } catch(IOException) {}
        await Install();
        if(downloads!=2||started!=3)throw new Exception("Cache repair failed");
        Console.WriteLine("PASS mismatched index blocked, signed tree repaired.");
        var cache=Path.Combine(root,"packs");
        int transfers=0;
        for(int i=0;i<2;i++)
        {
            var pack=await EffectUpdates.Stage(cache,effects,_=>{
                transfers++;
                return Task.FromResult<Stream>(File.OpenRead(packPath));
            },_=>{},default);
            if(pack.Count!=34) throw new InvalidDataException();
        }
        if(transfers!=1) throw new InvalidDataException("Pack cache reuse failed.");
        Console.WriteLine("PASS signed pack staged and rechecked, 34 compatible sheets, one pack transfer.");
    }
}
