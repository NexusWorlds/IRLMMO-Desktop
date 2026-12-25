using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json.Nodes;
namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private long goldRevision;
    private long? frostlightBalance;
    internal static string BalanceText(string gold,long? tokens)=>tokens is >=0?$"{tokens:N0}  \u00b7  {gold}":gold;
    internal static TextBlock TokenIcon(double size)=>new(){
        Text="\u2744",FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=size,
        Foreground=new SolidColorBrush(Color.FromRgb(182,232,255)),VerticalAlignment=VerticalAlignment.Center,
        TextAlignment=TextAlignment.Center,IsHitTestVisible=false
    };
    private Border? walletCard;
    private TextBlock? walletSnow;
    private void ApplyGold(long balance){
        goldRevision++;
        if(goldBalanceText==null || walletCard==null || walletSnow==null)return;
        var gold=balance.ToString("N0",CultureInfo.CurrentCulture);
        var tokens=frostlightBalance;
        walletSnow.Visibility=tokens is >=0?Visibility.Visible:Visibility.Collapsed;
        goldBalanceText.Text=BalanceText(gold,tokens);
        var name=tokens is >=0?$"{tokens:N0} Frostlight Tokens, {gold} Gold":$"{gold} Gold";
        goldBalanceText.ToolTip=name;
        System.Windows.Automation.AutomationProperties.SetName(walletCard,name);
        if(DesktopHudFrame(catalog,"hud_gold",root.ActualWidth,root.ActualHeight) is {} frame && !frame.IsEmpty){
            var bounds=WalletBounds(frame);
            walletCard.Width=bounds.Width;
            Canvas.SetLeft(walletCard,bounds.X);
        }
    }
    private Rect WalletBounds(Rect frame){
        // Same wrap-content sizing as WorldHudPanelFactory, keeping the authored right edge.
        if(walletCard?.Child is not StackPanel row || frame.Right<=0)return frame;
        row.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var width=Math.Min(frame.Right,Math.Ceiling(row.DesiredSize.Width)+20);
        return new Rect(frame.Right-width,frame.Top,width,frame.Height);
    }
    private TextBlock? goldBalanceText;private bool goldLoading;private DateTime nextGoldRefresh;
    internal static long? GoldBalance(JsonNode? response)=>long.TryParse(response.Str("goldBalance"),NumberStyles.Integer,CultureInfo.InvariantCulture,out long value)&&value>=0?value:null;
    private void BuildGoldHud(){
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        goldBalanceText=new TextBlock{Text=preview?"1,240":"—",FontSize=14,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(255,226,135)),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
        walletSnow=TokenIcon(18);
        walletSnow.Margin=new Thickness(0,0,5,0);
        walletSnow.Visibility=Visibility.Collapsed;
        row.Children.Add(walletSnow);
        row.Children.Add(goldBalanceText);row.Children.Add(new Image{Source=catalog.Graphic("WorldHud.editor.json","hud_currency_gold"),Width=20,Height=20});
        var card=new Border{Child=row,CornerRadius=new CornerRadius(13),BorderBrush=new SolidColorBrush(Color.FromRgb(213,164,65)),BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromArgb(232,34,29,20)),Padding=new Thickness(7,4,9,4),IsHitTestVisible=false,ToolTip="Current Gold balance"};
        walletCard=card;
        UiAudit.Mark(card,"WorldHud.editor.json",catalog.Node("WorldHud.editor.json","hud_gold")!,"control");
        hudElements[card]="hud_gold";hud!.Children.Add(card);
    }
    private async Task RefreshGoldAsync(bool force=false){
        if(preview||worldLifetime==null||goldLoading||!force&&DateTime.UtcNow<nextGoldRefresh)return;
        var revision=goldRevision;goldLoading=true;nextGoldRefresh=DateTime.UtcNow.AddSeconds(12);int gen=worldGeneration;
        try{var data=await api!.GetAsync("/api/game/world/progression",worldLifetime.Token);if(gen==worldGeneration&&revision==goldRevision&&GoldBalance(data) is {} balance){frostlightBalance=long.TryParse(data.Str("frostlightTokens"),out var tokens)&&tokens>=0?tokens:null;ApplyGold(balance);}}
        catch(OperationCanceledException){}catch(Exception){/* Keep the last confirmed balance; never invent a zero. */}
        finally{if(gen==worldGeneration)goldLoading=false;}
    }
    private void ResetGoldHud(){walletCard=null;walletSnow=null;frostlightBalance=null;goldBalanceText=null;goldLoading=false;nextGoldRefresh=DateTime.MinValue;}
}
