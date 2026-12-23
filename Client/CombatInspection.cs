using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    FrameworkElement? inspection;
    readonly DispatcherTimer hold=new(){Interval=TimeSpan.FromMilliseconds(500)};
    string inspectId="";
    void BindInspection(){
        string AtMouse(MouseEventArgs e){
            if(PromptOpen||BagOpen||CombatApi.Terminal(snapshot))return "";
            foreach(var button in actionButtons.Take(6).Concat(commandTray?.Children.OfType<Button>()??[])){
                if(button is {IsVisible:true,Tag:string id}&&new Rect(button.RenderSize).Contains(e.GetPosition(button)))return id;
            }
            return "";
        }
        hold.Tick+=(_,_)=>{
            hold.Stop();
            if(Mouse.LeftButton!=MouseButtonState.Pressed||inspectId==""||PromptOpen)return;
            Mouse.Capture(null);Inspect(inspectId);
        };
        PreviewMouseDown+=(_,e)=>{
            hold.Stop();inspectId=AtMouse(e);
            if(inspectId=="")return;
            if(e.ChangedButton==MouseButton.Right){Inspect(inspectId);e.Handled=true;}
            else if(e.ChangedButton==MouseButton.Left)hold.Start();
        };
        PreviewMouseUp+=(_,_)=>hold.Stop();
        PreviewMouseMove+=(_,e)=>{if(hold.IsEnabled&&AtMouse(e)!=inspectId)hold.Stop();};
        MouseLeave+=(_,_)=>hold.Stop();
    }
    internal void CloseInspection(){hold.Stop();if(inspection!=null)Children.Remove(inspection);inspection=null;}
    internal void Inspect(string id){
        if(Definition(id) is not {} a||CombatApi.Player(snapshot,owner) is not {} p||PromptOpen||CombatApi.Terminal(snapshot))return;
        const string file="Talents.editor.json";
        var ui=new SharedUi(catalog,file,"Phone","Ability details");
        var box=ui.Box(catalog.Node(file,"abilityInfo")!,W,H)!.Value;
        var scroll=ui.Box(catalog.Node(file,"abilityInfoScroll")!,box.Width,box.Height)!.Value;
        ui.Images["skill.chosen.icon"]=catalog.AbilityGraphic(a.Str("iconKey"),id);
        ui.Values["skill.chosen.name"]=a.Str("displayName");
        ui.Values["skill.chosen.meta"]=string.Join("  •  ",new[]{EquipmentRequirements.Humanize(a.Str("classId",p.Str("classId"))),EquipmentRequirements.Humanize(a.Str("category",a.Str("actionFamily")))}.Where(x=>x!=""));
        ui.Values["skill.chosen.description"]=(PracticeHelp?.Invoke(id)??"")+DetailText(p,a);
        ui.Values["skill.chosen.timing"]="";
        ui.Values["skill.chosen.target"]=a.Str("targetRule")==""?"":"Target • "+EquipmentRequirements.Humanize(a.Str("targetRule"));
        ui.Values["skill.chosen.unlock"]=a.Int("unlockLevel")>0?"Unlocks at level "+a.Int("unlockLevel"):"";
        foreach(var key in new[]{"abilityDescBody","timingBody","targetBody","unlockBody"}){
            var node=catalog.Node(file,key)!;var text=ui.Values[node.Str("binding")];
            if(string.IsNullOrWhiteSpace(text))ui.Hidden.Add(key);else ui.Heights[key]=MainWindow.RequiredTextHeight(node,text,scroll.Width-6);
        }
        var close=catalog.Node(file,"abilityInfoActions")!.Rows("children").First(n=>n.Str("binding")=="skill.back").DeepClone();
        close["wp"]=100;close["w"]=0;close["x"]=0;
        ui.Collections["abilityInfoActions"]=()=>[close];ui.Actions["skill.back"]=CloseInspection;
        var surface=new Canvas{Background=new SolidColorBrush(Color.FromArgb(176,0,0,0))};
        SharedUi.Put(surface,ui.Render("abilityInfo",box.Width,box.Height),box);
        inspection=surface;SharedUi.Put(this,surface,new Rect(0,0,W,H));Panel.SetZIndex(surface,150);
    }

    string DetailText(JsonNode player,JsonNode ability){
        var now=clock();string id=ability.Str("id");
        var values=learned().Rows("abilities").FirstOrDefault(a=>a.Str("id")==id).At("currentValues");
        var lines=new List<string>();
        void Add(string? line){if(!string.IsNullOrWhiteSpace(line)&&!lines.Contains(line))lines.Add(line);}
        Add(ability.Str("summary"));
        bool note=BardCombatState.IsNote(id);
        if(!note)Add(GameplayActions.Strings(values,"effectLines").FirstOrDefault());
        var cue=CombatTiming.Cue(snapshot,player,ability,definitions,enemy,now,learned());
        double recovery=ability.Num("recoveryMilliseconds");
        if(player.Str("classId")=="bard"){
            var bard=new BardCombatState(snapshot,player,definitions,learned(),enemy,now);
            Add("Harmony • "+bard.Harmony);
            if(id=="bard_shift_the_harmony"){
                Add("Switch to "+(bard.Harmony=="Concordant"?"Dissonant":"Concordant")+" until you shift again. Shifting clears an unfinished phrase.");
                recovery-=Math.Round(CombatTiming.Talent(player,"bardModeRecoveryReductionMilliseconds"));
            }else if(note){
                recovery-=Math.Round(CombatTiming.Talent(player,"bardNoteRecoveryReductionMilliseconds"));
                if(bard.Left is double left&&left>0)Add(CombatTiming.Seconds(left)+" left for the next note to land.");
                foreach(var phrase in bard.Routes(id)){
                    var mode=bard.Mode(phrase);
                    Add(phrase.Str("displayName")+" • "+string.Join(" → ",GameplayActions.Strings(phrase,"noteDisplayNames"))+"\n"+mode.Str("role")+" • "+mode.Str("targetLine"));
                    foreach(var line in GameplayActions.Strings(mode,"effectLines"))Add(line);
                    if(phrase.Num("cooldownMilliseconds")>0)Add("Phrase cooldown "+CombatTiming.Seconds(phrase.Num("cooldownMilliseconds")/1000));
                }
                Add("Play one note at a time. The final note resolves in your current Harmony.");
            }else if(id=="bard_loose_strum")Add("Strum starts the global cooldown. Your current phrase timer keeps running.");
        }
        if(!note)Add(ability.Str("tacticalHint") is {Length:>0} hint?hint:ability.Str("description"));
        Add(cue.Label);
        Add(GameplayActions.Strings(values,"conditionalLines").FirstOrDefault(s=>s.StartsWith("At full Oath",StringComparison.OrdinalIgnoreCase)));
        var cd=CombatTiming.Cooldown(player,ability,definitions,learned(),now);
        double start=Math.Max(cd.Remaining,CombatTiming.Until(player,"readyAt",now));
        bool slow=snapshot.Rows("statusEffects").Any(e=>e.Str("effectDefinitionId")=="snareline_status"&&e.Str("targetParticipantId")==player.Str("participantId")&&CombatTiming.Until(e,"expiresAt",now)>start);
        recovery=Math.Max(0,Math.Round(recovery*(1-player.At("derivedValues").Num("recovery_speed_modifier"))*(slow?1.35:1)));
        var commit=CombatTiming.CastDuration(snapshot,player,ability,now,start);
        var cost=CombatTiming.Cost(player,ability,learned());
        var timing=$"Commit {commit/1000:0.##}s • Recovery {recovery/1000:0.##}s";
        if(cd.AbilityTotal>0)timing+=$" • Cooldown {cd.AbilityTotal:0.##}s";
        if(cost>0)timing+=$" • Cost {cost:0.#} Mana";
        if(!CombatApi.PetMenu(id)&&definitions.Num("globalCooldownMilliseconds")>0)
            timing+="\nGlobal cooldown "+CombatTiming.Seconds(definitions.Num("globalCooldownMilliseconds")/1000)+(note?" after a completed phrase.":" from the start of the action.");
        Add(timing);
        Add(string.Join(" • ",new[]{ability.Bool("canCritical")?"Can critically hit for double damage":"",ability.Bool("canBeDodged")?"Can be dodged or grazed":"",ability.Bool("canBeInterrupted")?"Can be interrupted while committing":""}.Where(x=>x!="")));
        return string.Join("\n\n",lines);
    }

    static double CompanionSize(bool compact,double height)=>compact?Math.Min(34,Math.Max(1,height-(height<96?58:64))):42;
    static double CompanionInset(bool compact,double height)=>compact?(height<134?0:14):18;
    internal static Rect EffectBounds(bool foe,bool compact,double rowWidth,double height,bool companion){
        if(foe)return new Rect(rowWidth-30,2,28,Math.Max(1,height-2));
        double top=compact?1:86;
        // The clipped SharedUi row starts at zero. Give the card the Android left overhang instead.
        double bottom=companion?CompanionSize(compact,height)+CompanionInset(compact,height)+2:0;
        return new Rect(0,top,compact?20:30,Math.Max(1,height-top-bottom));
    }

    FrameworkElement EffectStack(string participant,double w,double h){
        var panel=new StackPanel{VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};
        var timers=new List<(DateTimeOffset End,TextBlock Label)>();
        string last="";
        JsonNode? Def(string id)=>definitions.Rows("effects").FirstOrDefault(e=>e.Str("id")==id);
        bool Good(string id)=>id is "consumable_fortitude_elixir" or "consumable_offensive_elixir"||Def(id).Bool("isBeneficial");
        actorChanges.Add(()=>{
            var now=clock();
            var effects=snapshot.Rows("statusEffects").Where(e=>e.Str("targetParticipantId")==participant)
                .Select(e=>(Id:e.Str("effectDefinitionId"),Stacks:e.Int("stackCount"),Power:e.Num("strength"),End:DateTimeOffset.TryParse(e.Str("expiresAt"),out var t)?t:DateTimeOffset.MaxValue))
                .Where(e=>e.End>now).OrderByDescending(e=>Good(e.Id)).ThenBy(e=>e.End).Take(5).ToArray();
            string key=string.Join("|",effects.Select(e=>$"{e.Id}:{e.End.Ticks}:{e.Stacks}:{e.Power}"));
            if(last!=key){
                last=key;panel.Children.Clear();timers.Clear();
                foreach(var e in effects){
                    var def=Def(e.Id);var size=Math.Min(Math.Min(28,w),h/effects.Length);
                    var tile=new Grid{Width=size,Height=size};System.Windows.Automation.AutomationProperties.SetName(tile,def.Str("shortLabel",def.Str("displayName",EquipmentRequirements.Humanize(e.Id))));
                    var source=e.Id=="consumable_fortitude_elixir"&&e.Power>=8?catalog.Art("icon_inventory_major_fortitude_elixir"):
                        e.Id=="consumable_offensive_elixir"&&e.Power>=4?catalog.Art("icon_inventory_major_prowess_elixir"):catalog.EffectGraphic(e.Id);
                    tile.Children.Add(new Border{Background=new SolidColorBrush(Color.FromArgb(218,12,18,21)),CornerRadius=new CornerRadius(size/2),BorderThickness=new Thickness(1),
                        BorderBrush=new SolidColorBrush(Good(e.Id)?Color.FromRgb(91,219,165):Color.FromRgb(255,133,103))});
                    tile.Children.Add(new Image{Source=source,Width=Math.Min(size,24),Height=Math.Min(size,24),Opacity=.96,Stretch=Stretch.UniformToFill});
                    TextBlock Badge(bool stack){
                        var text=new TextBlock{FontSize=stack?7:6,FontWeight=FontWeights.Bold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                        bool split=size<26&&e.Stacks>1&&e.End!=DateTimeOffset.MaxValue;
                        tile.Children.Add(new Border{Background=new SolidColorBrush(Color.FromArgb(235,10,14,17)),Height=split?10:stack?13:11,MinWidth=stack?(split?10:13):0,Padding=new Thickness(2,0,2,0),Child=text,
                            HorizontalAlignment=stack?HorizontalAlignment.Right:HorizontalAlignment.Left,VerticalAlignment=split&&stack?VerticalAlignment.Top:VerticalAlignment.Bottom,CornerRadius=new CornerRadius(stack?7:4)});
                        return text;
                    }
                    if(e.End!=DateTimeOffset.MaxValue)timers.Add((e.End,Badge(false)));
                    if(e.Stacks>1)Badge(true).Text=e.Stacks.ToString();
                    panel.Children.Add(tile);
                }
            }
            foreach(var (end,label) in timers)label.Text=Math.Ceiling((end-now).TotalSeconds)+"s";
        });
        return panel;
    }
}
