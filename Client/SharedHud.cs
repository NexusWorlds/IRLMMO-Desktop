using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;
public sealed partial class MainWindow
{
    private Canvas? hudBar; private FrameworkElement? hudMenu;
    private void BuildSharedHudBar(){hudBar=new Canvas();hud!.Children.Add(hudBar);}
    internal static (string Title,string Icon) LocationDestination(IndoorView? view)=>view switch {
        {Scene.Dungeon:not null}=>("Dungeon","hud_gui_location"),
        {Tavern:true}=>("Tavern","fantasy_building_tavern_red_01"),
        {Hall:true}=>("Hall","guild_hall_castle_v1"),
        {Cottage:true}=> (view.Owner?"Home":"Inside","hud_gui_home"),
        _=>("Location","hud_gui_location")
    };
    private void LayoutSharedHudBar(double w,double h)
    {
        if(hudBar==null||w<10||h<10)return;const string doc="WorldHud.editor.json";var band=UiCatalog.Band(w,h);var bar=catalog.Node(doc,"hud_bar")!;if(DesktopHudFrame(catalog,"hud_bar",w,h) is not {} rect)return;hudBar.Children.Clear();hudBar.Width=rect.Width;hudBar.Height=rect.Height;Canvas.SetLeft(hudBar,rect.X);Canvas.SetTop(hudBar,rect.Y);
        if(hudMenu?.Tag is string menuName)PositionHudMenu(menuName,(ScrollViewer)hudMenu);
        var ui=new SharedUi(catalog,doc,band);var buttons=bar.Rows("children").Where(n=>n.Str("binding")!="hud.staff").ToArray(); // staff permissions not implemented on desktop
        var destination=LocationDestination(indoor);
        var labels=new Dictionary<string,string>{{"character","Character"},{"inventory","Bag"},{"objective","Tasks"},{"social","Social"},{"location",destination.Title},{"system","System"}};
        // Android gives each action proportional weight and orders them by x.
        var inner=new Canvas{Width=rect.Width,Height=rect.Height};double x=0;var weights=buttons.Select(n=>UiCatalog.Frame(n,412,78,"Phone")?.Width??60).ToArray();double total=weights.Sum();for(int i=0;i<buttons.Length;i++){var n=buttons[i];var key=n.Str("binding").Replace("hud.","");var cellW=rect.Width*weights[i]/total;var child=new SharedUi(catalog,doc,band);child.Values[$"hud.{key}.label"]=labels[key];child.Images[$"hud.{key}.icon"]=catalog.Graphic(doc,key switch {"location"=>destination.Icon,"social"=>"hud_gui_social","system"=>"hud_gui_home",_=>"hud_gui_"+key})??catalog.Graphic(doc,key);child.Actions[n.Str("binding")]=()=>ActivateHudButton(key);var margin=n.Num("x",2);var y=n.Num("y",5);var bh=n.Num("h",68);SharedUi.Put(inner,child.Build(n,Math.Max(1,cellW-2*margin),bh),new Rect(x+margin,y,Math.Max(1,cellW-2*margin),bh));x+=cellW;}
        ui.Factories["hud_bar"]=(_,_)=>inner;SharedUi.Put(hudBar,ui.Build(bar,rect.Width,rect.Height),new Rect(0,0,rect.Width,rect.Height));
    }
    private void CloseHudMenu(bool play=true){
        if(hudMenu==null)return;
        hud?.Children.Remove(hudMenu);hudMenu=null;if(play)audio.Play("CLOSE");
    }
    private void ActivateHudButton(string name){
        bool same=Equals(hudMenu?.Tag,name);
        CloseHudMenu();
        if(same||hud==null)return;
        if(name=="inventory"){OpenPanel("Inventory");return;}
        if(name=="objective"){OpenPanel("Quests");return;}
        (string Title,string Icon,Action Run)[] choices=name switch{
            "character"=>[
                ("Character Sheet","hud_gui_character",()=>OpenPanel("Character")),
                ("Abilities","ability_consumable",()=>OpenPanel("Abilities")),
                ("Talents","ic_achievement_unlock",()=>OpenPanel("Talents")),
                ("Change Class","hud_gui_character",()=>OpenPanel("Classes")),
                ("Customize Character","hud_gui_character",OpenWorldHero),
                ("Stats and Achievements","ic_achievement_unlock",()=>OpenPanel("Progress"))],
            "social"=>[("Friends","hud_gui_social",()=>OpenSocial("Friends")),("Guild","hud_gui_social",OpenGuild),("Party","hud_gui_party",()=>OpenSocial("Party roster"))],
            "location" when indoor!=null=>RoomMenu(indoor),
            "location" when tether!=null=>[("Center","hud_gui_recenter",()=>map?.CenterCamera()),("Return to Outdoor Map","hud_gui_location",()=>ExitTether())],
            "location"=>VillageMenu(),
            "system"=>[("Home","hud_gui_home",()=>_=ReturnToDesktopHome()),("Settings","preferences",()=>OpenPanel("Settings"))],
            _=>[]
        };
        if(name=="system"&&procedural!=null)
            choices=[choices[0],..procedural.Menu(),..choices.Skip(1)];
        if(name=="social"&&PartyVoiceShortcut() is {} partyId){
            var expected=voiceTarget;
            bool leaving=expected is {Proximity:false};
            choices=[..choices,(leaving?"Leave Voice":"Join Voice","party_voice",()=>{
                if(voiceTarget!=expected||PartyVoiceShortcut()!=partyId)return;
                if(leaving)_=LeaveVoice();
                else ConfirmPartyVoice(partyId);
            })];
        }
        if(name=="social"&&run==null&&indoor?.Hall!=true&&(preview||CanEnterHall(guildState,MyCharacterId,SeasonLayer.GuildCourt)))
            choices=[..choices,("Guild Hall","guild_hall_castle_v1",()=>_=TravelRoom(true,hall:true))];
        if(name=="social"&&run==null&&indoor is not {Tavern:true}&&tavernUnlocked)
            choices=[..choices,("The Tavern","fantasy_building_tavern_red_01",()=>_=TravelRoom(true))];
        ShowHudChoices(name,choices);
        if(name=="social"&&hudMenu is ScrollViewer origin&&finder is {} session)
            session.CheckFestival(()=>hudMenu==origin,()=>{
                if(hudMenu!=origin)return;
                CloseHudMenu(false);
                ShowHudChoices(name,[..choices,("Frostlight Festival","festival",session.EnterFestival)],false);
            });
    }
    void DungeonLeaveMenu(Action leave)=>ShowHudChoices("system",[
        ("Keep Dungeon Attempt","hud_gui_location",()=>{}),
        ("Lose Completion Eligibility \u00b7 Leave","hud_gui_location",leave)
    ]);
    void ShowHudChoices(string name,(string Title,string Icon,Action Run)[] choices,bool play=true){
        if(choices.Length==0||hud==null)return;
        if(play)audio.Play("OPEN");
        const string worldDoc="WorldHud.editor.json";
        var social=name=="social";
        var doc=social?SocialDoc:worldDoc;
        var template=catalog.Node(doc,social?"shortcuts":"hud_menu")!;
        var rows=template.Rows("children").ToArray();
        var stack=new StackPanel{Width=social?300:template.Num("maxW",300)};
        for(int i=0;i<choices.Length;i++){
            var (title,art,run)=choices[i];
            var row=rows[i];
            var ui=new SharedUi(catalog,doc,"Phone",social?"Social menu":row.Str("when"));
            ui.Values[social?"shortcutTitle"+i:"hud_title_"+i]=title;
            ui.Images[social?"shortcutArt"+i:"hud_art_"+i]=art=="party_voice"?PartyVoiceIcon():art=="preferences"?SettingsIcon():art=="festival"?catalog.Graphic(SocialDoc,art):catalog.Graphic(worldDoc,art)??catalog.Art(art);
            var button=new Button{Tag=title,Content=ui.Build(row,stack.Width,row.Num("h",50)),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch,Padding=new Thickness(0),BorderThickness=new Thickness(0),
                Margin=new Thickness(0,i==0?0:row.Num("y",4),0,0),Template=SharedUi.RowTemplate()};
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            button.Click+=(_,_)=>{CloseHudMenu(false);audio.Play("SELECT");run();};
            stack.Children.Add(button);
        }
        var popup=new ScrollViewer{Tag=name,Content=stack,Width=stack.Width,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        hudMenu=popup;PositionHudMenu(name,popup);hud.Children.Add(popup);
    }
    static ImageSource PartyVoiceIcon(){
        var group=new DrawingGroup();
        using(var dc=group.Open())WorldMap.DrawVoiceIcon(dc,new Point(11,11),Speaker.Connected);
        return new DrawingImage(group);
    }
    static ImageSource SettingsIcon(){
        var icon=new System.Windows.Media.FormattedText("\uE713",System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe MDL2 Assets"),32,Brushes.Wheat,1);
        return new DrawingImage(new GeometryDrawing(Brushes.Wheat,null,icon.BuildGeometry(default)));
    }
    private void PositionHudMenu(string name,ScrollViewer menu){
        var bar=DesktopHudFrame(catalog,"hud_bar",root.ActualWidth,root.ActualHeight)??new Rect(0,root.ActualHeight-78,PhoneW,78);
        var anchor=hudBar==null?null:FindButton(hudBar,"hud."+name);
        var at=anchor!=null&&anchor.ActualWidth>0?anchor.TranslatePoint(new Point(anchor.ActualWidth/2,0),hud!):
            new Point(bar.X+((name switch{"character"=>0,"social"=>3,"location"=>4,_=>5})+.5)*bar.Width/6,bar.Y+5);
        var rows=(StackPanel)menu.Content;
        rows.Measure(new Size(menu.Width,double.PositiveInfinity));
        menu.Height=Math.Min(rows.DesiredSize.Height,Math.Max(48,at.Y-9));
        Canvas.SetLeft(menu,Math.Clamp(at.X-menu.Width/2,4,Math.Max(4,root.ActualWidth-menu.Width-4)));
        Canvas.SetTop(menu,Math.Max(4,at.Y-menu.Height-5));
        static Button? FindButton(DependencyObject node,string tag){
            if(node is Button b&&Equals(b.Tag,tag))return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                if(FindButton(VisualTreeHelper.GetChild(node,i),tag) is {} hit)return hit;
            return null;
        }
    }
    private async Task ReturnToDesktopHome(){
        if(changingFloor||changingRoom||tradeWriting||bank?.Busy==true||gameplayBusy)return;
        await ExitWorldAsync();
        if(preview)ShowLogin();else try{await ShowGameHomeAsync();}catch{ShowLogin();}
    }
}
