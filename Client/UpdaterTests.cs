using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

internal static class UpdaterTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        string Failure(HttpStatusCode? status)=>MainWindow.PackageFailure(new HttpRequestException("internal server detail",null,status),"0.0.90");
        check(Failure(HttpStatusCode.NotFound)=="Desktop 0.0.90 ZIP unavailable (HTTP 404). Retry later.","missing ZIP reports release and HTTP 404");
        check(Failure(HttpStatusCode.Forbidden).Contains("HTTP 403")&&Failure(HttpStatusCode.Unauthorized).Contains("HTTP 401"),"access denial reports its HTTP status");
        check(Failure(HttpStatusCode.BadGateway).Contains("HTTP 502")&&!Failure(HttpStatusCode.BadGateway).Contains("internal")&&Failure(null).Contains("connection"),"gateway and connection errors are distinct");
        using var key = RSA.Create(2048);
        string pem = key.ExportSubjectPublicKeyInfoPem();
        await PackTests.Run(key,check);
        byte[] package = RandomNumberGenerator.GetBytes(200000);
        var release = new ReleaseInfo("1.3.0", "1.2.0", "win-x64", "stable",
            Convert.ToHexString(SHA256.HashData(package)), package.Length);
        JsonObject Signed(ReleaseInfo data)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
            return new JsonObject
            {
                ["payload"] = Convert.ToBase64String(bytes),
                ["signature"] = Convert.ToBase64String(key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            };
        }
        var handler = new SelfTest.FakeHandler();
        var settings = new ClientSettings("https://test.invalid", "/desktop/manifest.json", true);
        using var api = new GameApi(settings.ApiBaseUrl, handler, "offline-update");
        Task<UpdateResult> Check(JsonObject value, string? verificationKey = null)
        {
            handler.Handle = r => {
                check(r.Headers.Authorization == null && r.RequestUri!.AbsolutePath == settings.DesktopManifestPath &&
                      r.Headers.GetValues("X-IRLMMO-Platform").Single() == "windows" &&
                      r.Headers.GetValues("X-IRLMMO-Version").Single() == UpdateCheck.Current.ToString(), "versioned anonymous release request");
                return Task.FromResult(SelfTest.Json(value.ToJsonString()));
            };
            return UpdateCheck.CheckAsync(api, settings, new Progress<string>(), default, verificationKey ?? pem);
        }
        var embedded = UpdateCheck.PublicKey();
        var shipped = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"manifest-0.0.93.test.json")))!.AsObject();
        check(await Check(shipped, embedded) is { AllowLogin:true, Release:null, Content:null, Effects:null },
            "local launcher verifies signed 0.0.93 and keeps the newer local client");
        check(await Check(shipped, "") is { AllowLogin:false, Release:null },
            "missing verification key cannot accept a manifest");
        check(await Check(Signed(release), embedded) is { AllowLogin:false, Release:null },
            "local launcher rejects a different release signer");
        var found = await Check(Signed(release));
        check(!found.AllowLogin && found.Release == release, "signed update gates sign-in");
        check((await Check(Signed(release with { Version = UpdateCheck.Current.ToString(), Minimum = "0.0.1" }))).AllowLogin,
            "running assembly accepted");
        check((await Check(Signed(release with { Version = "0.0.1", Minimum = "0.0.1" }))).AllowLogin, "older release ignored");
        var bundle=release with { Format=WindowsBundle.Format, TreeSha256=release.Sha256, Minimum="0.0.1" };
        var packOnly=Signed(bundle with {Version=UpdateCheck.Current.ToString()});
        packOnly["content"]=new JsonObject{["payload"]="fixture",["signature"]="fixture"};
        check(await Check(packOnly) is {AllowLogin:true,Content:not null,Release:null},"matching Windows app offers separate packs");
        var otherBuild=Signed(bundle);
        otherBuild["content"]=packOnly["content"]!.DeepClone();
        check(await Check(otherBuild) is {AllowLogin:false,Content:null,Release:not null},"application release takes priority over packs");
        var offer=Signed(bundle);
        offer["policy"]=new JsonObject { ["windowsMinimum"]="0.0.1",["windowsRecommended"]="1.2.0" };
        check((await Check(offer)).Release is {Recommended:"1.2.0", Minimum:"0.0.1"},"optional update has separate recommendation and floor");
        offer["policy"]!["windowsRecommended"]=UpdateCheck.Current.ToString();
        check((await Check(offer)).AllowLogin,"no prompt at recommendation");
        foreach(var wrong in new[]{"0.0.0","1.4.0","bad"}){
            offer["policy"]!["windowsRecommended"]=wrong;
            check(await Check(offer) is {AllowLogin:false,Release:null},"bad rollout thresholds blocked");
        }
        check(await Check(Signed(bundle with { TreeSha256 = "bad" })) is {AllowLogin:false,Release:null},"invalid tree digest rejected");
        var forged = Signed(release);
        forged["payload"] = Signed(release with { Minimum = "0.0.1" }).Str("payload");
        foreach (var bad in new[] { forged, new JsonObject(), Signed(release with { Platform = "android" }),
                 Signed(release with { Bytes = 0 }), Signed(release with { Minimum = "2.0.0" }) })
            check(await Check(bad) is { AllowLogin:false, Release:null }, "untrusted or invalid manifest blocked");

        using var resource = CombatEffectPack.Resource("combat-vfx.irlpak");
        var original = new byte[(int)resource.Length];
        resource.ReadExactly(original);
        static EffectRelease Descriptor(byte[] bytes) => new(Convert.ToHexString(SHA256.HashData(bytes)),bytes.Length);
        var effects = Descriptor(original);
        var exact = release with { Version = UpdateCheck.Current.ToString(), Minimum = "0.0.1", Effects = effects };
        check((await Check(Signed(exact))) is {AllowLogin:true, Release:null, Effects:var selected} && selected == effects,
            "signed pack applies without changing the running version");
        check((await Check(Signed(exact with {Version="0.0.1"}))).Effects == null &&
              (await Check(Signed(release with {Effects=effects}))) is {AllowLogin:false, Effects:null},
            "other code versions cannot select this pack or skip a required update");
        foreach (var bad in new[] {effects with {Bytes=CombatEffectPack.MaxBytes+1},effects with {Sha256="../bad"}})
            check(!(await Check(Signed(exact with {Effects=bad}))).AllowLogin,"invalid signed pack metadata blocked");
        var cache = Directory.CreateTempSubdirectory("IRLMMO-Effects-");
        var bundled = CombatEffectPack.Installed;
        try
        {
            int opens=0;
            var steps=new List<UpdateStep>();
            Task<string> Load(EffectRelease? descriptor, byte[] bytes, CancellationToken ct=default) =>
                EffectUpdates.Prepare(cache.FullName,descriptor,_=>{
                    opens++;
                    return Task.FromResult<Stream>(new MemoryStream(bytes));
                },steps.Add,ct);
            string path = Path.Combine(cache.FullName,"effects.irlpak");
            string partial = Path.Combine(cache.FullName,"effects.part");
            await Load(effects,original);
            check(opens==1 && CombatEffectPack.Installed!=bundled && File.Exists(path) &&
                  steps.Any(x=>x.Fraction is >0 and <1), "verified pack selected with progress");
            await Load(effects,[]);
            check(opens==1 && CombatEffectPack.Installed!=bundled,"signed pack cache reverified without transfer");
            var changed=original.ToArray();
            // Reorder whole entries to exercise a distinct valid revision with unchanged artwork.
            int firstLength=36+System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(original.AsSpan(44));
            original.AsSpan(12+firstLength).CopyTo(changed.AsSpan(12));
            original.AsSpan(12,firstLength).CopyTo(changed.AsSpan(changed.Length-firstLength));
            var second=Descriptor(changed);
            foreach (var bad in new[]{ original, changed[..100], changed.Concat(new byte[]{0}).ToArray() })
                check((await Load(second,bad)).Contains("built-in") && CombatEffectPack.Installed==bundled &&
                    !File.Exists(partial) && File.ReadAllBytes(path).SequenceEqual(original),"damaged effects keep last working file and use bundle");
            var missing=changed.ToArray(); missing[12]^=1;
            check((await Load(Descriptor(missing),missing)).Contains("built-in") && !File.Exists(partial),
                "incompatible sheet catalogue rejected even with matching digest");
            try { await Load(second,changed,new CancellationToken(true)); throw new Exception("Ignored cancellation"); }
            catch(OperationCanceledException) { check(!File.Exists(partial),"cancelled effects kept cache"); }
            await Load(second,changed);
            check(File.ReadAllBytes(path).SequenceEqual(changed),"atomically installed compatible second revision");
            int prior=opens;
            await Load(effects,[]);
            check(opens==prior && CombatEffectPack.Installed!=bundled,"signed rollback reuses verified prior pack");
            await Load(null,[]);
            check(opens==prior && CombatEffectPack.Installed==bundled,"no pack descriptor restores embedded sheets");
            File.WriteAllBytes(path,[0,1,2]);
            await Load(second,changed);
            check(opens==prior+1 && File.ReadAllBytes(path).SequenceEqual(changed),"corrupted cache triggers repair");
        }
        finally { CombatEffectPack.SelectForLaunch(null); cache.Delete(true); }

        var hub = new Microsoft.AspNetCore.Http.Connections.Client.HttpConnectionOptions();
        api.ConfigureHub(hub);
        check(hub.Headers["X-IRLMMO-Version"] == UpdateCheck.Current.ToString() && hub.Headers["X-IRLMMO-Platform"] == "windows",
            "realtime advertises same Windows build");
        handler.Handle = _ => Task.FromResult(SelfTest.Json("""{"accessToken":"one","refreshToken":"two","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}"""));
        await api.LoginAsync("preview@example.invalid", "fake");
        string reason = "";
        api.SessionEnded += s => reason = s;
        handler.Handle = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) {
            Content = new StringContent("""{"error":"client_update_required"}""") });
        try { await api.GetAsync("/api/game/characters"); } catch (ApiException) { }
        check(reason == "client_update_required" && !api.SignedIn, "minimum raised during session ends gameplay");

        var dir = Directory.CreateTempSubdirectory("IRLMMO-Update-");
        try
        {
            var interrupted=release with {Format=WindowsBundle.Format};
            var prefix=package[..60000];
            var resumeRoot=Path.Combine(dir.FullName,"transfer");
            var part=Path.Combine(resumeRoot,release.Version,release.Sha256,"client.part");
            handler.Handle=_=>throw new HttpRequestException("offline fixture");
            var offline=await UpdateCheck.CheckAsync(api,settings,new Progress<string>(),default,pem);
            check(!offline.AllowLogin && offline.Message.Contains("retry"),"offline launch keeps the required release gate and offers retry");
            try
            {
                await UpdateCheck.Install(resumeRoot,interrupted,(_,_)=>{
                    var content=new ByteArrayContent(prefix);
                    content.Headers.ContentLength=package.Length;
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=content});
                },(_,_)=>throw new Exception("incomplete package launched"),_=>{},default);
                throw new Exception("missing interruption");
            }
            catch(EndOfStreamException){ }
            check(File.ReadAllBytes(part).SequenceEqual(prefix) && !File.Exists(Path.Combine(resumeRoot,"current.txt")),
                "interrupted app update preserves a resumable prefix without activating it");
            using var transport=new HttpClient(new SelfTest.FakeHandler{Handle=request=>{
                check(request.Headers.Range?.Ranges.Single().From==prefix.Length,"retry requests only missing app bytes");
                var body=new ByteArrayContent(package[prefix.Length..]);
                body.Headers.ContentRange=new System.Net.Http.Headers.ContentRangeHeaderValue(prefix.Length,package.Length-1,package.Length);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent){Content=body});
            }});
            await UpdateCheck.FetchPackage(part,interrupted,(offset,ct)=>UpdateCheck.Download(new Uri("https://test.invalid/"),interrupted,offset,ct,transport),_=>{},default);
            check(File.ReadAllBytes(part).SequenceEqual(package),"range retry reconstructs original update");
            File.WriteAllBytes(part,prefix);
            try
            {
                await UpdateCheck.FetchPackage(part,interrupted,(_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent){
                    Content=new ByteArrayContent(package)}),_=>{},default);
                throw new Exception("missing range accepted");
            }
            catch(InvalidDataException){check(File.ReadAllBytes(part).SequenceEqual(prefix),"bad range leaves original bytes intact");}
            await UpdateCheck.FetchPackage(part,interrupted,(_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                Content=new ByteArrayContent(package)}),_=>{},default);
            check(File.ReadAllBytes(part).SequenceEqual(package),"full response safely replaces partial update");
            File.Delete(part);
            var staged = Path.Combine(dir.FullName, "IRLMMO.Desktop.dll");
            File.Copy(typeof(UpdateCheck).Assembly.Location, staged);
            try { await UpdateCheck.Boot(staged, new Version(9,9,9), default, probe:true); throw new Exception("wrong assembly accepted"); }
            catch (InvalidDataException) { check(true, "mismatched assembly version blocked"); }
            await UpdateCheck.Boot(staged, UpdateCheck.Current, default, probe:true);
            check(File.Exists(Path.Combine(dir.FullName, "IRLMMO.Desktop.exe")) && !Directory.Exists(Path.Combine(dir.FullName,"Content")),
                "staged app host loads the login layout and signals readiness without copying game assets");

            var appHost = Path.Combine(dir.FullName,"IRLMMO.Desktop.exe");
            var config = Path.Combine(dir.FullName,"IRLMMO.Desktop.runtimeconfig.json");
            File.WriteAllText(config,"stale");
            using (File.Open(appHost,FileMode.Open,FileAccess.Read,FileShare.Read))
                await UpdateCheck.Boot(staged, UpdateCheck.Current, default, probe:true);
            check(File.ReadAllBytes(config).SequenceEqual(File.ReadAllBytes(Path.Combine(ClientSettings.Installation,Path.GetFileName(config)))),
                "repeat startup reuses locked matching host and repairs changed dependency");

            var marker = Path.Combine(dir.FullName, "current.txt");
            File.WriteAllText(marker, "1.1.0");
            var steps = new List<UpdateStep>();
            int boots = 0, downloads = 0;
            Task Install(byte[] bytes, bool fail = false, CancellationToken token = default) =>
                UpdateCheck.Install(dir.FullName, release, (offset,ct) => {
                    downloads++;
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content=new ByteArrayContent(bytes)});
                }, (file, ct) => {
                    boots++;
                    check(File.ReadAllBytes(file).SequenceEqual(package), "only verified bytes reach launch");
                    if (fail) throw new IOException();
                    return Task.CompletedTask;
                }, steps.Add, token);
            byte[] corrupt = package.ToArray();
            corrupt[0] ^= 1;
            foreach (var bad in new[] { corrupt, package[..10], package.Concat(new byte[]{0}).ToArray() })
            {
                try { await Install(bad); throw new Exception("accepted invalid package"); } catch (InvalidDataException) { }
                check(boots == 0 && !dir.EnumerateFiles("*.part",SearchOption.AllDirectories).Any(), "corrupt or incomplete package cleaned");
            }
            try { await Install(package, token:new CancellationToken(true)); throw new Exception("ignored cancellation"); }
            catch (OperationCanceledException) { }
            check(boots == 0 && File.ReadAllText(marker) == "1.1.0", "cancellation keeps prior install");
            try { await Install(package, true); } catch (IOException) { }
            check(boots == 1 && File.ReadAllText(marker) == "1.1.0", "failed startup retains previous version");
            int count = downloads;
            await Install(package);
            check(boots == 2 && downloads == count && File.ReadAllText(marker) == "1.3.0", "retry verifies cache and promotes after startup");
            check(steps.Any(s => s.Fraction is > 0 and < 1) && steps.Any(s => s.Title == "Verifying update"), "real transfer progress and verification");
            File.WriteAllText(marker, "1.4.0");
            try { await Install(package); throw new Exception("accepted downgrade"); } catch (InvalidDataException) { }
            check(boots == 2 && downloads == count, "no downgrade over newer installation");
        }
        finally { dir.Delete(true); }
    }
}

