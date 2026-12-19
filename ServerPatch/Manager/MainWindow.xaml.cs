using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ReleaseManager;

public partial class MainWindow : Window
{
    static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IRLMMO","ReleaseManager","server.txt");
    string parent;
    string Server => Path.Combine(parent,"IRLMMO.GameServer");
    string Root => Path.Combine(parent,"IRLMMO.DesktopReleases");
    string Key => Path.Combine(Root,"windows-public.pem");
    string Active => Path.Combine(Root,"manifest.json");
    string? stage;
    Snapshot? current, selected;
    Proposal? verified;
    bool busy, loading, ready;
    string notice="";
    bool problem;

    [STAThread]
    public static void Main()
    {
        try
        {
            var app=new Application();
            var path=File.Exists(Settings)?File.ReadAllText(Settings):@"D:\IRLMMO";
            app.Run(new MainWindow(Path.IsPathFullyQualified(path)?path:@"D:\IRLMMO"));
        }
        catch(Exception e){MessageBox.Show(e.Message,"Release Manager could not start");}
    }

    readonly Func<string,Task<AuditResult>> scan;
    internal MainWindow(string directory,Func<string,Task<AuditResult>>? scanner=null)
    {
        parent=directory;
        scan=scanner??ServerAudit.Scan;
        InitializeComponent();
        ResetAudit();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        foreach(var box in new[]{WinMin,WinRec,AndMin,AndRec,Play})
        {
            box.MaxLength=32;
            box.TextChanged+=(_,_)=>{
                if(!loading){UpdateHint();Invalidate("Changes are pending. Validate to review before publishing.");}
            };
        }
        Closing+=(_,e)=>{if(busy)e.Cancel=true;};
        ready=true;
        RefreshFeed();
        if(!File.Exists(Key))Tabs.SelectedIndex=2;
    }

