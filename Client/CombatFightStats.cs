using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

// Android BossVictoryPresentation button and BossFightStatsPresentation custom content.
internal sealed partial class CombatView
{
    internal Func<Guid,CancellationToken,Task<JsonNode>>? FetchStats;
    internal Task StatsRequest {get;private set;}=Task.CompletedTask;
    Canvas? statsPanel;
    CancellationTokenSource? statsLifetime;
    void AddStatsButton(StackPanel body,Guid id){
        var button=new Button{Tag="fight.stats",Template=SharedUi.RowTemplate(),Height=48,Margin=new Thickness(0,14,0,0),
            Content=new Border{Background=LootColor("#372927"),BorderBrush=LootColor("#8B6540"),BorderThickness=new(1),CornerRadius=new(10),
                Child=new TextBlock{Text="Fight Stats",FontWeight=FontWeights.Bold,Foreground=LootColor("#FFD775"),FontSize=14,
                    TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center}}};
        button.Click+=(_,_)=>{if(statsPanel==null)StatsRequest=LoadStats(id);};
        body.Children.Add(button);
    }

    void CloseStats(){
        statsLifetime?.Cancel();statsLifetime=null;
        if(statsPanel!=null)Children.Remove(statsPanel);
        statsPanel=null;
        if(victory!=null)victory.IsEnabled=true;
    }
    async Task LoadStats(Guid id){
        if(FetchStats==null||victory==null||statsPanel!=null)return;
        using var lifetime=new CancellationTokenSource();
        statsLifetime=lifetime;
        victory.IsEnabled=false;
        void Show(FrameworkElement body){
            if(statsPanel!=null)Children.Remove(statsPanel);
            statsPanel=OutcomePrompt("WorldPrompts.editor.json","ui1024","ui1022Body",body,CloseStats,stats:true);
            Panel.SetZIndex(statsPanel,151);
        }
        Show(StatsLine("Loading fight stats\u2026",15,"#FFFFFF"));
        FrameworkElement result;
        try{
            var report=await FetchStats(id,lifetime.Token);
            if(lifetime.IsCancellationRequested)return;
            result=StatsBody(report);
        }catch(Exception ex){
            var message=(ex as ApiException)?.Status switch{
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden=>"Your staff session does not have access to this report.",
                HttpStatusCode.NotFound=>"Fight stats are unavailable for this encounter.",
                _=>"Could not load fight stats. Close this window and tap Fight Stats to retry."
            };
            result=StatsLine(message,15,"#FFFFFF");
        }finally{if(statsLifetime==lifetime)statsLifetime=null;}
        if(!lifetime.IsCancellationRequested&&victory!=null)Show(result);
    }

    static TextBlock StatsLine(string text,double size,string color,bool bold=false)=>new TextBlock{
        Text=text,FontSize=size,Foreground=LootColor(color),TextWrapping=TextWrapping.Wrap,
        FontWeight=bold?FontWeights.Bold:FontWeights.Normal};
    static FrameworkElement StatsBody(JsonNode report){
        const string gold="#FFD775",muted="#D0C4B7",text="#F1EBE4";
        static double Positive(double n)=>double.IsFinite(n)&&n>0?n:0;
        static string Number(double n)=>Positive(n).ToString(n-Math.Truncate(n)<.005?"0":"0.0",CultureInfo.InvariantCulture);
        double seconds=Positive(report.Num("durationSeconds"));
        var body=new StackPanel{Margin=new Thickness(4)};
        body.Children.Add(StatsLine(report.Str("boss"),20,gold,true));
        body.Children.Add(StatsLine($"{Number(seconds)}s fight  •  Rates use full encounter time",13,muted));
        foreach(var (team,title) in new[]{("players","Party"),("enemies","Boss & Minions")}){
            var side=report.Rows("fighters").Where(f=>f.Str("team")==team).ToArray();
            if(side.Length==0)continue;
            var heading=StatsLine(title,16,gold,true);heading.Padding=new Thickness(0,14,0,3);body.Children.Add(heading);
            foreach(var f in side){
                var totals=f.At("totals");
                string N(string key)=>Number(totals.Num(key));
                string Rate(string key)=>Number(seconds>0?totals.Num(key)/seconds:0);
                var kind=f.Str("kind") switch{"character"=>"Player","party_assistant"=>"AI assistant","class_pet"=>"Pet",
                    _=>f.Str("name")==report.Str("boss")?"Boss":"Minion"};
                var owner=f.Str("ownerName").Trim();
                var card=new StackPanel();
                card.Children.Add(StatsLine(f.Str("name"),16,text,true));
                card.Children.Add(StatsLine(owner==""?kind:kind+" • "+owner,12,muted));
                var shield=report.Bool("shieldMetrics")?N("shieldGranted"):"—";
                card.Children.Add(StatsLine($"{Rate("damage")} DPS  •  {N("damage")} damage\n"+
                    $"{Rate("healing")} HPS  •  {N("healing")} healing\n"+
                    $"Shield granted {shield}  •  Shield absorbed {N("absorbed")}\n"+
                    $"Damage taken {N("damageTaken")}  •  Interrupts {totals.Int("interrupts")}\n"+
                    $"Biggest hit {N("biggestHit")}  •  Overhealing {N("overhealing")}\n"+
                    $"Damage absorbed by targets {N("damageAbsorbedByTargets")}",14,text));
                body.Children.Add(new Border{Background=LootColor("#2A2229"),BorderBrush=LootColor("#675142"),CornerRadius=new(10),
                    BorderThickness=new(1),Margin=new Thickness(0,5,0,0),Padding=new Thickness(12,8,12,9),Child=card});
            }
        }
        var scroll=ScrollBody(body);scroll.MaxHeight=H-220;return scroll;
    }
}
