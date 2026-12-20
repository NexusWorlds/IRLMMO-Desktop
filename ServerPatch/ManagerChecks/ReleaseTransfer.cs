using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using IRLMMO.Desktop;
using ReleaseManager;

static class ReleaseTransfer
{
    // Only build transfer files after the manager and the launcher agree on the staged release.
    internal static async Task Export(string releaseDir,string fingerprintFile)
    {
        string source=Path.GetFullPath(releaseDir);
        string key=Path.Combine(source,"windows-public.pem");
        string fingerprint=File.ReadAllText(fingerprintFile).Trim();
        if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(key)))!=fingerprint)
            throw new InvalidDataException("The release public key does not match the trusted fingerprint.");
        var info=Publishing.Inspect(Path.Combine(source,"Feed","manifest.json"),key,false).Release;
        if(info.Effects!=null)throw new InvalidDataException("Only complete Windows releases with bundled effects are supported.");
        string version=info.Version;
        string name="releases/"+info.Sha256+".zip";
        string original=Path.Combine(source,"Feed",name);
        string transfer=Path.Combine(source,$"IRLMMO-ServerFeed-{version}.zip");
        string install=Path.Combine(source,$"IRLMMO-Desktop-{version}.zip");
        if(File.Exists(transfer)||File.Exists(install))throw new IOException("Transfer archives already exist.");
        string work=Directory.CreateTempSubdirectory("IRLMMO-verify-").FullName;
        string pending=transfer+"."+Guid.NewGuid().ToString("N")+".part";
        try
        {
            // Explicit allowlist. The pin travels separately.
            using(var zip=ZipFile.Open(pending,ZipArchiveMode.Create))
                foreach(string file in new[]{"manifest.json",name})
                    zip.CreateEntryFromFile(Path.Combine(source,"Feed",file),"Feed/"+file,CompressionLevel.NoCompression);
            ZipFile.ExtractToDirectory(pending,work);
            // This temporary tree contains the transfer, never the operator's GameServer.
            // Exercise the offline SDK fixture here. The actual manager scans the live projects.
            var fixture = await AuditChecks.Run(work,(ok,message)=>{
                if(!ok)throw new InvalidDataException(message);
            });
            Console.WriteLine("PASS offline server audit scenarios. Live host scan still required at deployment.");
            var win=new MainWindow(work,_=>Task.FromResult(fixture));
            win.PinKey(key,hash=>hash==fingerprint);
            win.Tabs.SelectedIndex=0;
            win.Choose(Path.Combine(work,"Feed"));
            await win.VerifyAsync();
            if(!win.Publish.IsEnabled)throw new InvalidDataException(win.Status.Text);
            await win.ApplyAsync(_=>true); // This manager is attached only to the temporary test root.
            string local=Path.Combine(work,"IRLMMO.DesktopReleases");
            if (!File.Exists(Path.Combine(local,"manifest.json")))
                throw new InvalidDataException("Local release rehearsal failed. " + win.Status.Text);
            var active=Publishing.Inspect(Path.Combine(local,"manifest.json"),key);
            if(active.Release!=info || active.Levels.WindowsMinimum!=info.Minimum ||
               active.Levels.WindowsRecommended!=version || win.Live.Text!=version)
                throw new InvalidDataException("Manager readback failed.");
            Console.WriteLine($"PASS temporary Release Manager publication and readback for {version}");
            string client=Path.Combine(work,"Installed");
            Directory.CreateDirectory(client);
            using(var input=File.OpenRead(Path.Combine(local,name)))
                WindowsBundle.Extract(input,client,default,_=>{});
            foreach(string folder in new[]{client,Path.Combine(source,"Client")})
                if(WindowsBundle.Tree(folder,null,default)!=info.TreeSha256)
                    throw new InvalidDataException("Installer and signed tree mismatch.");
            using(var process=Process.Start(new ProcessStartInfo(Path.Combine(client,"IRLMMO.Desktop.exe"),
                "--update-boot-probe --verify-bundle"){WorkingDirectory=client,UseShellExecute=false,CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden})!)
            {
                if(!process.WaitForExit(60000)){process.Kill();process.WaitForExit();throw new TimeoutException("Isolated startup timed out.");}
                if(process.ExitCode!=0) throw new InvalidDataException("Installed client offline startup failed.");
            }
            Console.WriteLine("PASS signed tree, shipped file set, packed media and login probe");
            File.Copy(Path.Combine(local,name),install);
            using(var input=File.OpenRead(install))
                if(Convert.ToHexString(SHA256.HashData(input))!=info.Sha256)throw new InvalidDataException("Copy failed.");
            File.Move(pending,transfer);
            Console.WriteLine($"Verified transfer archives for {version}. No live publication.");
        }
        finally
        {
            File.Delete(pending);
            Directory.Delete(work,true);
        }
    }
}