    void Tell(string message,bool error=false)
    {
        Status.Text=message;
        Status.ToolTip=message;
        Status.Foreground=(Brush)new BrushConverter().ConvertFromString(error?"#A33119":"#125E5C")!;
        if(Tabs.SelectedIndex==0){notice=message;problem=error;}
    }
    void Invalidate(string message,bool error=false)
    {
        verified=null;
        Publish.IsEnabled=false;
        notice=message;problem=error;
        Tell(message,error);
    }
    async Task Run(string progress,Func<Task> work)
    {
        if(busy)return;
        busy=true;
        Actions.IsEnabled=Tabs.IsEnabled=false;
        Progress.Visibility=Visibility.Visible;
        Tell(progress);
        try {await work();}
        catch(Exception e){Invalidate(e.Message,true);}
        finally
        {
            busy=false;
            Actions.IsEnabled=Tabs.IsEnabled=true;
            Progress.Visibility=Visibility.Collapsed;
        }
    }
    bool Confirm(string title,string body)=>MessageBox.Show(this,body,title,MessageBoxButton.YesNo,
        MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    static string Size(Release r)=>$"{(r.Bytes+(r.Effects?.Bytes??0))/1_000_000d:0.00} MB";
    static string Pair(int? min,int? rec)=>$"{min?.ToString()??"—"} / {rec?.ToString()??"—"}";
    static string Summary(Levels l)=>$"Windows {l.WindowsMinimum} / {l.WindowsRecommended}     Android {Pair(l.AndroidMinimum,l.AndroidRecommended)}     Play {l.AndroidPublished?.ToString()??"—"}";
    static string Fingerprint(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static string ReadPublic(byte[] bytes)
    {
        if(bytes.Length>16384)throw new InvalidDataException("Select a public PEM file.");
        using var key=Publishing.OpenKey(System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        return Fingerprint(bytes);
    }
    internal void PinKey(string file,Func<string,bool> confirm)
    {
        var bytes=File.ReadAllBytes(file);
        if(!confirm(ReadPublic(bytes)))return;
        Directory.CreateDirectory(Root);
        using var stream=new FileStream(Key,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(bytes);
    }
    bool Installed()
    {
        static string Source(string path)=>File.ReadAllText(path).Replace("\r","").Trim();
        var module=Path.Combine(Server,@"server\IRLMMO.Api\Startup\ClientVersions.cs");
        var program=Path.Combine(Server,@"server\IRLMMO.Api\Program.cs");
        var compose=Path.Combine(Server,@"deploy\docker-compose.yml");
        return File.Exists(module)&&File.Exists(program)&&File.Exists(compose)
            && Source(module)==Source(Path.Combine(AppContext.BaseDirectory,"ClientVersions.cs"))
            && Source(program).Contains("app.UseClientVersions();")
            && Source(compose).Contains("../../IRLMMO.DesktopReleases:/srv/irlmmo-desktop:ro");
    }
    void RefreshFeed()
    {
        TestDownload.IsEnabled=false;
        current=null;
        RefreshTarget();
        stage=null;
        Live.Text="None published";
        Location.Text=parent;
        Log.Visibility=Visibility.Collapsed;
        Pin.IsEnabled=!File.Exists(Key);
        Browse.IsEnabled=false;
        Fill(null);
        try
        {
            Patch.Text=Installed()?"086 source and mount found. Check deployment separately.":"Use Check setup before the first installation.";
            if(Pin.IsEnabled)
            {
                KeyState.Text="No key installed.";
                Invalidate("Open Server setup to choose a trusted public key.");
                return;
            }
            KeyState.Text="Pinned SHA-256   "+ReadPublic(File.ReadAllBytes(Key));
            if(File.Exists(Active))
            {
                current=Publishing.Inspect(Active,Key);
                Live.Text=current.Release.Version;
                TestDownload.IsEnabled=true;
            }
            Browse.IsEnabled=true;
            Fill(current);
            Invalidate(current==null?"Choose the signed Feed folder for your first Windows release.":"Change levels here or browse for a new release.");
        }
        catch(Exception e){Live.Text="Check setup";Invalidate(e.Message,true);}
    }
    void UpdateHint()
    {
        UpdateRequirements();
        if(selected==null)return;
        string description="";
        if(Version.TryParse(WinMin.Text,out var min) && Version.TryParse(WinRec.Text,out var recommended) &&
            min<=recommended && recommended<=Version.Parse(selected.Release.Version))
            description=min==recommended ? $"Required below {min}" : $"Optional from {min} to below {recommended}";
        SignedMin.Text="Windows floor   "+selected.Release.Minimum+(description==""?"":"    /    "+description);
    }
    void Fill(Snapshot? item)
    {
        selected=item;
        loading=true;
        var prior=current?.Levels;
        var data=item?.Release;
        var min=prior?.WindowsMinimum;
        if(data!=null && (min==null || Version.Parse(min)<Version.Parse(data.Minimum)))min=data.Minimum;
        WinMin.Text=min??"";
        WinRec.Text=stage==null?prior?.WindowsRecommended??"":data!.Version;
        AndMin.Text=prior?.AndroidMinimum?.ToString()??"";
        AndRec.Text=prior?.AndroidRecommended?.ToString()??"";
        Play.Text=prior?.AndroidPublished?.ToString()??"";
        SignedMin.Text=data==null?"A signed Windows release is needed first.":"Lowest allowed Windows version   "+data.Minimum;
        Offered.Text=data?.Version??"—";
        ReleaseTitle.Text=data==null?"First Windows release":(stage==null?"Published  ·  ":"Selected  ·  ")+data.Version;
        Info.Text=data==null?"Choose the folder containing manifest.json.":$"{Size(data)}   ·   Windows x64   ·   Signature verified";
        SourceLine.Text=stage??Root;
        SourceLine.ToolTip=SourceLine.Text;
        Saved.Text=prior==null?"No settings have been published.":"Saved minimum / recommended     "+Summary(prior);
        WinMin.IsEnabled=WinRec.IsEnabled=AndMin.IsEnabled=AndRec.IsEnabled=Play.IsEnabled=
            Optional.IsEnabled=Required.IsEnabled=Validate.IsEnabled=item!=null;
        Publish.Content=stage==null && current!=null?"Apply levels…":"Publish…";
        UpdateHint();
        loading=false;
    }

    internal void Choose(string folder)
    {
        if(!File.Exists(Path.Combine(folder,"manifest.json")) && Directory.Exists(Path.Combine(folder,"Feed")))
            folder=Path.Combine(folder,"Feed");
        var next=Publishing.Inspect(Path.Combine(folder,"manifest.json"),Key,false);
        stage=folder;
        Fill(next);
        Invalidate("Review the proposed levels, then validate the files.");
    }
    void BrowseClick(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFolderDialog{Title="Choose Feed or its Windows release folder",InitialDirectory=parent};
        if(dlg.ShowDialog(this)!=true)return;
        try {Choose(dlg.FolderName);}
        catch(Exception ex){RefreshFeed();Invalidate("Could not select that release. "+ex.Message,true);}
    }
    internal Task TestDownloadAsync(Func<bool,System.Net.Http.HttpMessageHandler>? fixture=null)=>Run("Checking published files, local API and public download.",async ()=>{
        var active=await Task.Run(()=>Publishing.Inspect(Active,Key));
        if(active!=current)throw new InvalidDataException("Feed changed. Refresh before testing.");
        var archive=Path.Combine(Root,"releases",active.Release.Sha256+".zip");
        if(!File.Exists(archive)||new FileInfo(archive).Length!=active.Release.Bytes)
            throw new InvalidDataException("Active ZIP missing or wrong size. Select the signed Feed, validate and publish again.");
        using var local=new System.Net.Http.HttpClient(fixture?.Invoke(false)??new System.Net.Http.HttpClientHandler{
            UseCookies=false,UseProxy=false,AllowAutoRedirect=false});
        using var remote=new System.Net.Http.HttpClient(fixture?.Invoke(true)??new System.Net.Http.HttpClientHandler{
            UseCookies=false,AllowAutoRedirect=false});
        var results=await Task.WhenAll(DeliveryCheck.Test(local,DeliveryCheck.Local,active),
            DeliveryCheck.Test(remote,DeliveryCheck.Public,active));
        var (api,web)=(results[0],results[1]);
        var summary=$"Windows {active.Release.Version}   Local {api}   Public {web}. ";
        if(api=="OK"&&web=="OK")Tell(summary+"Both endpoints returned the published manifest and ZIP header.");
        else Tell(summary+(api.Contains("version route missing")?
            (Installed()?"Deploy the API with 086.":"Use Server setup, install 086, then deploy the API."):
            api.StartsWith("ZIP HTTP 404")?"Check the Docker releases mount and file permissions.":
            api=="OK"?"Check public routing to the API.":"Check the API on port 5080 and the active feed."),true);
    });
    async void TestDownloadClick(object sender,RoutedEventArgs e)=>await TestDownloadAsync();

    void ResetClick(object sender,RoutedEventArgs e)=>RefreshFeed();
    void OfferClick(object sender,RoutedEventArgs e)
    {
        WinMin.Text=Version.Parse(current?.Levels.WindowsMinimum??"0.0.0")>Version.Parse(selected!.Release.Minimum)?
            current!.Levels.WindowsMinimum:selected.Release.Minimum;
        WinRec.Text=selected.Release.Version;
    }
    void RequireClick(object sender,RoutedEventArgs e)=>WinMin.Text=WinRec.Text=selected!.Release.Version;
    (string[] Args,string Available) Inputs(bool dry)
    {
        string Value(TextBox field,string? saved)
        {
            string text=field.Text.Trim();
            if(text=="-" || (text.Length==0 && saved!=null))
                throw new InvalidDataException("Enter a valid level. Use Refresh to restore the published values.");
            return text.Length==0?"-":text;
        }
        var l=current?.Levels;
        string min=Value(AndMin,l?.AndroidMinimum?.ToString()),rec=Value(AndRec,l?.AndroidRecommended?.ToString());
        string play=Value(Play,l?.AndroidPublished?.ToString());
        if(play=="-"&&(min!=(l?.AndroidMinimum?.ToString()??"-")||rec!=(l?.AndroidRecommended?.ToString()??"-")))
            throw new InvalidDataException("Enter the Android build available in Google Play before changing Android levels.");
        return ([Root,stage??"-",Key,Value(WinMin,""),Value(WinRec,""),min,rec,dry?"check":"publish"],play);
    }
    internal Task VerifyAsync()=>Run("Checking signature, file sizes and SHA-256…",async ()=>{
        verified=null;
        Publish.IsEnabled=false;
        var input=Inputs(true);
        var result=await Task.Run(()=>Publishing.Run(input.Args,null,input.Available));
        if(result.Current!=current || result.Next.Id!=selected?.Id)
            throw new InvalidDataException("The files changed. Refresh and select the release again.");
        verified=result;
        bool changed=stage!=null || result.Current?.Levels!=result.Next.Levels;
        Publish.IsEnabled=changed;
        Tell(changed?"Files and settings verified. Review the changes before confirming.":"Files verified. No version changes to apply.");
    });
    async void ValidateClick(object sender,RoutedEventArgs e)=>await VerifyAsync();

    internal Task ApplyAsync(Func<string,bool> confirm)
    {
        if(verified==null || !Publish.IsEnabled)return Task.CompletedTask;
        var proposal=verified;
        bool levelsOnly=stage==null;
        string description=(levelsOnly?"Apply version settings to the current release?":$"Publish Windows {proposal.Next.Release.Version}  ·  {Size(proposal.Next.Release)}")+"\n\nMinimum / recommended\n"+
            (current!=null?"Current\n"+Summary(current.Levels)+"\n\n":"First release\n\n")+
            "Proposed\n"+Summary(proposal.Next.Levels)+ContentImpact(proposal.Next.Levels)+"\n\nClients below a minimum will be blocked. Confirm the Play build is available if Android levels change.\n\n"+Root+"\n\nApply these changes?";
        if(!confirm(description))return Task.CompletedTask;
        return Run("Rechecking and publishing…",async ()=>{
            var input=Inputs(false);
            if(!await CheckPackages())return;
            Tell("Rechecking and publishing.");
            await Task.Run(()=>Publishing.Run(input.Args,proposal,input.Available));
            RefreshFeed();
            if(current?.Release==proposal.Next.Release && current.Levels==proposal.Next.Levels)
                Tell(levelsOnly?"Version settings saved. Existing sessions stay connected.":"Saved locally. Use Test download to check delivery before requiring the new release.");
            else Invalidate("Published, but feed readback differs. Refresh before changing anything.",true);
        });
    }
    async void PublishClick(object sender,RoutedEventArgs e)=>await ApplyAsync(body=>Confirm("Confirm server changes",body));

    void LocateClick(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFolderDialog{Title="Select the parent folder of IRLMMO.GameServer",InitialDirectory=parent};
        if(dlg.ShowDialog(this)!=true)return;
        try
        {
            var dir=dlg.FolderName;
            if(!Directory.Exists(Path.Combine(dir,"IRLMMO.GameServer")))throw new IOException("Choose the folder that contains IRLMMO.GameServer.");
            Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
            File.WriteAllText(Settings,dir);
            parent=dir;
            ResetAudit();
            RefreshFeed();
            notice="Review the new server folder before publishing.";
        }
        catch(Exception ex){Tell(ex.Message,true);}
    }
    void PinClick(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFileDialog{Title="Select the trusted windows-public.pem",Filter="Public key (*.pem)|*.pem"};
        if(dlg.ShowDialog(this)!=true)return;
        try
        {
            PinKey(dlg.FileName,hash=>Confirm("Trust this signing key?",
                $"Compare this SHA-256 with the signing PC.\n\n{hash}\n\nDo the fingerprints match? This key cannot be replaced here."));
            RefreshFeed();
        }
        catch(Exception ex){Tell(ex.Message,true);}
    }
    internal Task InstallerAsync(bool install)=>Run(install?"Installing source and running server tests…":"Checking server source…",async ()=>{
        var script=Path.Combine(AppContext.BaseDirectory,"Install-ClientVersions.ps1");
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            WorkingDirectory=AppContext.BaseDirectory
        };
        foreach(var arg in new[]{"-NoProfile","-NonInteractive","-ExecutionPolicy","Bypass","-File",script,"-ServerRoot",Server,install?"-Test":"-CheckOnly"})
            info.ArgumentList.Add(arg);
        Log.Visibility=Visibility.Visible;
        Log.Text="Running "+Path.GetFileName(script)+"…";
        using var p=Process.Start(info)??throw new IOException("Windows PowerShell could not start.");
        var output=p.StandardOutput.ReadToEndAsync();
        var errors=p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        Log.Text=(await output+"\n"+await errors).Trim();
        Log.ScrollToEnd();
        if(p.ExitCode!=0)throw new IOException("Setup failed. Review the output above before deploying.");
        Patch.Text=Installed()?"086 source and mount found. Check deployment separately.":"Patch fits. Ready to install.";
        Tell(install?"Tests and API build passed. Deploy the API separately.":"Setup check passed. No files changed.");
    });
    async void CheckClick(object sender,RoutedEventArgs e)=>await InstallerAsync(false);
    async void InstallClick(object sender,RoutedEventArgs e)
    {
        if(Confirm("Install server source?", "Update API source and Docker configuration in "+Server+
            " and run tests? Changes remain on disk if tests fail. No services will restart."))
            await InstallerAsync(true);
    }
    void ContinueClick(object sender,RoutedEventArgs e)=>Tabs.SelectedIndex=0;
    void TabChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!ready || e.Source!=Tabs)return;
        Actions.Visibility=Tabs.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;
        if(Tabs.SelectedIndex==0){RefreshTarget();UpdateHint();Tell(notice,problem);return;}
        if(Tabs.SelectedIndex==3)
        {
            if(e.RemovedItems.Contains(Security)&&android!=null&&AndroidApply.IsEnabled)
                Tell("Content selection retained. Publishing will scan again.");
            else RefreshAndroid();
            return;
        }
        if(Tabs.SelectedItem==Security){Tell("Every publication requires a fresh scan, even after a manual check.");return;}
        if(Tabs.SelectedIndex==2){Tell("One-time setup only. Publishing later needs no service restart.");return;}
        try
        {
            var dir=Path.Combine(Root,"history");
            var rows=new List<object>();
            if(Directory.Exists(dir))
            foreach(var path in Directory.EnumerateFiles(dir,"*.json").OrderDescending().Take(200))
            {
                var name=Path.GetFileNameWithoutExtension(path);
                string date=DateTime.TryParseExact(name,"yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal,out var dt)?dt.ToString("yyyy-MM-dd HH:mm:ss"):name;
                try
                {
                    var entry=Publishing.Inspect(path,Key);
                    var l=entry.Levels;
                    rows.Add(new {Date=date,Version=entry.Release.Version,Size=Size(entry.Release),
                        Windows=l.WindowsMinimum+" / "+l.WindowsRecommended,Android=Pair(l.AndroidMinimum,l.AndroidRecommended),Play=l.AndroidPublished});
                }
                catch(Exception){rows.Add(new {Date=date,Version="Unreadable"});}
            }
            History.ItemsSource=rows;
            Tell(rows.Count==0?"No previous settings yet. The first change creates a history entry.":"Showing up to 200 prior settings, newest first.");
        }
        catch(Exception ex){History.ItemsSource=null;Tell(ex.Message,true);}
    }
}
