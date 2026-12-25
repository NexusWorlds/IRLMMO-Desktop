using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class SharedUi
{
    // Only the NPC amount bindings are decorated. Spoken labels keep both currencies.
    private static readonly Regex tenderLabel=new(@"(?<=\d) (Frostlight Tokens|Tokens|Gold)\b",
        RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
    private void MoneyLabel(TextBlock label,string binding,string text,double width)
    {
        if(!binding.StartsWith("npc.price.",StringComparison.Ordinal) &&
            binding is not ("npc.balance" or "npc.unit" or "npc.remaining" or "npc.total"))return;
        var matches=tenderLabel.Matches(text);
        if(matches.Count==0)return;
        var coin=catalog.Graphic("WorldHud.editor.json","hud_currency_gold");
        if(coin==null)return;
        AutomationProperties.SetName(label,text);
        label.TextWrapping=TextWrapping.NoWrap;
        label.TextTrimming=TextTrimming.None;
        label.Inlines.Clear();
        int from=0;
        foreach(Match part in matches)
        {
            label.Inlines.Add(new Run(text[from..part.Index]+"\u00a0"));
            double side=Math.Round(label.FontSize*1.18);
            bool gold=part.Groups[1].Value.Equals("Gold",StringComparison.OrdinalIgnoreCase);
            FrameworkElement icon=gold
                ?new Image{Source=coin,Width=side,Height=side,Stretch=Stretch.Uniform}
                :MainWindow.TokenIcon(side);
            icon.IsHitTestVisible=false;
            AutomationProperties.SetName(icon,gold?"Gold":"Frostlight Tokens");
            label.Inlines.Add(new InlineUIContainer(icon){BaselineAlignment=BaselineAlignment.Center});
            from=part.Index+part.Length;
        }
        if(from<text.Length)label.Inlines.Add(new Run(text[from..]));
        label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        if(label.DesiredSize.Width>width)
            label.FontSize=Math.Max(9,Math.Floor(label.FontSize*(width-6-matches.Count*17)/Math.Max(1,label.DesiredSize.Width-6-matches.Count*17)));
    }
}
