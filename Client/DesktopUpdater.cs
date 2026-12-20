using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // Use the Android account stack and its own error and busy cards. Only the byte
    // indicator is native, in the area where AuthActivity normally shows busy text.
    private Action<UpdateStep> DrawUpdater(bool demo = false, string? error = null, Action? retry = null, Action? exit = null, bool optional = false, string? content = null)
    {
        ClearView();
        const string doc = "Account.editor.json";
        string scene = content!=null ? "Game content update" : error == null ? "Connecting" : "Connection error";
        var ui = new SharedUi(catalog, doc, "Phone", scene);
        var valley = ui.Render("account45", double.NaN, double.NaN);
        root.Children.Add(valley);
        var pages = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(pages);
        var meter = new ProgressBar
        {
            Height = 9, Maximum = 1, Margin = new Thickness(0, 7, 0, 0),
            Background = new SolidColorBrush(Color.FromRgb(34, 55, 79)),
            BorderThickness = new Thickness(0), Foreground = gold
        };
        var detail = SharedUi.Text(catalog.Node(doc, "note36Body")!, "");
        var progress = Stack(detail, meter);
        ui.Controls["account.progress"] = progress;
        if(content!=null)
        {
            ui.Values["account.contentDetails"]=content;
            ui.Actions["account.do.download"]=retry!;
            ui.Actions["account.do.later"]=exit!;
        }
        ui.Values["account35"] = "Checking for updates";
        ui.Values["account38"] = optional ? "Update available" : "Update paused";
        ui.Values["account.error"] = error ?? "";
        ui.Values["account.do.back"] = optional ? "Play now" : "Exit";
        ui.Values["account.do.retry"] = optional ? "Update now" : "Retry";
        ui.Actions["account.do.retry"] = retry ?? (() => _ = RunUpdater());
        ui.Actions["account.do.back"] = exit ?? Close;
        ui.Values["account.version"] = (demo ? "Preview   ·   " : "") + "Desktop " + UpdateCheck.Current;
        foreach (var node in catalog.Node(doc, "account98").Rows("children"))
        {
            if (node.Str("when","Always") != "Always" && node.Str("when") != scene) continue;
            if (ui.Box(node, PhoneW, PhoneH) is not {} box) continue;
            var child = ui.Build(node, box.Width, box.Height);
            // Compact vertical spacing keeps the centered launch controls visible at 850x600.
            child.Margin = new Thickness(0, node.Str("id") == "account43" ? 0 : 12, 0, 0);
            pages.Children.Add(child);
        }
        return step =>
        {
            if (closing || error != null) return;
            TutorialParts(ui.Elements["account35"]).OfType<TextBlock>().Single().Text = step.Title;
            detail.Text = step.Detail;
            meter.IsIndeterminate = step.Fraction == null;
            meter.Value = step.Fraction ?? 0;
            System.Windows.Automation.AutomationProperties.SetName(meter, step.Detail);
        };
    }

    // GetStreamAsync reports non-success HTTP status codes as HttpRequestException.
    // Keep server responses distinct from a connection failure, without echoing response bodies.
    internal static string PackageFailure(System.Net.Http.HttpRequestException failure,string version) =>
        failure.StatusCode switch
        {
            System.Net.HttpStatusCode.NotFound => $"Desktop {version} ZIP unavailable (HTTP 404). Retry later.",
            System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized =>
                $"Update access denied (HTTP {(int)failure.StatusCode.Value}). Contact support.",
            {} code => $"Update server returned HTTP {(int)code}. Retry later.",
            null => "Download interrupted. Check your connection and retry."
        };

    internal static string PackPrompt(long bytes)=>
        $"Download {Math.Ceiling(bytes/10000d)/100:F2} MB of game content? Changes apply before you play.";

    async Task CheckPacks(string raw,CancellationToken ct)
    {
        try
        {
            var bytes=System.Text.Encoding.UTF8.GetBytes(raw);
            var pem=UpdateCheck.PublicKey();
            var next=IRLMMO.Content.WindowsCatalog.Verify(bytes,pem,UpdateCheck.Current.ToString());
            if(next.Revision<=(WindowsPacks.Active?.Revision??0))return;
            var dir=WindowsPacks.Cache;
            var needed=await Task.Run(()=>new WindowsPacks(dir,next).Needed(),ct);
            ct.ThrowIfCancellationRequested();
            if(needed>0)
            {
                var answer=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                DrawUpdater(content:PackPrompt(needed),retry:()=>answer.TrySetResult(true),exit:()=>answer.TrySetResult(false));
                if(!await answer.Task.WaitAsync(ct))return;
            }
            var show=DrawUpdater();
            show(new("Updating game content","Checking downloaded files"));
            var progress=new Progress<UpdateStep>(show);
            var origin=api!.BaseUri;
            var verified=await Task.Run(()=>WindowsPacks.Stage(dir,pem,bytes,
                (id,size,token)=>UpdateCheck.DownloadEffects(origin,new EffectRelease(id,size),token),progress,ct),ct);
            if(closing)return;
            show(new("Applying game content","Reloading game resources"));
            await Dispatcher.Yield(DispatcherPriority.Background);
            if(closing)return;
            var previous=audio;
            audio=new GameAudio(layoutPreferences!=null);
            audio.Active(IsActive);
            previous.Dispose();
            WindowsPacks.Select(verified);
            WindowsPacks.RecordSelection();
            updateStatus="Game content updated.";
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            updateStatus=ex switch
            {
                System.Net.Http.HttpRequestException {StatusCode:{} code}=>$"Content unavailable (HTTP {(int)code}). Keeping current files.",
                InvalidDataException=>"Content verification failed. Keeping current files.",
                _=>"Content update interrupted. Retry at next sign-in."
            };
        }
    }

    // A second session in this window has no startup check. Refresh the
    // content offer only after the old world has stopped and before login.
    async Task ReturnToLogin(string notice="")
    {
        if(layoutPreferences!=null && !preview && !closing && api!=null)
        {
            var ct=appLifetime.Token;
            updateStatus="";
            var show=DrawUpdater();
            show(new("Checking game content","Contacting the release server"));
            try
            {
                var result=await UpdateCheck.CheckAsync(api,settings,new Progress<string>(),ct);
                if(!closing && result.AllowLogin && result.Content is {} offer)
                    await CheckPacks(offer,ct);
            }
            catch(OperationCanceledException) when(closing){return;}
        }
        if(!closing)await ShowLoginAsync(notice:notice);
    }

    private bool updating, triedInstalled;
    private async Task RunUpdater(bool accepted = false, bool later = false)
    {
        if (updating || closing) return;
        updating = true;
        var ct = appLifetime.Token;
        var show = DrawUpdater();
        show(new("Checking for updates", "Contacting the release server"));
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            ct.ThrowIfCancellationRequested();
            UpdateCheck.LauncherReady();
            var rootPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "IRLMMO", "Desktop", "releases");
            if(!triedInstalled)
            {
                triedInstalled=true;
                if(await UpdateCheck.Resume(rootPath,show,ct)){if(!closing)Close();return;}
                if(closing)return;
            }
            api ??= new GameApi(settings.ApiBaseUrl);
            var result = await UpdateCheck.CheckAsync(api, settings, new Progress<string>(), ct);
            if (closing) return;
            if (result.AllowLogin)
            {
                updateStatus = result.Message;
                if(result.Content is {} catalog)
                {
                    // Do not hold the binary installer's first-login handshake open for a player decision.
                    if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IRLMMO_START_EVENT")))
                        await CheckPacks(catalog,ct);
                    if(closing)return;
                }
                else if (WindowsPacks.Active==null && result.Effects is {} effects)
                {
                    var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "IRLMMO", "Desktop", "packs");
                    updateStatus = await EffectUpdates.Prepare(cache, effects,
                        token => UpdateCheck.DownloadEffects(api.BaseUri, effects, token), show, ct);
                    if (closing) return;
                }
                await ShowLoginAsync(reconnect: true);
                return;
            }
            if (result.Release is not {} release) { DrawUpdater(error: result.Message); return; }
            // Recheck the signed offer on either choice. A newly raised minimum always wins.
            var pointer = Path.Combine(rootPath,"current.txt");
            bool optional = release.Format==WindowsBundle.Format && UpdateCheck.Current >= UpdateCheck.Parse(release.Minimum);
            try
            {
                if(optional && !accepted && (later || !File.Exists(pointer) || File.ReadAllText(pointer)!=release.Version))
                {
                    if(later)
                    {
                        updateStatus = $"Desktop {release.Version} is available.";
                        await ShowLoginAsync(reconnect:true);
                        return;
                    }
                    DrawUpdater(error:$"Desktop {release.Version} is ready ({Math.Ceiling(release.Bytes/1048576d)} MB). You can keep playing on {UpdateCheck.Current}.",
                        retry:()=>_ = RunUpdater(accepted:true),exit:()=>_ = RunUpdater(later:true),optional:true);
                    return;
                }
                await UpdateCheck.Install(rootPath, release, (offset,token) => UpdateCheck.Download(api.BaseUri, release, offset, token),
                    (path, token) => UpdateCheck.StartRelease(path, release, token), show, ct, result.Envelope);
                if (!closing) Close();
            }
            catch (Exception ex) when (!closing)
            {
                string problem = ex switch
                {
                    InvalidDataException => "The file did not match the signed release. Retry the download.",
                    UnauthorizedAccessException => "Windows denied access to the update folder.",
                    OperationCanceledException => "The download or startup timed out. Please retry.",
                    System.Net.Http.HttpRequestException failure => PackageFailure(failure,release.Version),
                    _ => "Could not install or start the update. Check disk space and close other launchers."
                };
                if (UpdateCheck.Current < UpdateCheck.Parse(release.Minimum))
                    problem = $"Desktop {release.Minimum} or newer required. " + problem;
                if(optional)
                    DrawUpdater(error:problem,retry:()=>_ = RunUpdater(accepted:true),exit:()=>_ = RunUpdater(later:true),optional:true);
                else DrawUpdater(error: problem);
            }
        }
        catch (Exception) when (closing) { }
        catch (OperationCanceledException) { DrawUpdater(error:"Windows startup timed out. Please retry."); }
        finally { updating = false; }
    }

    internal async Task UpdatePreview()
    {
        var show = DrawUpdater(demo:true);
        var version = UpdateCheck.Current;
        try
        {
            show(new("Checking for updates", "Offline preview"));
            await Task.Delay(1200, appLifetime.Token);
            for (int i = 0; i <= 100; ++i)
            {
                show(new($"Downloading {version.Major}.{version.Minor}.{version.Build+1}",
                    $"{48 * i / 100d:F1} of 48.0 MB    ·    {i}%", i / 100d));
                await Task.Delay(55, appLifetime.Token);
            }
            show(new("Verifying update", "Checking the example package"));
            await Task.Delay(1300, appLifetime.Token);
            show(new("Ready to play", "Preview complete. No files changed.", 1));
        }
        catch (OperationCanceledException) when (closing) { }
    }
}
