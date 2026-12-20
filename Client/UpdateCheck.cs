using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal sealed record EffectRelease(string Sha256, long Bytes);
internal sealed record ReleaseInfo(string Version, string Minimum, string Platform, string Channel,
                                   string Sha256, long Bytes, EffectRelease? Effects = null,
                                   string? Format = null, string? TreeSha256 = null, string? Recommended = null);
internal sealed record UpdateResult(bool AllowLogin, string Message, ReleaseInfo? Release = null, EffectRelease? Effects = null, string? Envelope = null, string? Content = null);
internal sealed record UpdateStep(string Title, string Detail, double? Fraction = null);

internal static class UpdateCheck
{
    internal static readonly Version Current = new(typeof(UpdateCheck).Assembly.GetName().Version!.ToString(3));
    // Only a public verification key may be embedded. No key means no downloadable releases.
    internal static string PublicKey()
    {
        using var stream = typeof(UpdateCheck).Assembly.GetManifestResourceStream("DesktopRelease.pem");
        return stream == null ? "" : new StreamReader(stream).ReadToEnd();
    }

    internal static Version Parse(string value)
    {
        if (!Version.TryParse(value, out var v) || v.Build < 0 || v.Revision >= 0 || v.ToString() != value)
            throw new InvalidDataException("Invalid desktop version.");
        return v;
    }

    internal static ReleaseInfo Verify(JsonNode manifest, string pem)
    {
        if (string.IsNullOrWhiteSpace(pem)) throw new InvalidDataException("No release key in this build.");
        var payload = Convert.FromBase64String(manifest.Str("payload"));
        var signature = Convert.FromBase64String(manifest.Str("signature"));
        if (!pem.Trim().StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal)) throw new InvalidDataException();
        using var key = RSA.Create();
        key.ImportFromPem(pem);
        if (payload.Length > 4096 || key.KeySize < 2048 ||
            !key.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new InvalidDataException("Invalid release signature.");
        var release = JsonSerializer.Deserialize<ReleaseInfo>(payload) ?? throw new InvalidDataException();
        if (release.Platform != "win-x64" || release.Channel != "stable" ||
            Parse(release.Minimum) > Parse(release.Version) || release.Bytes is < 1 or > 1073741824 ||
            release.Sha256 is not { Length: 64 } || !release.Sha256.All(char.IsAsciiHexDigitUpper))
            throw new InvalidDataException("Invalid release metadata.");
        if (release.Effects is {} effects && (effects.Bytes is < 12 or > CombatEffectPack.MaxBytes ||
            effects.Sha256 is not { Length: 64 } || !effects.Sha256.All(char.IsAsciiHexDigitUpper)))
            throw new InvalidDataException("Invalid combat effects metadata.");
        if (release.Format is not (null or WindowsBundle.Format) ||
            (release.Format==null ? release.TreeSha256!=null : release.TreeSha256 is not {Length:64} || !release.TreeSha256.All(char.IsAsciiHexDigitUpper)))
            throw new InvalidDataException("Invalid package format.");
        // The operator can adjust rollout levels over HTTPS within the signed compatibility range.
        // No policy field can select a binary, an origin, a hash or a different signing key.
        if (release.Format==WindowsBundle.Format)
        {
            var policy=manifest.At("policy");
            var minimum=policy.Str("windowsMinimum",release.Minimum);
            var recommended=policy.Str("windowsRecommended",release.Version);
            if(Parse(minimum)<Parse(release.Minimum) || Parse(recommended)<Parse(minimum) || Parse(recommended)>Parse(release.Version))
                throw new InvalidDataException("Inconsistent Windows rollout levels.");
            release=release with { Minimum=minimum, Recommended=recommended };
        }
        else if(release.Recommended!=null) throw new InvalidDataException();
        return release;
    }

