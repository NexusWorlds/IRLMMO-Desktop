using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private void BindSkillLoadout(SharedUi ui,JsonNode data,JsonNode snap,int page)
    {
        if(!snap.Rows("phrasebook").Any())ui.Hidden.Add("phraseBook");ui.Hidden.Add("petBook");
        ui.Values["skill.dropHint"]=GameplayActions.CompleteLoadout(snap)?"Hold an ability, then drag it onto the bar":"Loadout incomplete • Tap to refresh";
        for(int i=0;i<8;i++){
            var a=AbilityPresentation.AtSlot(snap,i);var art=AbilityPresentation.SlotIcon(catalog,snap,i);
            ui.Images[$"skill.bar.{i}.icon"]=art;ui.Images[$"skill.slot.{i}.icon"]=art;
            ui.Values[$"skill.bar.{i}.label"]=i switch{6=>"Bag",7=>"Retreat",_=>catalog.AbilityButtonLabel(a)};
            ui.Values[$"skill.slot.{i}.name"]=AbilityPresentation.SlotName(snap,i);ui.Values[$"skill.slot.{i}.hint"]=AbilityPresentation.SlotHint(snap,i);
        }
    }
    private void BindAbilityViewport(SharedUi ui,string name,JsonNode data,JsonNode snap,int treeIndex,int filter)
    {
        var cards=AbilityPresentation.Cards(snap,filter);var doc=PanelDocument(name);
        for(int i=0;i<3;i++){int choice=i;ui.Actions[$"skill.filter.{i}"]=()=>RenderSkills(name,data,1,treeIndex,choice);}
        if(!GameplayActions.CompleteLoadout(snap))ui.Actions["skill.dropHint"]=()=>_=PopulatePanelAsync(name,panelHosts[name],panels[name],1);
        ui.Factories["abilityViewport"]=(w,h)=>{
            var stack=new StackPanel();var filters=catalog.Node(doc,"filters")!;
            if(ui.Box(filters,w,h) is {} fb)stack.Children.Add(ui.Build(filters,fb.Width,fb.Height));
            if(snap.Rows("phrasebook").Any()){
                var phraseButton=catalog.Node(doc,"phraseBook")!;ui.Actions["skill.phrases"]=()=>ShowSkillPhrasebook(name,data,filter);
                if(ui.Box(phraseButton,w,h) is {} pb){var el=ui.Build(phraseButton,pb.Width,pb.Height);el.Margin=new Thickness(pb.X,pb.Y,0,0);el.HorizontalAlignment=HorizontalAlignment.Left;stack.Children.Add(el);}
            }
            for(int i=0;i<cards.Length;i+=2){
                // Use each of the nine original editor rows; repeat the ninth
                // for longer lists just as Android does, without a fixed cap.
                int rowIndex=Math.Min(i/2,8),first=rowIndex*2;
                var template=catalog.Node(doc,"skillRow"+rowIndex)!.DeepClone();var local=PanelUi(name,"Abilities");
                for(int slot=0;slot<2;slot++){
                    int authored=first+slot;var card=cards.ElementAtOrDefault(i+slot);var id="ability"+authored;var binding=$"skill.ability.{authored}";
                    if(card==null){local.Hidden.Add(id);continue;}
                    local.Images[binding+".icon"]=AbilityPresentation.Icon(catalog,card);local.Values[binding+".name"]=card.Str("displayName");
                    local.Values[binding+".slot"]=AbilityPresentation.Badge(snap,card);local.Values[binding+".cd"]=AbilityPresentation.Cooldown(card);local.Values[binding+".info"]=AbilityPresentation.Info(card);
                    var node=template.Rows("children").First(n=>n.Str("id")==id);
                    if(AbilityPresentation.Position(snap,card)>=0)node["stroke"]="#74A68F";
                    if(!card.Bool("isLearned")){
                        var icon=node.Rows("children").First(n=>n.Str("binding")==binding+".icon");icon["opacity"]=icon.Num("opacity",1)*.43;
                        node.Rows("children").First(n=>n.Str("binding")==binding+".slot")["ink"]="#E8B695";
                    }
                }
                var row=local.Build(template,w,template.Num("h"));row.Margin=new Thickness(0,template.Num("y"),0,0);
                for(int slot=0;slot<2;slot++)if(cards.ElementAtOrDefault(i+slot) is {} card&&local.Elements.TryGetValue("ability"+(first+slot),out var tile)){
                    tile.ToolTip=AbilityPresentation.Description(card);System.Windows.Automation.AutomationProperties.SetName(tile,card.Str("displayName")+", "+AbilityPresentation.Badge(snap,card));WireAbilityTile(tile,ui,name,data,card,filter);
                }
                stack.Children.Add(row);
            }
            if(cards.Length==0){ui.Values["skill.empty"]="No abilities match this filter.";var empty=catalog.Node(doc,"emptyListBody")!;stack.Children.Add(ui.Build(empty,w,empty.Num("h")));}
            return new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        };
    }
    private void ShowSkillPhrasebook(string name,JsonNode data,int filter)
    {
        var ui=PanelUi(name,"Bard phrasebook");var snap=data.At("snapshot")??data;ui.Values["phrasesTitle"]="Bard phrasebook";
        ui.Actions["skill.back"]=()=>RenderSkills(name,data,1,0,filter);
        ui.Factories["phrasesScroll"]=(w,h)=>{
            var list=new StackPanel{Margin=new Thickness(5)};
            foreach(var phrase in snap.Rows("phrasebook")){
                var block=new StackPanel{Margin=new Thickness(9)};
                void Line(string value,double size,Brush color,bool bold=false)=>block.Children.Add(new TextBlock{Text=value,FontSize=size,Foreground=color,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap});
                Line(phrase.Str("displayName"),14,Brushes.White,true);Line("Notes: "+string.Join(" → ",GameplayActions.Strings(phrase,"noteDisplayNames")),12,Brushes.Gold,true);
                double seconds=phrase.Num("cooldownMilliseconds")/1000;Line("Phrase cooldown: "+(seconds==0?"None":$"{seconds:0.#} seconds"),10,Brushes.LightGray);
                foreach(string mode in new[]{"dissonant","concordant"}){var info=phrase.At(mode);Line(mode.ToUpperInvariant()+" • "+info.Str("role"),10.5,mode=="dissonant"?Brushes.Gold:Brushes.PaleGreen,true);if(info.Str("targetLine").Length>0)Line("Target: "+info.Str("targetLine"),10,Brushes.LightGray);foreach(var effect in GameplayActions.Strings(info,"effectLines"))Line("• "+effect,11,Brushes.White);}
                list.Children.Add(new Border{Child=block,Background=WebsiteTheme.Fill(Color.FromRgb(20,28,31)),BorderBrush=new SolidColorBrush(Color.FromRgb(83,105,110)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,0,0,5)});
            }
            return new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        };ShowSharedPanel(name,ui,"phrases");
    }
    private void TalentDetails(string name,JsonNode data,JsonNode node,int tree)
    {
        var snap=data.At("snapshot")??data;var ui=PanelUi(name,"Talent details");ui.Images["skill.selected.icon"]=catalog.AbilityGraphic(node.Str("iconKey"),node.Str("grantedAbilityId"));ui.Values["skill.selected.name"]=node.Str("displayName");ui.Values["skill.selected.meta"]=$"Rank {node.Int("rank")}/{node.Int("maxRank",1)}";ui.Values["skill.selected.description"]=node.Str("description");ui.Values["skill.selected.effect"]=node.Str("serverEffectSummary",node.Str("passiveSummary",node.Str("summary")));ui.Values["skill.selected.needs"]=node.Str("lockReason",node.Str("prerequisiteText"));ui.Values["skill.points"]=$"{snap.Int("availablePoints")} points available";
        ui.Actions["skill.back"]=()=>RenderSkills(name,data,0,tree);EnableAction(ui,"skill.refund","- Refund",node.Bool("canRefund"),()=>_=RunGameplayAsync(()=>GameplayActions.Talent(snap,"refund",node)));EnableAction(ui,"skill.allocate","+ Rank up",node.Bool("canAllocate")&&snap.Int("availablePoints")>0,()=>_=RunGameplayAsync(()=>GameplayActions.Talent(snap,"allocate",node)));ShowSharedPanel(name,ui,"rank");
    }
    private void TalentReset(string name,JsonNode data,int tree)
    {
        var snap=data.At("snapshot")??data;var ui=PanelUi(name,"Reset talents");ui.Values["skill.resetMessage"]=$"Reset all {snap.Str("className")} talents? This returns every spent point.";ui.Actions["skill.back"]=()=>RenderSkills(name,data,0,tree);ui.Actions["skill.confirmReset"]=()=>_=RunGameplayAsync(()=>GameplayActions.Talent(snap,"reset",null));ShowSharedPanel(name,ui,"reset");
    }
    private void AbilityDetails(string name,JsonNode data,JsonNode ability,int filter,int returnPage=1)
    {
        var ui=PanelUi(name,"Ability details");var snap=data.At("snapshot")??data;var current=ability.At("currentValues");
        ui.Images["skill.chosen.icon"]=AbilityPresentation.Icon(catalog,ability);ui.Values["skill.chosen.name"]=ability.Str("displayName");
        ui.Values["skill.chosen.meta"]=AbilityPresentation.Category(ability)+" • "+(ability.Bool("isLearned")?$"Rank {ability.Int("rank")} / {ability.Int("maxRank",1)}":"Locked");
        ui.Values["skill.chosen.description"]=AbilityPresentation.Description(ability);
        ui.Values["skill.chosen.timing"]=current.Str("timingLine",AbilityPresentation.Cooldown(ability) is {Length:>0} cd?"Cooldown: "+cd:"");
        ui.Values["skill.chosen.target"]=AbilityPresentation.Lines(current.Str("targetLine",ability.Str("targetRule")),current.Str("valueBasis"));
        var talentData=panelData.GetValueOrDefault("Talents");var talents=talentData.At("snapshot")??talentData;
        var talent=talents.Rows("trees").Concat(talents.Rows("talentTrees")).SelectMany(t=>t.Rows("nodes")).FirstOrDefault(n=>n.Str("grantedAbilityId")==ability.Str("id"));
        ui.Values["skill.chosen.unlock"]=AbilityPresentation.Unlock(ability,talent?.Str("displayName"));
        // Android measures the text bodies before positioning the next section.
        var box=PanelBox(name,"abilityInfo");var doc=PanelDocument(name);var scroll=ui.Box(catalog.Node(doc,"abilityInfoScroll")!,box.Width,box.Height)!.Value;
        foreach(var id in new[]{"abilityDescBody","timingBody","targetBody","unlockBody"}){
            var node=catalog.Node(doc,id)!;var value=ui.Values[node.Str("binding")];
            if(string.IsNullOrWhiteSpace(value))ui.Hidden.Add(id);else ui.Heights[id]=RequiredTextHeight(node,value,scroll.Width-6);
        }
        ui.Actions["skill.back"]=()=>RenderSkills(name,data,returnPage,0,filter);
        var slot=AbilityPresentation.Position(snap,ability);
        if(!ability.Bool("isLearned")){
            ui.Values["skill.detailsAction"]="Requirements";ui.Actions["skill.detailsAction"]=()=>{var blocked=PanelUi(name,"Ability unavailable");blocked.Actions["skill.back"]=()=>AbilityDetails(name,data,ability,filter,returnPage);ShowSharedPanel(name,blocked,"blocked");};
        }else if(slot is 3 or 4&&!ability.Bool("isReservedUtility")&&!ability.Bool("isFallback")&&GameplayActions.CompleteLoadout(snap))EnableAction(ui,"skill.detailsAction","Remove utility",true,()=>_=RunGameplayAsync(()=>GameplayActions.RemoveUtility(snap,slot)));
        else{ui.Values["skill.detailsAction"]="View abilities";ui.Actions["skill.detailsAction"]=()=>RenderSkills(name,data,1,0,0);}
        ShowSharedPanel(name,ui,"abilityInfo");
    }
    private void WireAbilityTile(FrameworkElement tile,SharedUi parent,string name,JsonNode data,JsonNode ability,int filter)
    {
        var snap=data.At("snapshot")??data;tile.MouseLeftButtonUp+=(_,_)=>{if(!gameplayBusy)AbilityDetails(name,data,ability,filter);};
        if(!Enumerable.Range(0,5).Any(i=>GameplayActions.AcceptAbility(snap,ability,i)))return;
        DragSource(tile,"IRLMMO.Ability",new AbilityDrag(snap,ability),active=>{
            for(int i=0;i<5;i++)if(parent.Elements.TryGetValue("equipSlot"+i,out var target)){
                bool valid=GameplayActions.AcceptAbility(snap,ability,i);target.Opacity=active&&!valid?.35:1;target.Effect=active&&valid?new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Gold,BlurRadius=12,ShadowDepth=0,Opacity=.95}:null;
            }
        });
    }
    private void WireAbilitySlots(SharedUi ui,string name,JsonNode data,int page,int filter)
    {
        var snap=data.At("snapshot")??data;
        for(int i=0;i<8;i++)if(ui.Elements.TryGetValue((page==1?"equipSlot":"loadSlot")+i,out var target)){
            int slot=i;target.ToolTip=AbilityPresentation.Slots[slot]+" • "+AbilityPresentation.SlotName(snap,slot);
            target.MouseLeftButtonUp+=(_,_)=>{
                if(gameplayBusy)return;
                if(slot>=5){var fixedUi=PanelUi(name,"Fixed slot");if(slot==7)fixedUi.Values["fixedBody"]="Retreat is a fixed combat action.";fixedUi.Actions["skill.back"]=()=>RenderSkills(name,data,page,0,filter);ShowSharedPanel(name,fixedUi,"fixed");}
                else if(AbilityPresentation.AtSlot(snap,slot) is {} a)AbilityDetails(name,data,a,filter,page);
                else RenderSkills(name,data,1,0,1);
            };
        }
        for(int i=0;i<5;i++){
            int slot=i;string id=(page==1?"equipSlot":"loadSlot")+i;
            if(!ui.Elements.TryGetValue(id,out var tile))continue;
            DropTarget<AbilityDrag>(tile,"IRLMMO.Ability",d=>!gameplayBusy&&ReferenceEquals(d.Snapshot,snap)&&GameplayActions.AcceptAbility(snap,d.Ability,slot),d=>_=RunGameplayAsync(()=>GameplayActions.AssignAbility(snap,d.Ability,slot)));
            if(slot is 3 or 4&&GameplayActions.SlotId(snap,slot) is {Length:>0} a&&snap.Rows("abilities").Any(x=>x.Str("id")==a&&!x.Bool("isReservedUtility"))){var menu=new ContextMenu();var remove=new MenuItem{Header="Remove utility ability"};menu.Items.Add(remove);remove.Click+=(_,_)=>_=RunGameplayAsync(()=>GameplayActions.RemoveUtility(snap,slot));tile.ContextMenu=menu;}
        }
    }
}
