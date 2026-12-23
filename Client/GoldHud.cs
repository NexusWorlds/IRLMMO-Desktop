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
    internal static string BalanceText(string gold,long? tokens)=>tokens is >=0?$"\u2744 {tokens:N0}  \u00b7  {gold}":gold;
    private void ApplyGold(long balance){
        goldRevision++;
        if(goldBalanceText==null)return;
        goldBalanceText.Text=BalanceText(balance.ToString("N0",CultureInfo.CurrentCulture),frostlightBalance);
        goldBalanceText.ToolTip=balance.ToString("N0")+" Gold";
    }
    private TextBlock? goldBalanceText;private bool goldLoading;private DateTime nextGoldRefresh;
    internal static long? GoldBalance(JsonNode? response)=>long.TryParse(response.Str("goldBalance"),NumberStyles.Integer,CultureInfo.InvariantCulture,out long value)&&value>=0?value:null;
    private void BuildGoldHud(){
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        goldBalanceText=new TextBlock{Text=preview?"1,240":"—",FontSize=14,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(255,226,135)),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
        row.Children.Add(goldBalanceText);row.Children.Add(new Image{Source=catalog.Graphic("WorldHud.editor.json","hud_currency_gold"),Width=20,Height=20});
        var card=new Border{Child=new Viewbox{Child=row,StretchDirection=StretchDirection.DownOnly},CornerRadius=new CornerRadius(13),BorderBrush=new SolidColorBrush(Color.FromRgb(213,164,65)),BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromArgb(232,34,29,20)),Padding=new Thickness(5,2,5,2),IsHitTestVisible=false,ToolTip="Current Gold balance"};
        hudElements[card]="hud_gold";hud!.Children.Add(card);
    }
    private async Task RefreshGoldAsync(bool force=false){
        if(preview||worldLifetime==null||goldLoading||!force&&DateTime.UtcNow<nextGoldRefresh)return;
        var revision=goldRevision;goldLoading=true;nextGoldRefresh=DateTime.UtcNow.AddSeconds(12);int gen=worldGeneration;
        try{var data=await api!.GetAsync("/api/game/world/progression",worldLifetime.Token);if(gen==worldGeneration&&revision==goldRevision&&GoldBalance(data) is {} balance){frostlightBalance=long.TryParse(data.Str("frostlightTokens"),out var tokens)&&tokens>=0?tokens:null;ApplyGold(balance);}}
        catch(OperationCanceledException){}catch(Exception){/* Keep the last confirmed balance; never invent a zero. */}
        finally{if(gen==worldGeneration)goldLoading=false;}
    }
    private void ResetGoldHud(){frostlightBalance=null;goldBalanceText=null;goldLoading=false;nextGoldRefresh=DateTime.MinValue;}
}