    public static async Task<UpdateResult> CheckAsync(GameApi api, ClientSettings settings, IProgress<string> progress,
        CancellationToken ct, string? key = null)
    {
        progress.Report("Looking for a Windows release");
        key ??= api.IsOfflineFixture ? "" : PublicKey();
        bool development = !settings.RequireDesktopManifest && key.Length == 0;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(9));
            var manifest = await api.ReleaseManifest(settings.DesktopManifestPath, timeout.Token);
            var release = Verify(manifest, key);
            return Parse(release.Recommended ?? release.Version) > Current
                ? new(false, $"Desktop {release.Version} is available.", release, Envelope:manifest.ToJsonString())
                : new(true, "Desktop is up to date.", Effects: Parse(release.Version) == Current ? release.Effects : null,
                    Content: Parse(release.Version)==Current ? manifest.At("content")?.ToJsonString() : null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException ||
                                   ex is ApiException { Status: HttpStatusCode.NotFound })
        {
            return new(development, development ? "Development build. No release service available."
                : "Could not reach the release service. Check your connection and retry.");
        }
        catch (Exception ex) when (ex is InvalidDataException or CryptographicException or FormatException
                                   or JsonException or ArgumentException or ApiException or InvalidOperationException)
        {
            return new(false, "The release could not be verified. No files were installed.");
        }
    }

    internal static async Task<HttpResponseMessage> Download(Uri origin, ReleaseInfo release, long offset,
        CancellationToken ct, HttpClient? transport=null)
    {
        if (origin.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException();
        var uri = new Uri(origin, "/desktop/releases/" + release.Sha256 + (release.Format==WindowsBundle.Format?".zip":".dll"));
        using var request = new HttpRequestMessage(HttpMethod.Get,uri);
        if(offset>0)request.Headers.Range=new System.Net.Http.Headers.RangeHeaderValue(offset,null);
        return await (transport??downloads).SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
    }

    // The partial file is private to the version and signed package hash. It is
    // never a launch candidate. Install verifies the completed bytes before use.
    internal static async Task FetchPackage(string part, ReleaseInfo release,
        Func<long,CancellationToken,Task<HttpResponseMessage>> open, Action<UpdateStep> show,CancellationToken ct)
    {
        long offset=File.Exists(part)?new FileInfo(part).Length:0;
        if(offset>=release.Bytes)offset=0;
        string title=$"Downloading {release.Version}";
        show(new(title,offset>0?"Resuming interrupted update":"Connecting to the release server",(double)offset/release.Bytes));
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var response=await open(offset,timeout.Token);
        if(response.StatusCode==HttpStatusCode.PartialContent)
        {
            var range=response.Content.Headers.ContentRange;
            if(offset==0 || range?.Unit!="bytes" || range.From!=offset || range.To!=release.Bytes-1 || range.Length!=release.Bytes)
                throw new InvalidDataException("Unexpected update range.");
        }
        else
        {
            response.EnsureSuccessStatusCode();
            if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("Unexpected package response.");
            offset=0; // Hosts without range support sent the complete file.
        }
        if(response.Content.Headers.ContentLength is long actual && actual!=release.Bytes-offset)
            throw new InvalidDataException("Wrong update size.");
        await using var input=await response.Content.ReadAsStreamAsync(timeout.Token);
        await using var output=new FileStream(part,offset==0?FileMode.Create:FileMode.Open,FileAccess.Write,FileShare.None,81920,true);
        if(output.Length!=offset)throw new InvalidDataException("Update changed while opening.");
        output.Position=offset;
        var buffer=new byte[81920];
        long count=offset,last=0;
        int n;
        while((n=await input.ReadAsync(buffer,timeout.Token))>0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            count+=n;
            if(count>release.Bytes)throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0,n),ct);
            if(Environment.TickCount64-last<75 && count<release.Bytes)continue;
            last=Environment.TickCount64;
            double fraction=(double)count/release.Bytes;
            show(new(title,$"{count / 1048576d:F1} of {release.Bytes / 1048576d:F1} MB    ·    {Math.Floor(fraction * 100)}%",fraction));
        }
        if(count!=release.Bytes)throw new EndOfStreamException("The release download stopped early.");
    }

    internal static Task<Stream> DownloadEffects(Uri origin, EffectRelease effects, CancellationToken ct)
    {
        if (origin.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException();
        return downloads.GetStreamAsync(new Uri(origin, "/desktop/packs/" + effects.Sha256 + ".irlpak"), ct);
    }

    static readonly HttpClient downloads = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    // All package work runs off the dispatcher. A new directory is invisible to the
    // launcher until the signed tree has been checked. Keep the prior version intact.
    static async Task<bool> Cached(string target, ReleaseInfo release, CancellationToken ct)
    {
        if (!Directory.Exists(target)) return false;
        WindowsBundle.Plain(target);
        try { return await Task.Run(()=>WindowsBundle.Tree(target,null,ct)==release.TreeSha256,ct); }
        catch(InvalidDataException) { return false; }
    }

    static async Task Expand(string part,string target,ReleaseInfo release,Action<UpdateStep> show,CancellationToken ct)
    {
        var staging=target+"-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        var progress=new Progress<double>(f=>show(new("Installing update",$"Unpacking game files  {Math.Floor(f*100)}%",f)));
        try
        {
            await Task.Run(()=>
            {
                using var archive=File.OpenRead(part);
                WindowsBundle.Extract(archive,staging,ct,((IProgress<double>)progress).Report);
            },ct);
            show(new("Verifying update","Checking the client and data packs"));
            if(!await Cached(staging,release,ct)) throw new InvalidDataException("Installed files differ from signed contents.");
            ct.ThrowIfCancellationRequested();
            if(Directory.Exists(target))
            {
                WindowsBundle.Plain(target);
                Directory.Move(target,target+".rejected-"+Guid.NewGuid().ToString("N"));
            }
            Directory.Move(staging,target);
        }
        finally { if(Directory.Exists(staging))Directory.Delete(staging,true); }
    }

    // current.txt selects a version only. Recover every executable path and
    // hash from a freshly verified signed envelope before reusing an install.
    internal static async Task<bool> Resume(string root, Action<UpdateStep> show,CancellationToken ct,
        Func<string,Version,CancellationToken,Task>? start=null)
    {
        string pointer=Path.Combine(root,"current.txt");
        var key=PublicKey();
        if(key.Length==0 || !File.Exists(pointer))return false;
        try
        {
            var version=Parse(File.ReadAllText(pointer));
            if(version<=Current)return false;
            string folder=Path.Combine(root,version.ToString());
            WindowsBundle.Plain(folder);
            var info=new FileInfo(Path.Combine(folder,"installed.json"));
            if(!info.Exists || info.Length is <1 or >16384)return false;
            var release=Verify(JsonNode.Parse(File.ReadAllText(info.FullName))!,key);
            if(release.Format!=WindowsBundle.Format || Parse(release.Version)!=version)return false;
            string releaseDir=Path.Combine(folder,release.Sha256);
            WindowsBundle.Plain(releaseDir);
            string target=Path.Combine(releaseDir,"client");
            show(new("Verifying update",$"Checking installed Desktop {version}"));
            if(!await Cached(target,release,ct))return false;
            var file=Path.Combine(target,"IRLMMO.Desktop.dll");
            if(start!=null)await start(file,version,ct);
            else await Boot(file,version,ct,full:true,resuming:true);
            return true;
        }
        catch(Exception e) when(e is IOException or InvalidDataException or CryptographicException or
            FormatException or ArgumentException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false; // The normal online check can repair a damaged local cache.
        }
    }

    internal static async Task Install(string root, ReleaseInfo release, Func<long,CancellationToken,Task<HttpResponseMessage>> open,
        Func<string,CancellationToken,Task> boot, Action<UpdateStep> show, CancellationToken ct, string? envelope=null)
    {
        Directory.CreateDirectory(root);
        await using var exclusive = new FileStream(Path.Combine(root, "install.lock"), FileMode.OpenOrCreate,
            FileAccess.Write, FileShare.None);
        var version = Parse(release.Version);
        var pointer = Path.Combine(root, "current.txt");
        if (version <= Current || (File.Exists(pointer) && Parse(File.ReadAllText(pointer)) > version))
            throw new InvalidDataException("Refusing an older version.");
        var folder = Path.Combine(root, version.ToString(), release.Sha256);
        Directory.CreateDirectory(folder);
        var full=release.Format==WindowsBundle.Format;
        var target = Path.Combine(folder,full?"client":"IRLMMO.Desktop.dll");
        var part = target + ".part";
        var pending = pointer + ".new";
        bool keepPartial=false;
        try
        {
            async Task<bool> Matches(string file)
            {
                show(new("Verifying update", $"Checking Desktop {version}"));
                await using var stream = File.OpenRead(file);
                return stream.Length == release.Bytes &&
                    Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) == release.Sha256;
            }

            if(full)show(new("Verifying update","Checking for a previously verified installation"));
            if (full ? !await Cached(target,release,ct) : !File.Exists(target) || !await Matches(target))
            {
                try { await FetchPackage(part,release,open,show,ct); }
                catch(Exception ex) when (ex is IOException or OperationCanceledException ||
                    ex is HttpRequestException { StatusCode: not HttpStatusCode.RequestedRangeNotSatisfiable })
                {
                    keepPartial=full && File.Exists(part) && new FileInfo(part).Length>0 && new FileInfo(part).Length<release.Bytes;
                    throw;
                }
                if (!await Matches(part)) throw new InvalidDataException();
                if(full) await Expand(part,target,release,show,ct);
                else File.Move(part, target, true);
            }
            ct.ThrowIfCancellationRequested();
            show(new("Starting IRLMMO", $"Opening Desktop {version}", 1));
            if(full && envelope!=null)
            {
                if(Verify(JsonNode.Parse(envelope)!,PublicKey())!=release)throw new InvalidDataException("Release changed during installation.");
                var record=Path.Combine(root,version.ToString(),"installed.json");
                File.WriteAllText(record+".new",envelope);
                File.Move(record+".new",record,true);
            }
            File.WriteAllText(pending, version.ToString());
            await boot(full ? Path.Combine(target,"IRLMMO.Desktop.dll") : target, ct);
            File.Move(pending, pointer, true);
        }
        finally
        {
            if(!keepPartial)File.Delete(part);
            File.Delete(pending);
        }
    }

    internal static async Task Boot(string assembly, Version expected, CancellationToken ct, bool probe = false, bool full = false, bool resuming = false)
    {
        var actual = System.Reflection.AssemblyName.GetAssemblyName(assembly);
        if (actual.Name != "IRLMMO.Desktop" || actual.Version?.ToString(3) != expected.ToString())
            throw new InvalidDataException("The package version does not match the signed manifest.");

        // Reuse the installed app host and dependencies. Adding or updating a dependency
        // requires a new baseline installation until dependency packs are supported.
        string dir = Path.GetDirectoryName(assembly)!;
        string path = Path.Combine(dir, "IRLMMO.Desktop.exe");
        string baseline = ClientSettings.Installation;
        if(!full) await Task.Run(() =>
        {
            var files = new[] { "IRLMMO.Desktop.exe", "IRLMMO.Desktop.deps.json", "IRLMMO.Desktop.runtimeconfig.json" };
            foreach (var name in files.Concat(Directory.EnumerateFiles(baseline, "*.dll")
                .Select(f => Path.GetFileName(f)).Where(name => !name.Equals("IRLMMO.Desktop.dll", StringComparison.OrdinalIgnoreCase))))
            {
                ct.ThrowIfCancellationRequested();
                string source = Path.Combine(baseline, name), target = Path.Combine(dir, name);
                // Another instance or a just-exited process can still hold the app
                // host open. Only reuse dependencies identical to this baseline.
                if (File.Exists(target))
                {
                    using var installed = File.OpenRead(target);
                    using var original = File.OpenRead(source);
                    if (installed.Length == original.Length &&
                        SHA256.HashData(installed).AsSpan().SequenceEqual(SHA256.HashData(original))) continue;
                }
                File.Copy(source, target, true);
            }
        }, ct);
        var id = Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\IRLMMO-" + id);
        var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! };
        // The new client performs its own version check. The event never authorizes login.
        if(full) start.Environment.Remove("IRLMMO_BASE_INSTALL");
        else start.Environment["IRLMMO_BASE_INSTALL"] = baseline;
        if (probe) {
            start.ArgumentList.Add("--update-boot-probe");
            if(full) start.ArgumentList.Add("--verify-bundle");
        }
        start.Environment.Remove("IRLMMO_START_EVENT");
        start.Environment[resuming?"IRLMMO_RESUME_EVENT":"IRLMMO_START_EVENT"] = id;
        using var child = Process.Start(start) ?? throw new IOException();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            while (!ready.WaitOne(0))
            {
                if (child.HasExited && !ready.WaitOne(0)) throw new IOException("The new client closed during startup.");
                await Task.Delay(100, timeout.Token);
            }
            if (probe)
            {
                await child.WaitForExitAsync(timeout.Token);
                if (child.ExitCode != 0) throw new IOException("The startup probe failed.");
            }
        }
        catch
        {
            if (!child.HasExited && !ready.WaitOne(0)) child.Kill();
            throw;
        }
    }

    internal static async Task StartRelease(string file, ReleaseInfo release, CancellationToken ct)
    {
        var version=Parse(release.Version);
        bool full=release.Format==WindowsBundle.Format;
        if(full) await Boot(file,version,ct,probe:true,full:true);
        ct.ThrowIfCancellationRequested();
        await Boot(file,version,ct,full:full);
    }

    internal static void LoginReady() => Signal("IRLMMO_START_EVENT");
    internal static void LauncherReady() => Signal("IRLMMO_RESUME_EVENT");
    private static void Signal(string name)
    {
        if (!Guid.TryParseExact(Environment.GetEnvironmentVariable(name), "N", out var id)) return;
        Environment.SetEnvironmentVariable(name, null);
        if (EventWaitHandle.TryOpenExisting(@"Local\IRLMMO-" + id.ToString("N"), out var ready))
            using (ready) ready.Set();
    }
}
