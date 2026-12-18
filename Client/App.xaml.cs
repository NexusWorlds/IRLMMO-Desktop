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
        if (e.Args.Contains("--self-test"))
        {
            try { await SelfTest.RunAsync(); Shutdown(0); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "self-test.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        await window.StartAsync(e.Args.Contains("--preview"));
    }
}
