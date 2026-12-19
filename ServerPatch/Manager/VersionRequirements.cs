using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ReleaseManager;

public partial class MainWindow
{
    AndroidCatalog? publishedContent;
    bool unreadableContent;

    void RefreshTarget()
    {
        publishedContent=null;
        unreadableContent=false;
        try { publishedContent=AndroidPublishing.Current(Root); }
        catch(Exception e) when(e is not OutOfMemoryException)
        {
            // An unreadable pack catalog must not block unrelated Windows releases.
            unreadableContent=true;
        }
    }

    static int? Code(string raw)=>int.TryParse(raw.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out var n)
        &&n>0&&n.ToString(CultureInfo.InvariantCulture)==raw.Trim()?n:null;

    static string SavedAndroid(Levels? saved)=>"Saved Android minimum / recommended   "+
        Pair(saved?.AndroidMinimum,saved?.AndroidRecommended)+"    •    Google Play   "+
        (saved?.AndroidPublished?.ToString()??"unconfirmed");

    void UpdateRequirements()
    {
        var saved=current?.Levels;
        bool windows=stage!=null||WinMin.Text!=(saved?.WindowsMinimum??"")||WinRec.Text!=(saved?.WindowsRecommended??"");
        bool mobile=AndMin.Text!=(saved?.AndroidMinimum?.ToString()??"")||
            AndRec.Text!=(saved?.AndroidRecommended?.ToString()??"")||Play.Text!=(saved?.AndroidPublished?.ToString()??"");
        DraftState.Text=windows&&mobile?"Pending Windows and Android":windows?"Pending Windows":mobile?"Pending Android":"";
        var available=Code(Play.Text);
        var minimum=Code(AndMin.Text);
        var target=publishedContent?.Build;
        bool ready=selected!=null;
        // The parent tab is disabled during readback, so use the inputs directly.
        bool canSet=ready&&available.HasValue;
        AndRequired.IsEnabled=canSet;
        AndOptional.IsEnabled=canSet && !(saved?.AndroidMinimum>available);
        AndroidHint.Text=available==null?"Android    Enter a version code confirmed in Play Console to set app requirements.":
            minimum>available||Code(AndRec.Text)>available?"Android    Levels cannot exceed the available Google Play build.":
            minimum>Code(AndRec.Text)?"Android    The minimum cannot exceed the recommended build.":
            "Android    "+(minimum==null?"No local minimum set":$"Required below {minimum}")+
            (Code(AndRec.Text) is int rec?$"    /    Recommended {rec}":"");
        UseTarget.Visibility=target.HasValue?Visibility.Visible:Visibility.Collapsed;
        UseTarget.Content=$"Confirm {target} on Play";
        UseTarget.IsEnabled=ready&&target!=available&&!(available>target)&&!(saved?.AndroidPublished>target);
        bool blocked=target<minimum;
        PackTarget.Text=unreadableContent?"Android content could not be verified":target==null?
            "No Android content published":$"Android content for build {target} only    •    "+
            (publishedContent!.Changed.Length==0?"Bundled assets":$"Revision {publishedContent.Revision}");
        PackNote.Foreground=blocked||unreadableContent?Brushes.Maroon:Brushes.DarkSlateGray;
        PackNote.Text=unreadableContent?"Check the Game content tab and trusted public key.":
            target==null?"Publishing game packs leaves the app requirements unchanged.":
            blocked?$"The proposed minimum blocks build {target} from signing in to receive this content.":
            available>target?$"Build {available} cannot use these packs. Publish content for that build separately.":
            available==target?"Publishing packs leaves the app requirements unchanged.":
            "Confirm this build only if it is available to your players on Google Play.";
    }

    internal void ConfirmTarget(Func<string,bool> confirm)
    {
        if(!UseTarget.IsEnabled||publishedContent is not {} active)return;
        if(!confirm($"Have you verified that Android build {active.Build} is available to your players in Google Play Console?\n\nA content upload or a local installation alone cannot confirm this. Only the available build field will change."))return;
        Play.Text=active.Build.ToString(CultureInfo.InvariantCulture);
    }
    void ConfirmTargetClick(object sender,RoutedEventArgs e)=>ConfirmTarget(body=>Confirm("Confirm Google Play availability",body));
    void RecommendAndroid(object sender,RoutedEventArgs e)
    {
        if(!AndOptional.IsEnabled)return;
        AndMin.Text=current?.Levels.AndroidMinimum?.ToString()??"";
        AndRec.Text=Play.Text.Trim();
    }
    void RequireAndroid(object sender,RoutedEventArgs e)
    {
        if(AndRequired.IsEnabled)AndMin.Text=AndRec.Text=Play.Text.Trim();
    }
    void ViewRequirements(object sender,RoutedEventArgs e)=>Tabs.SelectedIndex=0;

    string ContentImpact(Levels proposed)
    {
        RefreshTarget();
        return publishedContent is {} pack && proposed.AndroidMinimum>pack.Build?
            $"\n\nBuild {pack.Build} will be blocked from receiving its published Android content.":"";
    }
}
