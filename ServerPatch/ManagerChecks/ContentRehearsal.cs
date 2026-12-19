using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Desktop;
using ReleaseManager;

// Offline only. Run the protected, signed client methods against a temporary publisher root.
static class ContentRehearsal
{
    internal static async Task Run(string release,string androidKey,string[] transfers)
    {
        var work=Directory.CreateTempSubdirectory("IRLMMO-shared-");
        var key=Path.Combine(release,"windows-public.pem");
        var pin=File.ReadAllText("ReleaseTool/WindowsRelease.sha256").Trim();
        if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(key)))!=pin)throw new InvalidDataException("Windows pin");
        var client=Path.GetFullPath(Path.Combine(release,"Client"));
        var previous=Environment.GetEnvironmentVariable("IRLMMO_BASE_INSTALL");
        try
        {
            var root=work.FullName;
            Publishing.Run([root,Path.Combine(release,"Feed"),key,"-","-","-","-","publish"]);
            File.Copy(key,Path.Combine(root,"windows-public.pem"));
            File.Copy(androidKey,AndroidPublishing.Key(root));
            var path=Path.Combine(root,"manifest.json");
            var releaseInfo=Publishing.Inspect(path,key);
            if(WindowsBundle.Tree(client,null,default)!=releaseInfo.Release.TreeSha256)throw new InvalidDataException("Invalid binary tree.");
            Environment.SetEnvironmentVariable("IRLMMO_BASE_INSTALL",client);
            var app=Assembly.LoadFrom(Path.Combine(client,"IRLMMO.Desktop.dll"));
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
            object? Call(string type,string method,params object[] args)=>app.GetType("IRLMMO.Desktop."+type,true)!.GetMethod(method,flags)!.Invoke(null,args);
            var pem=(string)Call("UpdateCheck","PublicKey")!;
            var progress=Activator.CreateInstance(typeof(Progress<>).MakeGenericType(app.GetType("IRLMMO.Desktop.UpdateStep")!))!;
            var cache=Path.Combine(root,"cache");
            foreach(var transfer in transfers)
            {
                var review=AndroidPublishing.Inspect(root,transfer);
                Console.WriteLine(review.Summary);
                AndroidPublishing.Inspect(root,transfer,review);
                var active=Publishing.Inspect(path,key);
                if(active.Release!=releaseInfo.Release||active.Levels!=releaseInfo.Levels)throw new InvalidDataException("Release changed");
                var manifest=JsonNode.Parse(File.ReadAllBytes(path))!;
                Call("UpdateCheck","Verify",manifest,pem);
                if(review.Windows==null)continue;
                var envelope=JsonSerializer.SerializeToUtf8Bytes(manifest["content"]);
                int reads=0;
                Task<Stream> Fetch(string sha,long length,CancellationToken token)
                {
                    reads++;
                    return Task.FromResult<Stream>(File.OpenRead(Path.Combine(root,"packs",sha+".irlpak")));
                }
                await (Task)Call("WindowsPacks","Stage",cache,pem,envelope,
                    (Func<string,long,CancellationToken,Task<Stream>>)Fetch,progress,CancellationToken.None)!;
                var packs=Call("WindowsPacks","Load",cache,pem)??throw new InvalidDataException("Client rejected cache");
                object? Field(string name)=>packs.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(packs);
                if((long)Field("Revision")! !=review.Windows.Revision ||
                    (Field("Effects")!=null)!=review.Windows.Files.Any(f=>f.Name=="combat-vfx.irlpak"))
                    throw new InvalidDataException("Cold start selected wrong snapshot.");
                Console.WriteLine($"PASS protected client staged and read back {review.Windows.Revision}, {reads} transfer requests.");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("IRLMMO_BASE_INSTALL",previous);
            work.Delete(true);
        }
    }
}