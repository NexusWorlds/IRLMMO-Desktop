using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    Button? mailIndicator;
    TextBlock? mailCount;
    string mailNotice="";
    bool mailLoading;
    long nextMailPoll, mailRevision;

    static (string Badge,string Notice) MailStatus(JsonNode folder)
    {
        int count=folder.Int("unreadCount");
        bool waiting=folder.Rows("messages").Any(m=>m.Bool("hasUnclaimedValue")||
            m.Long("unclaimedGold")>0||m.Int("unclaimedItemLines")>0);
        string badge=count>99?"99+":count>0?count.ToString():waiting?"!":"";
        string notice=waiting?"You have mail with items or Gold waiting. Visit the mailbox inside your Home to collect it.":
            count>0?$"You have {count} unread mail message{(count==1?"":"s")}. Visit the mailbox inside your Home.":"";
        return (badge,notice);
    }

    void BuildMailIndicator()
    {
        // WorldHudPanelFactory creates the entire badge inside the editor's hud_mail slot.
        var design=catalog.Node("WorldHud.editor.json","hud_mail")!;
        var circle=new Grid();
        circle.Children.Add(new Border {
            Background=WebsiteTheme.Fill(Color.FromArgb(238,20,28,23)),
            BorderBrush=new SolidColorBrush(Color.FromRgb(210,175,87)),BorderThickness=new Thickness(2),
            CornerRadius=new CornerRadius(100),
            Child=new Image{Source=catalog.Graphic("WorldHud.editor.json","hud_mail_envelope"),Stretch=Stretch.Uniform,Margin=new Thickness(4,12,6,6)}
        });
        mailCount=new TextBlock {FontSize=10,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(34,24,12)),
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        circle.Children.Add(new Border {Width=20,Height=16,CornerRadius=new CornerRadius(8),
            Background=WebsiteTheme.Fill(Color.FromRgb(239,187,66)),BorderBrush=new SolidColorBrush(Color.FromRgb(84,57,22)),
            BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right,
            Child=mailCount});
        mailIndicator=new Button{Content=circle,Template=SharedUi.RowTemplate(),Cursor=System.Windows.Input.Cursors.Hand,
            Tag=design.Str("binding"),Visibility=Visibility.Collapsed,MinHeight=0,Padding=new Thickness(0)};
        mailIndicator.Click+=(_,_)=>{if(mailNotice!="")ShowInteractionNotice(mailNotice);};
        UiAudit.Mark(mailIndicator,"WorldHud.editor.json",design,"control");
        hudElements[mailIndicator]="hud_mail";hud!.Children.Add(mailIndicator);
        nextMailPoll=Environment.TickCount64+1100;
    }

    void ResetMailIndicator()
    {
        mailRevision++;mailLoading=false;mailNotice="";mailIndicator=null;mailCount=null;
    }

    void ApplyInbox(JsonNode folder)
    {
        if(mailIndicator==null||mailCount==null)return;
        mailRevision++;
        var (badge,notice)=MailStatus(folder);
        mailCount.FontSize=badge.Length>2?9:10;
        mailCount.Text=badge;mailNotice=notice;
        AutomationProperties.SetName(mailIndicator,"Home mailbox "+badge+" "+notice);
        mailIndicator.ToolTip=notice;
        bool changed=(mailIndicator.Visibility==Visibility.Visible)!=(badge!=""&&indoor==null);
        if(changed)LayoutHud();
    }

    async Task RefreshMailIndicator()
    {
        if(preview||worldLifetime==null||mailIndicator==null||mailLoading||Environment.TickCount64<nextMailPoll)return;
        var generation=worldGeneration;var revision=mailRevision;
        mailLoading=true;nextMailPoll=Environment.TickCount64+30000;
        try{
            var data=await api!.GetAsync(MailApi+"/messages?folder=inbox&limit=50",worldLifetime.Token);
            if(generation==worldGeneration&&revision==mailRevision)ApplyInbox(MailData(data));
        }
        catch(OperationCanceledException){}
        catch(Exception){ /* Retain the last confirmed inbox status on network failure. */ }
        finally{if(generation==worldGeneration)mailLoading=false;}
    }
}
