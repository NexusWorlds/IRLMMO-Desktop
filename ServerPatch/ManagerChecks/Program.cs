using IRLMMO.Content;
using System.Net.Http;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReleaseManager;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var app=new Application();
        int result=1;
        app.Startup+=async (_,_)=>{
            try
            {
                if(args.Length==0)await Test();
                else if(args.Length>=4&&args[0]=="--content")await ContentRehearsal.Run(args[1],args[2],args[3..]);
                else if(args.Length==3&&args[0]=="--export")await ReleaseTransfer.Export(args[1],args[2]);
                else throw new ArgumentException("Use --export <release directory> <trusted fingerprint file>");
                result=0;
            }
            catch(Exception e){Console.Error.WriteLine(e);}
            finally{app.Shutdown();}
        };
        app.Run();
        return result;
    }

    static async Task Test()
    {
        int count=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new Exception(label);
            Console.WriteLine("PASS "+label);
            count++;
        }
        var dir=Directory.CreateTempSubdirectory("IRLMMO Manager ").FullName;
        var feed=Path.Combine(dir,"IRLMMO.DesktopReleases");
        var active=Path.Combine(feed,"manifest.json");
        var outputs=Directory.CreateDirectory(Path.Combine("artifacts","ManagerChecks")).FullName;
        using var key=RSA.Create(2048);
        string Stage(string version)
        {
            var folder=Path.Combine(dir,"Windows-"+version,"Feed");
            Directory.CreateDirectory(Path.Combine(folder,"releases"));
            var bytes=RandomNumberGenerator.GetBytes(1_500_000);
            var hash=Convert.ToHexString(SHA256.HashData(bytes));
            File.WriteAllBytes(Path.Combine(folder,"releases",hash+".zip"),bytes);
            var data=JsonSerializer.SerializeToUtf8Bytes(new Release(version,"0.0.86","win-x64","stable",hash,bytes.Length,"windows-zip-v1",hash,null));
            File.WriteAllText(Path.Combine(folder,"manifest.json"),JsonSerializer.Serialize(new {payload=data,signature=key.SignData(data,HashAlgorithmName.SHA256,RSASignaturePadding.Pss)}));
            return folder;
        }
        try
        {
            var server=Path.Combine(dir,"IRLMMO.GameServer");
            Directory.CreateDirectory(Path.Combine(server,"server/IRLMMO.Api/Startup"));
            Directory.CreateDirectory(Path.Combine(server,"deploy"));
            File.WriteAllText(Path.Combine(server,"server/IRLMMO.Api/Program.cs"),"using IRLMMO.Api.Startup;\napp.UseCors(\"ConfiguredPortalCors\");");
            File.WriteAllText(Path.Combine(server,"deploy/docker-compose.yml"),"services:\n  irlmmo-api:\n    ports:\n      - 5081:5081\n  irlmmo-db:\n    image: postgres");
            await AuditChecks.Run(dir,Check);
            int scans=0;
            var passed=ServerAudit.Evaluate(0,"","7|7|0",7);
            var advisory=ServerAudit.Evaluate(0,"warning NU1903: Package 'Fixture.Child' 1.0.0, GHSA-aaaa-bbbb-cccc","7|7|0",7);
            var decision=passed;
            Task<AuditResult> Audit(string path)
            {
                scans++;
                return Task.FromResult(decision);
            }
            string FeedState()=>string.Join("|",Directory.GetFiles(feed,"*",SearchOption.AllDirectories)
                .Order().Select(p=>p+"="+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))));
            var win=new MainWindow(dir,Audit);
            void Shot(string name,int width=954,int height=694)
            {
                var panel=(FrameworkElement)win.Content;
                panel.Measure(new Size(width,height));
                panel.Arrange(new Rect(0,0,width,height));
                panel.UpdateLayout();
                var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                target.Render(panel);
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(target));
                using var file=File.Create(Path.Combine(outputs,name+".png"));
                png.Save(file);
            }
            void Click(Button btn)=>btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(win.Tabs.SelectedIndex==2 && !win.Publish.IsEnabled,"first run opens setup");
            Shot("setup");
            await win.InstallerAsync(false);
            Check(win.Log.Text.Contains("fits the server")&&!Directory.Exists(feed),"PowerShell setup dry run");
            var file=Path.Combine(dir,"public.pem");
            File.WriteAllText(file,key.ExportSubjectPublicKeyInfoPem());
            win.PinKey(file,_=>false);
            Check(!Directory.Exists(feed),"decline pin");
            win.PinKey(file,h=>h.Length==64);
            bool blocked=false;
            try{win.PinKey(file,_=>true);}catch(IOException){blocked=true;}
            Check(blocked,"cannot replace key");
            win.Tabs.SelectedIndex=0;
            Click(win.Reset);
            var initial=Stage("0.0.86");
            win.Choose(Path.GetDirectoryName(initial)!);
            Check(win.WinMin.Text=="0.0.86" && win.WinRec.Text=="0.0.86","first release defaults");
            await win.VerifyAsync();
            Check(!File.Exists(active)&&win.Publish.IsEnabled,"valid first release performs no write");
            await win.ApplyAsync(_=>false);
            Check(!File.Exists(active)&&scans==0,"declined confirmation skips scan");
            await win.ScanNowAsync();
            Check(scans==1&&win.AuditTitle.Text=="Passed","manual check");
            decision=advisory;
            var before=FeedState();
            await win.ApplyAsync(_=>true);
            Check(scans==2&&FeedState()==before&&win.Publish.IsEnabled&&win.AuditBadge.Text.Contains("Blocked"),
                "manual pass cannot authorize Windows publication");
            win.Tabs.SelectedIndex=4;
            Shot("security-blocked",830,482);
            win.Tabs.SelectedIndex=0;
            decision=passed;
            await win.ApplyAsync(_=>true);
            Check(scans==3&&File.Exists(active)&&win.Live.Text=="0.0.86","first Windows release");
            var published=Directory.GetFiles(Path.Combine(feed,"releases"),"*.zip").Single();
            var original=File.ReadAllBytes(published);
            // The manager test fixture stages random bytes, so simulate a valid remote ZIP signature.
            HttpMessageHandler Fixture(bool publicHost,int local=200,int remote=200,bool old=false,bool stale=false,bool html=false)=>
                new DownloadHandler(r=>{
                    var path=r.RequestUri!.AbsolutePath;
                    if(r.RequestUri.Host!=(publicHost?DeliveryCheck.Public:DeliveryCheck.Local).Host||
                        r.Headers.Authorization!=null||r.Headers.Range!=null)throw new Exception("Unexpected delivery request");
                    if(path=="/desktop/manifest.json")
                        return new HttpResponseMessage{Content=new ByteArrayContent(stale?[0]:File.ReadAllBytes(active))};
                    if(path=="/content/versions.json")return new HttpResponseMessage(old?System.Net.HttpStatusCode.NotFound:System.Net.HttpStatusCode.OK);
                    if(path!="/desktop/releases/"+Path.GetFileName(published))throw new Exception("Wrong active digest");
                    var reply=new HttpResponseMessage((System.Net.HttpStatusCode)(publicHost?remote:local)){
                        Content=new ByteArrayContent(html?[60,104,116,109]:[80,75,3,4])};
                    reply.Content.Headers.ContentLength=original.Length;
                    return reply;
                });
            await win.TestDownloadAsync(p=>Fixture(p));
            Check(win.TestDownload.IsEnabled&&win.Status.Text.Contains("Local OK   Public OK"),"Checking the actual published ZIP route");
            await win.TestDownloadAsync(p=>Fixture(p,404,404,true));
            Check(win.Status.Text.Contains("version route missing")&&win.Status.Text.Contains("086"),"Older API reports setup steps");
            Shot("delivery-error",848,545);
            await win.TestDownloadAsync(p=>Fixture(p,404,404));
            Check(win.Status.Text.Contains("mount"),"Installed API with missing archive");
            await win.TestDownloadAsync(p=>Fixture(p,200,404));
            Check(win.Status.Text.Contains("Public ZIP HTTP 404")&&win.Status.Text.Contains("routing"),"Public routing issue isolated");
            await win.TestDownloadAsync(p=>Fixture(p,stale:true));
            Check(win.Status.Text.Contains("manifest differs"),"Stale manifest is not accepted");
            await win.TestDownloadAsync(p=>Fixture(p,html:true));
            Check(win.Status.Text.Contains("invalid ZIP header"),"HTML is not an update");
            win.AndMin.Text="681";
            win.AndRec.Text="683";
            await win.VerifyAsync();
            Check(!win.Publish.IsEnabled,"missing Play availability");
            win.Play.Text="682";
            await win.VerifyAsync();
            Check(!win.Publish.IsEnabled,"unavailable Play version");
            win.Play.Text="683";
            await win.VerifyAsync();
            Check(win.Publish.IsEnabled,"confirmed Play version");
            decision=AuditResult.Incomplete("NuGet unreachable.");
            before=FeedState();
            await win.ApplyAsync(_=>true);
            Check(FeedState()==before&&win.Status.Text.Contains("incomplete"),"unavailable scan blocks version changes");
            decision=passed;
            await win.ApplyAsync(_=>true);
            Check(win.AndRec.Text=="683" && win.Play.Text=="683","Android level persistence");
            var next=Stage("0.0.87");
            win.Choose(next);
            Click(win.Required);
            Check(win.WinMin.Text=="0.0.87","require latest");
            Click(win.Optional);
            Check(win.WinMin.Text=="0.0.86"&&win.WinRec.Text=="0.0.87","recommend latest");
            await win.VerifyAsync();
            Check(win.Status.Text.Contains("Review the changes")&&win.SignedMin.Text.Contains("Optional"),"accurate validation and optional status");
            Shot("release");
            win.WinRec.Text="0.0.88";
            Check(!win.Publish.IsEnabled,"edits invalidate approval");
            await win.VerifyAsync();
            Check(!win.Publish.IsEnabled,"cannot recommend unpublished build");
            Click(win.Optional);
            await win.VerifyAsync();
            var last=File.ReadAllText(active);
            File.AppendAllText(active," ");
            await win.ApplyAsync(_=>true);
            Check(win.Status.Text.Contains("changed")&&File.ReadAllText(active)==last+" ","stale review rejected");
            Click(win.Reset);
            win.Choose(next);
            await win.VerifyAsync();
            var archive=Directory.GetFiles(Path.Combine(next,"releases")).Single();
            var bytes=File.ReadAllBytes(archive);
            File.AppendAllText(archive,"tamper");
            await win.ApplyAsync(_=>true);
            Check(win.Status.Text.Contains("mismatch") && File.ReadAllText(active)==last+" ","recheck after validation");
            File.WriteAllBytes(archive,bytes);
            await win.VerifyAsync();
            await win.ApplyAsync(_=>true);
            Check(win.Live.Text=="0.0.87"&&win.AndRec.Text=="683","publish new build preserving Play settings");
            Click(win.Required);
            await win.VerifyAsync();
            await win.ApplyAsync(_=>true);
            Check(win.WinMin.Text=="0.0.87" && win.SignedMin.Text.Contains("Required"),"policy only");
            await win.VerifyAsync();
            Check(!win.Publish.IsEnabled && win.Status.Text.Contains("No version changes"),"unchanged feed readback");
            win.Tabs.SelectedIndex=1;
            Check(win.History.Items.Count==3,"prior releases and policy history");
            Shot("history");
            win.Tabs.SelectedIndex=0;
            win.Choose(initial);
            await win.VerifyAsync();
            Check(!win.Publish.IsEnabled,"downgrade blocked");
            Shot("blocked",830,482);
            Click(win.Reset); // discard the deliberately invalid Windows downgrade before Android tests
            var savedFeed=File.ReadAllBytes(active);
            win.Tabs.SelectedIndex=3;
            Check(win.AndroidPin.IsEnabled&&!win.AndroidApply.IsEnabled,"Android setup independent of Windows");
            using var androidKey=RSA.Create(2048);
            var publicAndroid=Path.Combine(dir,"android.pem");
            File.WriteAllText(publicAndroid,androidKey.ExportSubjectPublicKeyInfoPem());
            win.TrustAndroid(publicAndroid,_=>false);
            Check(!File.Exists(AndroidPublishing.Key(feed)),"decline Android key");
            win.TrustAndroid(publicAndroid,fp=>fp.Length==64);
            var androidNames="avatar pets enemies inventory combat-vfx documents world crafting interiors interface music sounds".Split(' ')
                .Select(n=>n+".irlpak").Append("media.index");
            var sample=RandomNumberGenerator.GetBytes(8388613);
            var pieces=new[]{sample[..4194307],sample[4194307..]};
            string Sha(byte[] a)=>Convert.ToHexString(SHA256.HashData(a));
            string MakeAndroid(long revision,bool corrupt=false,bool restore=false,bool tamper=false,long enemies=42233226)
            {
                var path=Path.Combine(dir,Guid.NewGuid()+".zip");
                var rows=androidNames.Select(n=>n=="world.irlpak"&&!restore?
                    new PackFile(n,Sha(sample),sample.Length,pieces.Select(Sha).ToArray()):
                    new PackFile(n,Sha(sample),n=="enemies.irlpak"?enemies:256,[])).ToArray();
                var payload=JsonSerializer.SerializeToUtf8Bytes(new { format="irlmmo-android-packs-v1",build=686,revision,files=rows },Publishing.Json);
                var signature=androidKey.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                if(tamper)signature[0]^=1;
                using var z=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Create);
                using(var w=z.CreateEntry("android.json").Open())w.Write(JsonSerializer.SerializeToUtf8Bytes(new {payload,signature}));
                if(!restore)foreach(var part in pieces)
                {
                    using var w=z.CreateEntry("packs/"+Sha(part)+".irlpak",System.IO.Compression.CompressionLevel.NoCompression).Open();
                    w.Write(corrupt?new byte[part.Length]:part);
                }
                return path;
            }
            await win.ReviewAndroid(MakeAndroid(1,enemies:48L*1048576+1));
            Check(!win.AndroidApply.IsEnabled&&win.Status.Text.Contains("enemies.irlpak"),"reject oversized enemy archive");
            await win.ReviewAndroid(MakeAndroid(1,enemies:48L*1048576));
            Check(win.AndroidApply.IsEnabled,"accept enemy archive up to 48 MiB");
            await win.ReviewAndroid(MakeAndroid(1,tamper:true));
            Check(!win.AndroidApply.IsEnabled&&win.Status.Text.Contains("signature"),"Android signature rejected");
            await win.ReviewAndroid(MakeAndroid(1,corrupt:true));
            Check(!win.AndroidApply.IsEnabled&&win.Status.Text.Contains("Corrupt"),"bad Android piece rejected");
            var firstAndroid=MakeAndroid(1);
            await win.ReviewAndroid(firstAndroid);
            Check(win.AndroidApply.IsEnabled&&!File.Exists(AndroidPublishing.Active(feed)),"Android review is read only");
            Shot("android",830,482);
            await win.PublishAndroid(_=>false);
            Check(!File.Exists(AndroidPublishing.Active(feed)),"Android cancellation");
            decision=advisory;
            before=FeedState();
            await win.PublishAndroid(_=>true);
            Check(FeedState()==before&&win.AndroidApply.IsEnabled,"failed scan blocks Android and allows retry");
            decision=passed;
            await win.PublishAndroid(_=>true);
            var installed=AndroidPublishing.Current(feed)!;
            Check(installed.Build==686&&installed.Changed.Single().Parts.Length==2&&win.AndroidTest.IsEnabled,"two-piece Android publication");
            var raw=File.ReadAllBytes(AndroidPublishing.Active(feed));
            using var mock=new HttpClient(new DownloadHandler(req=>{
                var route=req.RequestUri!.AbsolutePath;
                if(route=="/content/android/manifest.json")return new(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(raw)};
                var piece=pieces.FirstOrDefault(data=>route=="/content/packs/"+Sha(data)+".irlpak");
                return piece==null?new(System.Net.HttpStatusCode.NotFound):new(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(piece)};
            }));
            Check(await AndroidPublishing.Test(mock,DeliveryCheck.Local,raw,installed)=="OK","Android delivery endpoints");
            await win.ReviewAndroid(firstAndroid);
            Check(!win.AndroidApply.IsEnabled,"Android revision replay refused");
            await win.ReviewAndroid(MakeAndroid(2,restore:true));
            await win.PublishAndroid(_=>true);
            Check(AndroidPublishing.Current(feed)!.Changed.Length==0&&savedFeed.SequenceEqual(File.ReadAllBytes(active)),"signed Android restore leaves Windows and levels unchanged");
            Shot("android-restore");
            string Both(long revision,bool restore=false,string version="0.0.87",bool tamper=false,bool windowsOnly=false)
            {
                string zip=MakeAndroid(revision,restore:restore);
                using var z=System.IO.Compression.ZipFile.Open(zip,System.IO.Compression.ZipArchiveMode.Update);
                if(windowsOnly)z.GetEntry("android.json")!.Delete();
                PackFile[] rows=restore?[]:[new PackFile("world.irlpak",Sha(sample),sample.Length,pieces.Select(Sha).ToArray())];
                var payload=JsonSerializer.SerializeToUtf8Bytes(new WindowsCatalog("irlmmo-windows-packs-v1",version,revision,rows),Publishing.Json);
                var signature=key.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
                if(tamper)signature[0]^=1;
                using(var w=z.CreateEntry("windows.json").Open())w.Write(JsonSerializer.SerializeToUtf8Bytes(new {payload,signature}));
                return zip;
            }
            await win.ReviewAndroid(Both(3,tamper:true));
            Check(!win.AndroidApply.IsEnabled&&win.Status.Text.Contains("signature"),"Windows signature blocks both publications");
            await win.ReviewAndroid(Both(3,version:"0.0.92"));
            Check(!win.AndroidApply.IsEnabled&&AndroidPublishing.Current(feed)!.Revision==2,"wrong Windows target leaves Android unchanged");
            string shared=Both(3);
            await win.ReviewAndroid(shared);
            Check(win.AndroidApply.IsEnabled&&win.AndroidStage.Text.Contains("2 shared"),"combined ZIP contains two shared pieces");
            Shot("shared-content");
            decision=advisory;
            before=FeedState();
            await win.PublishAndroid(_=>true);
            Check(FeedState()==before&&win.AuditDetails.Text.Contains("Fixture.Child"),"blocked shared release leaves both feeds and history intact");
            win.Tabs.SelectedItem=win.Security;
            win.Tabs.SelectedIndex=3;
            Check(win.AndroidApply.IsEnabled,"viewing scan details preserves content selection");
            decision=passed;
            await win.PublishAndroid(_=>true);
            var windows=AndroidPublishing.Desktop(feed)!;
            using var winMock=new HttpClient(new DownloadHandler(req=>{
                var route=req.RequestUri!.AbsolutePath;
                if(route=="/desktop/manifest.json")return new(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(File.ReadAllBytes(active))};
                var piece=pieces.FirstOrDefault(data=>route=="/desktop/packs/"+Sha(data)+".irlpak");
                return piece==null?new(System.Net.HttpStatusCode.NotFound):new(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent(piece)};
            }));
            Check(await AndroidPublishing.Test(winMock,DeliveryCheck.Local,File.ReadAllBytes(active),windows.Files,true)=="OK","Windows pack endpoints");
            Check(await AndroidPublishing.Test(winMock,DeliveryCheck.Local,savedFeed,windows.Files,true)=="different manifest","stale Windows pack manifest");
            Check(windows.Revision==3&&AndroidPublishing.Current(feed)!.Revision==3,"one action publishes both catalogs");
            Check(windows.Files.Single().Parts.SequenceEqual(AndroidPublishing.Current(feed)!.Changed.Single().Parts),"identical content addresses");
            await win.ReviewAndroid(shared);
            Check(!win.AndroidApply.IsEnabled,"replayed combined update blocked");
            var only=Both(4,windowsOnly:true);
            await win.ReviewAndroid(only);
            before=FeedState();
            decision=AuditResult.Incomplete("Network unavailable.");
            await win.PublishAndroid(_=>true);
            Check(FeedState()==before&&win.AndroidApply.IsEnabled,"Windows-only content waits for scan");
            decision=passed;
            File.AppendAllText(active," ");
            await win.PublishAndroid(_=>true);
            Check(AndroidPublishing.Desktop(feed)!.Revision==3,"feed changed after approval");
            await win.ReviewAndroid(only);
            await win.PublishAndroid(_=>true);
            Check(AndroidPublishing.Desktop(feed)!.Revision==4&&AndroidPublishing.Current(feed)!.Revision==3,"Windows only keeps Android");
            await win.ReviewAndroid(Both(5,restore:true));
            await win.PublishAndroid(_=>true);
            Check(AndroidPublishing.Desktop(feed)!.Files.Length==0&&AndroidPublishing.Current(feed)!.Changed.Length==0,"combined signed restore");
            var mobileCatalog=File.ReadAllBytes(AndroidPublishing.Active(feed));
            win.Tabs.SelectedIndex=0;
            Check(win.PackTarget.Text.Contains("686")&&win.PackTarget.Text.Contains("Bundled")&&win.Play.Text=="683","restore shows pack build without changing recorded Play availability");
            win.ConfirmTarget(_=>false);
            Check(win.Play.Text=="683","declining Play confirmation leaves fields unchanged");
            win.ConfirmTarget(s=>s.Contains("686"));
            Check(win.Play.Text=="686"&&win.AndMin.Text=="681"&&win.AndRec.Text=="683","confirming a signed target only fills the Play field");
            Click(win.AndRequired);
            Check(win.AndMin.Text=="686"&&win.AndRec.Text=="686"&&win.WinMin.Text=="0.0.87","Android require is scoped to Android");
            Click(win.AndOptional);
            Check(win.AndRec.Text=="686"&&win.AndMin.Text=="681"&&win.DraftState.Text=="Pending Android","Android recommend keeps saved minimum");
            await win.VerifyAsync();
            await win.ApplyAsync(text=>text.Contains("Android 681 / 686")&&text.Contains("Play 686"));
            Check(win.Saved.Text.Contains("Android 681 / 686")&&win.DraftState.Text==""&&mobileCatalog.SequenceEqual(File.ReadAllBytes(AndroidPublishing.Active(feed))),"Android policy persists without replacing catalog");
            Check(AndroidPublishing.Desktop(feed)!.Revision==5,"version edits preserve signed Windows content");
            win.Play.Text="687";
            Click(win.AndRequired);
            Check(win.PackNote.Text.Contains("blocks build 686"),"minimum incompatible with active packs flagged");
            await win.VerifyAsync();
            bool warned=false;
            await win.ApplyAsync(text=>{warned=text.Contains("Build 686 will be blocked");return false;});
            Check(warned,"confirmation warns of blocked content");
            win.Play.Text="invalid";
            Check(!win.AndRequired.IsEnabled&&!win.AndOptional.IsEnabled&&!win.Publish.IsEnabled,"invalid Play entry disables shortcuts and approval");
            Click(win.Reset);
            var catalogPath=AndroidPublishing.Active(feed);
            File.WriteAllText(catalogPath,"invalid");
            Click(win.Reset);
            Check(win.UseTarget.Visibility==Visibility.Collapsed&&win.PackTarget.Text.Contains("could not be verified")&&win.Validate.IsEnabled,"malformed catalog does not block Windows validation");
            File.WriteAllBytes(catalogPath,mobileCatalog);

            // Reproduce the reported blank Play fields with a signed 686 catalog.
            win.Choose(Stage("0.0.88"));
            await win.VerifyAsync();
            await win.ApplyAsync(_=>true);
            Check(win.Live.Text=="0.0.88"&&AndroidPublishing.Desktop(feed)==null,"new Windows app clears previous build content");
            var clean=Path.Combine(dir,"blank-levels");
            var cleanRoot=Path.Combine(clean,"IRLMMO.DesktopReleases");
            Directory.CreateDirectory(cleanRoot);
            File.Copy(file,Path.Combine(cleanRoot,"windows-public.pem"));
            File.Copy(publicAndroid,AndroidPublishing.Key(cleanRoot));
            var nextWindow=new MainWindow(clean,Audit);
            win=nextWindow;
            win.Choose(Stage("0.0.90"));
            await win.VerifyAsync();
            await win.ApplyAsync(_=>true);
            Click(win.Required);
            win.Tabs.SelectedIndex=3;
            await win.ReviewAndroid(firstAndroid);
            await win.PublishAndroid(_=>true);
            win.Tabs.SelectedIndex=0;
            Check(win.PackTarget.Text.Contains("686")&&win.Play.Text==""&&win.AndMin.Text==""&&win.AndRec.Text==""&&!win.AndRequired.IsEnabled,"new content is visible with Play unconfirmed");
            Check(win.DraftState.Text=="Pending Windows"&&win.WinMin.Text=="0.0.90"&&win.Saved.Text.Contains("0.0.86 / 0.0.90"),"switching tabs preserves and distinguishes the Windows draft");
            Shot("requirements-blank");
            win.ConfirmTarget(_=>true);
            Click(win.AndOptional);
            Check(win.AndMin.Text==""&&win.AndRec.Text=="686"&&win.DraftState.Text=="Pending Windows and Android","first recommendation creates no Android minimum");
            Click(win.AndRequired);
            await win.VerifyAsync();
            Check(win.Publish.IsEnabled,"first Android requirement validates with confirmed build");
            Shot("requirements-confirmed",830,482);
            await win.ApplyAsync(_=>true);
            Check(win.AndMin.Text=="686"&&win.Saved.Text.Contains("686 / 686")&&win.WinMin.Text=="0.0.90","both confirmed changes persisted");
            Check(win.AndOptional.IsEnabled&&win.AndRequired.IsEnabled,"both Android shortcuts re-enable after save");
            Shot("requirements-saved");
            win.Tabs.SelectedIndex=4;
            Shot("security-passed");

            Console.WriteLine($"{count} manager checks passed");
        }
        finally{Directory.Delete(dir,true);}
    }
}

sealed class DownloadHandler(Func<HttpRequestMessage,HttpResponseMessage> reply):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        =>Task.FromResult(reply(req));
}
