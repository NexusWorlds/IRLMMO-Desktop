using System.Windows;
using System.IO;

namespace IRLMMO.Desktop;

public partial class App : Application
{
    protected override void OnExit(ExitEventArgs e) { SpineAvatar.Stop(); base.OnExit(e); }
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Length>0&&e.Args[0]=="--discord-callback"){if(e.Args.Length==2)await DiscordAuthorization.Forward(e.Args[1]);Shutdown(0);return;}
        if (e.Args.Contains("--credential-vault-test"))
        {
            try { SelfTest.TestCredentialVault(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "credential-vault-test.txt"), "Windows Credential Manager write/read/delete passed."); Shutdown(0); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "credential-vault-test.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--audio-test"))
        {
            var report = Path.Combine(AppContext.BaseDirectory, "audio-test.txt");
            try { File.WriteAllText(report, await PresentationTests.VerifyAudioAsync()); Shutdown(0); }
            catch (Exception ex) { File.WriteAllText(report, ex.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--update-boot-probe"))
        {
            // No window, credential vault or live requests. Exercise the staged app host and login layout.
            try
            {
                using var api = new GameApi("https://test.invalid", new SelfTest.FakeHandler(), "boot-probe");
                if (e.Args.Contains("--verify-bundle")) {
                    if (UpdateCheck.PublicKey().Length==0) throw new InvalidDataException();
                    WindowsBundle.ValidatePacks(AppContext.BaseDirectory,typeof(App).Assembly);
                }
                var probe = new MainWindow(api);
                CombatEffectPack.Installed.ValidateSheets();
                await probe.ShowLoginAsync();
                UpdateCheck.LoginReady();
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--self-test"))
        {
            try { await SelfTest.RunAsync(); Shutdown(0); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "self-test.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        if(!e.Args.Contains("--preview")&&!e.Args.Contains("--update-preview"))
            await Task.Run(WindowsPacks.Activate);
        // A damaged data pack cannot render even the shared account scene.
        try { _ = ClientData.Text("client-settings.json"); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show("Windows game data is missing or damaged. Reinstall the complete signed client in a new folder.",
                "IRLMMO • Game data unavailable",MessageBoxButton.OK,MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        if(!e.Args.Contains("--preview")&&!e.Args.Contains("--update-preview"))WindowsPacks.RecordSelection();
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (e.Args.Contains("--update-preview")) { await window.UpdatePreview(); return; }
        await window.StartAsync(e.Args.Contains("--preview"));
    }
}
