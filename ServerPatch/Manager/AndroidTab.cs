using System.Net.Http;
using System.Windows;
using Microsoft.Win32;

namespace ReleaseManager;

public partial class MainWindow
{
    ContentReview? android;
    string Details(ContentReview review)=>review.Summary+(review.Catalog is {} c?Compatibility(c):"");
    string Compatibility(AndroidCatalog catalog)
    {
        var levels=current?.Levels;
        if(levels?.AndroidMinimum>catalog.Build)
            return "\nThe saved Android minimum blocks this build before the content check.";
        if(levels?.AndroidPublished!=catalog.Build)
            return $"\nThe recorded Play build is {levels?.AndroidPublished?.ToString()??"unconfirmed"}. Only Android build {catalog.Build} receives the mobile offer.";
        return "";
    }
    internal void RefreshAndroid()
    {
        AndroidSaved.Text=SavedAndroid(current?.Levels)+"\nPublishing content leaves these levels unchanged.";
        android=null;
        AndroidStage.Text="No pending release.";
        AndroidLive.Text="No Android content published.";
        AndroidApply.IsEnabled=AndroidChoose.IsEnabled=AndroidTest.IsEnabled=false;
        var key=AndroidPublishing.Key(Root);
        AndroidPin.IsEnabled=!File.Exists(key);
        KeyInfo.IsExpanded=AndroidPin.IsEnabled;
        AndroidKey.Text="Select android-content-public.pem from the trusted build PC once.";
        try
        {
            var desktop=AndroidPublishing.Desktop(Root);
            if(!AndroidPin.IsEnabled)AndroidKey.Text="SHA-256   "+ReadPublic(File.ReadAllBytes(key));
            var active=AndroidPublishing.Current(Root);
            AndroidLive.Text=(AndroidPublishing.Describe(desktop)??"Windows uses bundled content.")+"\n"+
                (active?.Summary??"Android uses bundled content.");
            AndroidTest.IsEnabled=active!=null||desktop!=null;
            AndroidChoose.IsEnabled=!AndroidPin.IsEnabled||File.Exists(Active);
            Tell("Content is matched to each app build. Current clients check for updates at login.");
        }
        catch(Exception ex){Tell(ex.Message,true);}
    }
    internal void TrustAndroid(string file,Func<string,bool> confirm)
    {
        var bytes=File.ReadAllBytes(file);
        var fp=ReadPublic(bytes);
        if(File.Exists(Key)&&fp==ReadPublic(File.ReadAllBytes(Key)))throw new InvalidDataException("Use the separate Android content key.");
        if(!confirm(fp))return;
        Directory.CreateDirectory(Root);
        using(var output=new FileStream(AndroidPublishing.Key(Root),FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(bytes);
        RefreshAndroid();
    }
    void AndroidPinClick(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFileDialog{Title="Choose android-content-public.pem",Filter="Public key (*.pem)|*.pem"};
        if(dlg.ShowDialog(this)!=true)return;
        try {TrustAndroid(dlg.FileName,fp=>Confirm("Trust this Android key?",
            "Compare SHA-256 with Public-key-fingerprint.txt on your build PC.\n\n"+fp+"\n\nDo they match?"));}
        catch(Exception ex){Tell(ex.Message,true);}
    }
    internal Task ReviewAndroid(string path)=>Run("Checking signatures and all transfer pieces.",async ()=>{
        android=null;
        AndroidApply.IsEnabled=false;
        AndroidStage.Text="No validated transfer.";
        android=await Task.Run(()=>AndroidPublishing.Inspect(Root,path));
        AndroidStage.Text=Details(android);
        AndroidApply.IsEnabled=true;
        Tell("Verified "+Path.GetFileName(path)+". Review the changes above.");
    });
    async void AndroidChooseClick(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFileDialog{Title="Choose signed game content",Filter="Content transfer (*.zip)|*.zip"};
        if(dlg.ShowDialog(this)==true)await ReviewAndroid(dlg.FileName);
    }
    internal Task PublishAndroid(Func<string,bool> confirm)=>Run("Publishing game content.",async ()=>{
        var next=android??throw new InvalidOperationException("Choose a content ZIP first.");
        if(!confirm(Details(next)+"\n\nPublish for the listed builds? App version requirements will stay the same."))
        {Tell("Publication cancelled.");return;}
        if(!await CheckPackages())return;
        Tell("Rechecking and publishing game content.");
        AndroidApply.IsEnabled=false;
        await Task.Run(()=>AndroidPublishing.Inspect(Root,next.Source,next));
        if(next.Windows!=null)
        {
            current=Publishing.Inspect(Active,Key);
            if(stage==null)selected=current;
            Invalidate("Content changed. Validate pending app or version changes again.");
        }
        RefreshAndroid();
        Tell("Content published. Use Test download to check delivery.");
    });
    async void AndroidApplyClick(object sender,RoutedEventArgs e)=>
        await PublishAndroid(body=>Confirm("Publish game content?",body));
    async void AndroidTestClick(object sender,RoutedEventArgs e)=>await Run("Checking the active catalog and transfer URLs.",async ()=>{
        var active=AndroidPublishing.Current(Root);
        var desktop=AndroidPublishing.Desktop(Root);
        var results=new List<string>();
        bool failed=false;
        using var local=new HttpClient(new HttpClientHandler{UseCookies=false,UseProxy=false,AllowAutoRedirect=false});
        using var web=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false});
        async Task Probe(string name,string file,IRLMMO.Content.PackFile[] files,bool windows)
        {
            var bytes=File.ReadAllBytes(file);
            var pair=await Task.WhenAll(AndroidPublishing.Test(local,DeliveryCheck.Local,bytes,files,windows),
                AndroidPublishing.Test(web,DeliveryCheck.Public,bytes,files,windows));
            failed|=pair.Any(x=>x!="OK");
            results.Add($"{name}   Local {pair[0]}   Public {pair[1]}");
        }
        if(desktop!=null)await Probe("Windows",Active,desktop.Files,true);
        if(active!=null)await Probe("Android",AndroidPublishing.Active(Root),active.Changed,false);
        Tell(string.Join("     /     ",results),failed);
    });
}
