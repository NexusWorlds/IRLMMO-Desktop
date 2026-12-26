using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;
public sealed partial class MainWindow
{
    private void RenderAccount(string scene,StackPanel original,Dictionary<string,FrameworkElement> controls,Dictionary<string,string>? values=null,params UIElement[] extras)
    {
        const string doc="Account.editor.json";var ui=new SharedUi(catalog,doc,"Phone",scene);foreach(var pair in controls){Detach(pair.Value);ui.Controls[pair.Key]=pair.Value;}
        if(values!=null)foreach(var pair in values)ui.Values[pair.Key]=pair.Value;
        // The account screen's own original scene/logo/background are used. Extras
        // are explicitly desktop-only, after the original authored card.
        foreach(var x in extras)Detach(x);
        AccountBackground();var surface=new Canvas{Width=PhoneW,Height=PhoneH};var rows=catalog.Node(doc,"account98").Rows("children").Where(n=>n.Str("when","Always")=="Always"||n.Str("when")==scene);
        double y=0;
        foreach(var n in rows)
        {
            if(n.Str("id")=="account44" || ui.Box(n,PhoneW,PhoneH) is not {} b) continue;
            b.Y+=y;
            SharedUi.Put(surface,ui.Build(n,b.Width,b.Height),b);
            y=b.Bottom;
        }
        surface.Height=y;
        var card=rows.FirstOrDefault(n=>n.Str("when")==scene);
        var cardbox=card==null?new Rect(20,0,400,400):ui.Box(card,PhoneW,PhoneH)??new Rect(20,0,400,400);
        // Only the authored artwork and card have fixed coordinates. Let WPF
        // remeasure the scroll extent when an async reply adds another line.
        var page=new StackPanel { Width=PhoneW };
        page.Children.Add(surface);
        var extraPanel=new StackPanel { Width=cardbox.Width, HorizontalAlignment=HorizontalAlignment.Left,
            Margin=new Thickness(cardbox.X,12,0,0) };
        foreach(var x in extras)
        {
            if(x is TextBlock text)
            {
                var style=new Style(typeof(TextBlock));
                var empty=new Trigger { Property=TextBlock.TextProperty, Value="" };
                empty.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));
                style.Triggers.Add(empty);
                text.Style=style;
                text.SizeChanged+=(_,_)=> { if(text.IsVisible && text.ActualHeight>0) text.BringIntoView(); };
                text.Background=UiCatalog.Brush(catalog.Node(doc,"account44")!,"fill","#DD0B1526");
                text.Padding=new Thickness(10,4,10,4);
                text.TextAlignment=TextAlignment.Center;
            }
            extraPanel.Children.Add(x);
        }
        page.Children.Add(extraPanel);
        var version=catalog.Node(doc,"account44")!;
        if(ui.Box(version,PhoneW,PhoneH) is {} footer)
        {
            ui.Values["account.version"]=$"Desktop {UpdateCheck.Current}";
            var badge=ui.Build(version,footer.Width,footer.Height);
            badge.HorizontalAlignment=HorizontalAlignment.Center;
            badge.Margin=new Thickness(0,footer.Y,0,8);
            page.Children.Add(badge);
        }
        root.Children.Add(new ScrollViewer{Content=page,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
    }
    private static void Detach(UIElement item){if(LogicalTreeHelper.GetParent(item) is Panel p)p.Children.Remove(item);else if(LogicalTreeHelper.GetParent(item) is ContentControl c)c.Content=null;else if(LogicalTreeHelper.GetParent(item) is Decorator d)d.Child=null;}
    private void RenderRoster(JsonNode roster,JsonNode account,List<(JsonNode Character,Button Select)> entries,TextBlock status,Action back)
    {
        const string doc="Adventurers.editor.json";
        bool empty=entries.Count==0;
        string id=empty?"ui29":"ui22";
        var frame=catalog.Node(doc,id)!;
        var ui=new SharedUi(catalog,doc,"Phone",frame.Str("when"));
        var b=ui.Box(frame,PhoneW,PhoneH)!.Value;
        ui.Actions["ui.close"]=back;
        ui.Factories["ui.list"]=(w,h)=>{
            var stack=new StackPanel{Width=w};
            var count=catalog.Node(doc,empty?"ui23Body":"ui1Body")!;
            int limit=roster.Int("maximumCharacters",3);
            var summary=$"{entries.Count} of {limit} character slots used";
            if(entries.Count>=limit)summary+="\nAll character slots are currently in use.";
            if(status.Text!="")summary+="\n"+status.Text;
            status.Text="";
            var label=SharedUi.Text(count,summary);
            UiAudit.Mark(label,doc,count,"role");
            label.Measure(new Size(w,double.PositiveInfinity));
            label.Height=Math.Max(count.Num("h"),label.DesiredSize.Height+6);label.Margin=new Thickness(0,count.Num("y"),0,0);
            stack.Children.Add(label);
            void Add(SharedUi page,string template){
                var box=page.Box(catalog.Node(doc,template)!,w,h)!.Value;
                var row=page.Render(template,box.Width,box.Height);
                row.Margin=new Thickness(box.X,box.Y,w-box.Right,0);
                stack.Children.Add(row);

            }
            var selection=SelectedAdventurer(roster);
            foreach(var (ch,select) in entries){
                bool selected=ch.Bool("isSelected")||selection==ch;
                var local=new SharedUi(catalog,doc,"Phone",frame.Str("when"));
                local.Values["ui.name"]=ch.Str("name");
                local.Values["ui.classLevel"]=$"{ch.Str("currentClassName",ch.Str("currentClassId"))}  •  Level {ch.Int("level",1)}";
                local.Values["ui.experience"]="Class EXP  "+ch.Str("experience","0");
                local.Factories["ui.portrait"]=(pw,ph)=>new AnimatedAvatar(SpineAvatar.Appearance(ch),"sheet");
                local.Actions["ui.customize"]=()=>StartHero(account,roster,ch);
                local.Actions["ui.delete"]=()=>StartHero(account,roster,ch,deleting:true);
                bool ready=selected&&account.Str("selectedCharacterId")==ch.Str("characterId");
                select.Content=ready?"Selected adventurer":"Select "+ch.Str("name");
                select.IsEnabled=!ready;
                local.Controls[selected?"ui.ready":"ui.select"]=select;
                Add(local,selected?"ui9":"ui17");
            }
            if(empty){
                ui.Values["ui.empty"]="Create your first character and choose a starting class. The new character will become your selected adventurer.";
                Add(ui,"ui24Body");
            }
            ui.Values["ui.create"]=empty?"Create Your First Adventurer":"Create Another Adventurer";
            ui.Actions["ui.create"]=()=>StartHero(account,roster,null);
            if(entries.Count>=limit)ui.Disabled.Add("ui.create");
            Add(ui,empty?"ui25Body":"ui18Body");
            stack.Children.Add(status);
            return new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        };
        AccountBackground();
        MountAccountPage(ui.Render(id,b.Width,b.Height));
    }
}
