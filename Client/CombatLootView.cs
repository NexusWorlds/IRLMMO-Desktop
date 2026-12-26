using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    internal CombatLoot? Loot;
    internal Action<string,bool>? Answer;
    bool lastBlocked,victoryShown;
    Canvas? lootPanel,victory;
    internal bool VictoryOpen=>victory!=null;
    string offerKey="";
    TextBlock? timerLabel;
    internal bool CenteredRollTimer=>timerLabel is {Parent:Border box,TextAlignment:TextAlignment.Center} timer&&
        (timer.TranslatePoint(new Point(timer.ActualWidth/2,timer.ActualHeight/2),box)-new Point(box.ActualWidth/2,box.ActualHeight/2)).Length<=1;
    static SolidColorBrush LootColor(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
    static ScrollViewer ScrollBody(FrameworkElement content)=>new(){Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly};

    JsonNode RewardLayout(SharedUi ui,JsonNode source){
        var layout=source.DeepClone();
        var summary=layout.Rows("children").Single(n=>n.Str("id")=="summary");
        summary["align"]="Left";summary["ink"]="#EBF0ED";
        var text=lastBlocked?"Waiting for loot rolls…":CombatRewards.Summary(snapshot,owner);
        var label=SharedUi.Text(summary,text);
        var panel=ui.Box(layout,W,H)!.Value;
        var bounds=ui.Box(summary,panel.Width,panel.Height)!.Value;
        label.Padding=new Thickness(4,2,4,8);
        label.Measure(new Size(bounds.Width,double.PositiveInfinity));
        double limit=snapshot.At("outcome").Rows("dungeonLootRolls").Any()?240:bounds.Height+panel.Top;
        var height=Math.Clamp(Math.Ceiling(label.DesiredSize.Height),bounds.Height,Math.Max(bounds.Height,limit));
        layout["h"]=panel.Height+height-bounds.Height;summary["h"]=height;
        if(label.DesiredSize.Height>height)ui.Controls["summary"]=ScrollBody(label);
        else ui.Values["summary"]=text;
        if(lastBlocked)ui.Hidden.Add("return");
        else if(!victoryShown&&CombatRewards.Boss(snapshot) is {} boss){
            ui.Values["return"]="VIEW VICTORY";
            ui.Actions["return"]=()=>ShowVictory(boss);
        }else{ui.Values["return"]="RETURN TO WORLD";ui.Actions["return"]=finish;}
        return layout;
    }
    // SheetContent measures the Android custom cell and shifts the following rows by its growth.
    Canvas OutcomePrompt(string doc,string frame,string custom,FrameworkElement body,Action? rewards=null,bool stats=false){
        var layout=catalog.Node(doc,frame)!.DeepClone();
        var ui=new SharedUi(catalog,doc,"Phone",layout.Str("when"));
        ui.Hidden.Add("ui.message");
        if(rewards!=null){
            if(stats)ui.Values["ui.title"]="Fight Stats";
            else ui.Hidden.Add("ui.title");
            ui.Values["ui.positive"]=stats?"BACK TO VICTORY":"VIEW REWARDS";ui.Actions["ui.positive"]=rewards;
        }else ui.Values["ui.title"]="Group loot";
        var slot=layout.Rows("children").Single(n=>n.Str("id")==custom);
        slot["line"]=0;slot["fill"]="#00000000";
        var box=ui.Box(layout,W,H)!.Value;
        var cell=ui.Box(slot,box.Width,box.Height)!.Value;
        body.Measure(new Size(cell.Width,double.PositiveInfinity));
        double extra=Math.Max(0,Math.Ceiling(body.DesiredSize.Height)-cell.Height);
        slot["h"]=cell.Height+extra;layout["h"]=box.Height+extra;
        foreach(var child in layout.Rows("children").Where(n=>n.Num("y")>=cell.Bottom))child["y"]=child.Num("y")+extra;
        ui.Controls[custom]=body;
        box=ui.Box(layout,W,H)!.Value;
        var modal=new Canvas{Width=W,Height=H,Background=LootColor("#AE000000")};
        var sheet=ui.Build(layout,box.Width,box.Height);
        if(box.Height>H){
            sheet=ScrollBody(sheet);box.Y=0;box.Height=H;
        }
        SharedUi.Put(modal,sheet,box);
        Children.Add(modal);Panel.SetZIndex(modal,150);
        return modal;
    }
    TextBlock FormLabel(string value){
        const string doc="Windows.editor.json";
        var node=catalog.Node(doc,"ui332Body")!;
        var label=SharedUi.Text(node,value);label.Margin=default;
        UiAudit.Mark(label,doc,node,"role");return label;
    }
    void UpdateLootPanel(){
        var offer=Loot?.Visible;
        string status=Loot?.Submitting==true?"Submitting…":Loot?.Feedback??"";
        string key=offer==null?"":$"{offer.Id}/{offer.Score}/{status}";
        if(key!=offerKey){
            if(lootPanel!=null)Children.Remove(lootPanel);
            lootPanel=null;timerLabel=null;offerKey=key;
            if(offer!=null)lootPanel=OutcomePrompt("AdventurePrompts.editor.json","ui1254","ui1253Body",OfferView(offer,status));
        }
        if(offer!=null&&timerLabel!=null){
            int seconds=offer.Seconds(clock());
            timerLabel.Text=offer.Score>0?"—":seconds+"s";
            timerLabel.Foreground=LootColor(seconds<=3?"#FF9F6F":"#F8DC98");
            AutomationProperties.SetName(timerLabel,offer.Score>0?"Roll complete":seconds+" seconds to roll or pass");
        }
        if(!lastBlocked&&!victoryShown&&CombatRewards.Boss(snapshot) is {} boss)ShowVictory(boss);
    }
    FrameworkElement OfferView(CombatLoot.Offer offer,string status){
        var item=offer.Item;
        var body=new StackPanel{Margin=new Thickness(0,10,0,0)};
        var row=new DockPanel();body.Children.Add(row);
        string key=item.Str("iconKey").Trim().ToLowerInvariant();
        var art=key.StartsWith("inventory.fallback.")?null:catalog.Graphic("Inventory.editor.json",key);
        var fallback=key.StartsWith("inventory.material.")?"material":key.StartsWith("inventory.consumable.")?"consumable":
            key.StartsWith("inventory.quest.")?"quest":key.StartsWith("equipment.weapon.")?"weapon":
            key.StartsWith("equipment.armor.")||key.StartsWith("equipment.crafted.")||key=="equipment.fallback.armor"?"equipment":key.StartsWith("companion.pet.")?"companion":"miscellaneous";
        if(key.StartsWith("inventory.fallback.")&&key[19..] is "material" or "consumable" or "quest" or "weapon" or "equipment" or "companion")fallback=key[19..];
        var stroke=MainWindow.ItemFrameColor(new JsonObject{["itemDefinitionId"]=item.Str("itemId"),["iconKey"]=key,["rarity"]=item.Str("rarity")});
        var icon=new Border{Width=60,Height=60,CornerRadius=new(8),BorderBrush=LootColor(stroke),BorderThickness=new(2),
            Background=LootColor("#23221D"),Padding=new(art==null?3:0),VerticalAlignment=VerticalAlignment.Center,
            Child=new Image{Source=art??catalog.Art("icon_inventory_fallback_"+fallback),Stretch=art==null?Stretch.Uniform:Stretch.UniformToFill}};
        row.Children.Add(icon);
        var labels=new StackPanel{Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center};row.Children.Add(labels);
        labels.Children.Add(FormLabel(item.Str("itemName")+" ×"+Math.Max(1,item.Int("quantity"))));
        foreach(var detail in new[]{CombatRewards.Humanize(item.Str("rarity")),item.Str("description")})
            if(!string.IsNullOrWhiteSpace(detail))labels.Children.Add(FormLabel(detail));
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,15,0,0)};
        body.Children.Add(actions);
        Button Choice(bool roll){
            var face=new Grid();
            face.Children.Add(new Image{Source=catalog.Art(roll?"ic_group_loot_dice":"ic_group_loot_pass"),Stretch=Stretch.Uniform});
            if(roll&&offer.Score>0)face.Children.Add(new TextBlock{Text=offer.Score.ToString(),FontSize=28,FontWeight=FontWeights.Bold,
                Foreground=Brushes.White,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=4,ShadowDepth=1,Direction=270}});
            var button=new Button{Tag=roll?"roll":"pass",Width=66,Height=66,Content=face,Template=SharedUi.RowTemplate(),
                BorderThickness=default,Padding=default,Background=Brushes.Transparent,IsEnabled=offer.Score==0&&Loot?.Submitting!=true};
            AutomationProperties.SetName(button,!roll?"Pass":offer.Score>0?"You rolled "+offer.Score:"Roll dice");
            button.Click+=(_,_)=>Answer?.Invoke(offer.Id,roll);
            return button;
        }
        actions.Children.Add(Choice(false));
        timerLabel=FormLabel("");
        timerLabel.TextAlignment=TextAlignment.Center;timerLabel.HorizontalAlignment=HorizontalAlignment.Center;
        timerLabel.VerticalAlignment=VerticalAlignment.Center;timerLabel.Padding=default;
        timerLabel.FontFamily=new FontFamily("Consolas");timerLabel.FontSize=21;timerLabel.FontWeight=FontWeights.Bold;
        actions.Children.Add(new Border{Width=53,Height=43,Margin=new Thickness(10,0,10,0),Background=LootColor("#152330"),
            BorderThickness=new(1),BorderBrush=LootColor("#C1954C"),CornerRadius=new(10),Child=timerLabel});
        actions.Children.Add(Choice(true));
        if(status!=""&&offer.Score==0){var line=FormLabel(status);line.Margin=new Thickness(0,6,0,0);body.Children.Add(line);}
        return body;
    }
    void ShowVictory(string boss){
        if(victory!=null||victoryShown||lastBlocked)return;
        const string doc="WorldPrompts.editor.json";
        var body=new StackPanel();
        body.Children.Add(new Image{Source=catalog.Graphic(doc,"ic_boss_victory_trophy"),Width=76,Height=76,Margin=new Thickness(0,0,0,10)});
        body.Children.Add(FormLabel("Boss Defeated!"));body.Children.Add(FormLabel(boss));
        var honors=CombatRewards.Honors(snapshot).ToArray();
        foreach(var honor in honors){
            var list=new StackPanel();list.Children.Add(FormLabel(honor.Title));
            foreach(var name in honor.Names)list.Children.Add(FormLabel(name));
            body.Children.Add(new Border{Background=LootColor("#31262B"),BorderThickness=new(1),BorderBrush=LootColor("#694D38"),
                Padding=new Thickness(10,7,10,7),CornerRadius=new(10),Margin=new Thickness(0,8,0,0),Child=list});
        }
        if(honors.Length==0){
            var names=snapshot.At("outcome").Rows("participantRewards").Where(r=>r.Bool("rewardEligible",true)).Select(r=>r.Str("characterName"));
            if(!names.Any())names=snapshot.Rows("participants").Where(p=>p.Str("team")=="players"&&p.Str("participantKind")=="character"&&p.Str("state")!="withdrawn").Select(p=>p.Str("displayName"));
            foreach(var name in names.Where(s=>!string.IsNullOrWhiteSpace(s))){
                var label=FormLabel(name);label.Margin=new Thickness(0,8,0,0);body.Children.Add(label);
            }
        }
        if(FetchStats!=null&&Guid.TryParse(snapshot.Str("combatSessionId"),out var id))AddStatsButton(body,id);
        var gradient=new LinearGradientBrush(Colors.Transparent,Colors.Transparent,90);gradient.GradientStops.Clear();
        foreach(var (color,offset) in new[]{("#492E1C",0d),("#1E181F",.5),("#13131D",1d)})gradient.GradientStops.Add(new GradientStop(LootColor(color).Color,offset));
        var content=new Border{Background=gradient,CornerRadius=new(18),BorderBrush=LootColor("#976839"),BorderThickness=new(1),
            Padding=new Thickness(16,18,16,16),Child=body};
        victory=OutcomePrompt(doc,"ui1044","ui1042Body",content,()=>{
            Children.Remove(victory);victory=null;victoryShown=true;UpdateResult();
        });
    }
}
