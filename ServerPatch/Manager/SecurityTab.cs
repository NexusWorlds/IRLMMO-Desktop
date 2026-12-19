using System.Windows;
using System.Windows.Media;

namespace ReleaseManager;

public partial class MainWindow
{
    void ResetAudit()
    {
        AuditPath.Text=Server;
        AuditTime.Text="";
        AuditBadge.Text="Server packages are scanned before every publication.";
        AuditBadge.Foreground=AuditTitle.Foreground=Brushes.DarkSlateGray;
        AuditTitle.Text="No scan this session";
        AuditDetails.Text="Choose Scan now to check the selected server before preparing a release.";
    }

    async Task<bool> CheckPackages()
    {
        string folder=Server;
        Tell("Checking direct and indirect server packages with NuGet...");
        AuditBadge.Foreground=AuditTitle.Foreground=Brushes.DarkSlateGray;
        AuditBadge.Text=AuditTitle.Text="Scanning server packages...";
        AuditTime.Text="";
        AuditDetails.Text="Restoring packages and checking current vulnerability data.";
        AuditResult result;
        try {result=await Task.Run(()=>scan(folder));}
        catch(Exception)
        {
            result=AuditResult.Incomplete("Unable to complete the scan. Check the server folder, .NET SDK and temporary folder permissions.");
        }
        var now=DateTime.Now;
        AuditTime.Text=now.ToString("g");
        AuditTitle.Text=result.Summary;
        AuditDetails.Text=result.Details;
        AuditDetails.ScrollToHome();
        AuditBadge.Foreground=AuditTitle.Foreground=result.Passed?Brushes.Teal:Brushes.Firebrick;
        AuditBadge.Text=$"Last server scan   {now:t}   /   {result.Summary}   /   See Security";
        Tell(result.Passed?"Scan passed. Publishing always checks again.":
            $"{result.Summary}. No release changes made. Open Security for details.",!result.Passed);
        return result.Passed;
    }

    internal Task ScanNowAsync()=>Run("Checking server packages.",async ()=>{await CheckPackages();});
    async void ScanClick(object sender,RoutedEventArgs e)=>await ScanNowAsync();
}