public sealed partial class MainWindow
{
    void CheckUpdater(Action<string,int,int> render)
    {
        var show = DrawUpdater();
        show(new("Checking for updates", "Contacting the release server"));
        render("smoke-updater-check.png", 850, 600);
        show(new("Downloading 1.3.0", "31.2 of 48.0 MB    ·    65%", .65));
        render("smoke-updater-download.png", 1440, 900);
        var bar = TutorialParts(root).OfType<ProgressBar>().Single();
        if (bar.IsIndeterminate || bar.Value != .65) throw new Exception("Updater did not display bytes");
        show(new("Updating combat effects", "3.8 of 5.8 MB   65%", .65));
        render("smoke-updater-effects.png",850,600);
        show(new("Verifying update", "Checking Desktop 1.3.0"));
        render("smoke-updater-verify.png", 1440, 900);
        show(new("Installing update","Unpacking game files  40%",.4));
        render("smoke-updater-install.png",850,600);
        if(bar.Value!=.4)throw new Exception("Install progress missing");
        show(new("Starting IRLMMO", "Opening Desktop 1.3.0", 1));
        render("smoke-updater-start.png", 1440, 900);
        show(new("Downloading game content","3.80 of 6.63 MB",.57));
        render("smoke-updater-packs.png",850,600);
        if(bar.Value!=.57)throw new Exception("Pack progress missing");
        show(new("Applying game content","Reloading game resources"));
        render("smoke-updater-apply.png",850,600);
        if(!bar.IsIndeterminate||!TutorialParts(root).OfType<TextBlock>().Any(t=>t.Text=="Reloading game resources"))
            throw new Exception("Pack activation message missing");
        int download=0,later=0;
        DrawUpdater(content:PackPrompt(6624312),retry:()=>download++,exit:()=>later++);
        render("smoke-updater-content.png",850,600);
        foreach(var b in TutorialParts(root).OfType<Button>().ToList())b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(download!=1||later!=1||!TutorialParts(root).OfType<TextBlock>().Any(t=>t.Text==PackPrompt(6624312)))
            throw new Exception("Pack choices or download details missing");
        int retries = 0, exits = 0;
        DrawUpdater(error:"Desktop 1.3.0 is ready (410 MB). You can keep playing on 1.2.0.",
            retry:()=>retries++,exit:()=>exits++,optional:true);
        render("smoke-updater-recommended.png",850,600);
        var buttons=TutorialParts(root).OfType<Button>().ToList();
        foreach(var b in buttons)b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(retries!=1||exits!=1||!new[]{"Update now","Play now"}.All(text=>TutorialParts(root).OfType<TextBlock>().Any(b=>b.Text==text)))
            throw new Exception("Recommendation needs both update and play actions");
        retries=exits=0;
        var missing=PackageFailure(new HttpRequestException(null,null,HttpStatusCode.NotFound),"0.0.90");
        DrawUpdater(error:missing,retry:()=>retries++,exit:()=>exits++,optional:true);
        render("smoke-updater-missing.png",850,600);
        if(!TutorialParts(root).OfType<TextBlock>().Any(t=>t.Text==missing))
            throw new Exception("Updater did not show the missing package message.");
        foreach(var b in TutorialParts(root).OfType<Button>().ToList())b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(retries!=1||exits!=1)throw new Exception("Missing optional ZIP must permit retry or play.");
        retries=exits=0;
        DrawUpdater(error:"Desktop 1.2.0 or newer required. The file did not match the signed release. Retry the download.",
            retry:() => retries++, exit:() => exits++);
        render("smoke-updater-required.png", 850, 600);
        foreach (var b in TutorialParts(root).OfType<Button>()) b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if (retries != 1 || exits != 1) throw new Exception("Update gate must offer retry and exit only");
    }
}
