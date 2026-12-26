using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// Platform adapter for the editor's v5 node tree. Geometry is authored in dp;
// WPF DIPs are the corresponding logical unit. No desktop layout coordinates
// are stored for these nodes. Only desktop window placement lives separately.
internal sealed partial class SharedUi(UiCatalog catalog, string document, string band, string scene = "Always")
{
    internal string Scene=>scene;
    internal ScrollViewer? PageScroll {get;private set;}
    internal bool InlineStacks {get;init;}
    bool BoundPage=>document is "Social.editor.json" or "Guild.editor.json";
    public Dictionary<string, string> Values { get; } = new();
    public Dictionary<string, ImageSource?> Images { get; } = new();
    public Dictionary<string, double> Meters { get; } = new();
    public Dictionary<string, Action> Actions { get; } = new();
    public Dictionary<string, FrameworkElement> Controls { get; } = new();
    public HashSet<string> Disabled { get; } = new();
    public HashSet<string> Hidden { get; } = new();
    public HashSet<string> Selected { get; } = new();
    public Dictionary<string, Func<double,double,FrameworkElement>> Factories { get; } = new();
    public Dictionary<string, Func<IEnumerable<JsonNode>>> Collections { get; } = new();
    // Android can append buttons from the shared Windows form to a service prompt.
    public Dictionary<string,SharedUi> ChildDocuments {get;}=new();
    // A repeated row keeps its editor ID. Each instance owns its values and handlers.
    public Dictionary<JsonNode,SharedUi> RowScopes {get;}=new();
    public Dictionary<string, double> Heights { get; } = new();
    public Dictionary<string, FrameworkElement> Elements { get; } = new();
    private string Key(JsonNode n) => n.Str("id");
    private string Binding(JsonNode n) => n.Str("binding", Key(n));
    private bool Visible(JsonNode n) => !Hidden.Contains(Key(n)) && !Hidden.Contains(Binding(n)) &&
        (n.Str("when","Always") is "Always" or "" || n.Str("when")==scene) && !n.Bool("hidden");
    private T? Get<T>(Dictionary<string,T> map, JsonNode n) => map.TryGetValue(Key(n),out var v) || map.TryGetValue(Binding(n),out v) ? v : default;
    public Rect? Box(JsonNode node,double w,double h) => UiCatalog.Frame(node,w,h,band);
    // SheetPopup sizes the scroll viewport to the visible stack, measuring longer live text.
    internal double SheetHeight(JsonNode frame,double width,double reference){
        double height=8;
        foreach(var row in frame.Rows("children").Where(Visible)){
            if(Box(row,width,reference) is not {} b)continue;
            if(row.Str("kind")=="Text"&&Get(Actions,row)==null){
                var text=Text(row,Get(Values,row)??row.Str("text"));
                text.Measure(new Size(b.Width,double.PositiveInfinity));
                Heights[Key(row)]=b.Height=Math.Max(b.Height,Math.Ceiling(text.DesiredSize.Height));
            }
            height+=b.Bottom;
        }
        return height;
    }
    public FrameworkElement Render(string id,double w,double h) => Build(catalog.Node(document,id) ?? throw new InvalidOperationException("Missing shared UI node: "+id),w,h);
    public FrameworkElement Build(JsonNode n,double w,double h,bool inStack=false)
    {
        var id=Key(n); var binding=Binding(n); var selected=Selected.Contains(id)||Selected.Contains(binding); var state = selected ? n.At("states").At("Selected") ?? n : n;
        if(selected && n.At("states").At("Selected")==null){state=n.DeepClone();state["fill"]="#564023";state["stroke"]="#EBB953";state["line"]=2;state["ink"]="#FFF1C4";}
        FrameworkElement inner;
        if (Get(Factories,n) is { } factory) inner=factory(w,h);
        else if (Get(Controls,n) is { } control)
        {
            inner=control;
            if (control is Button b) StyleButton(b,state);
            else if (control is TextBox or PasswordBox)
            {
                var c=(Control)control; c.FontSize=n.Num("font",15); c.Background=Brushes.Transparent; c.BorderThickness=new Thickness(0); c.Padding=new Thickness(14,0,14,0); c.VerticalContentAlignment=VerticalAlignment.Center;
                var hintText=Get(Values,n)??n.Str("text"); System.Windows.Automation.AutomationProperties.SetName(c,hintText);
                c.ToolTip=hintText;
                // Android's editor field text is the input hint, not a separate label.
                var hint=new TextBlock { Text=hintText, FontSize=n.Num("font",15), Foreground=UiCatalog.Brush(n,"ink","#BDCBE0"), Margin=new Thickness(14,0,14,0), VerticalAlignment=VerticalAlignment.Center, IsHitTestVisible=false };
                void UpdateHint()=>hint.Visibility=(c is TextBox t ? t.Text.Length==0 : ((PasswordBox)c).Password.Length==0)?Visibility.Visible:Visibility.Collapsed;
                if(c is TextBox tb)tb.TextChanged+=(_,_)=>UpdateHint();else ((PasswordBox)c).PasswordChanged+=(_,_)=>UpdateHint();UpdateHint();
                var input=new Grid();input.Children.Add(c);input.Children.Add(hint);inner=input;
            }
        }
        else if(n.Str("kind")=="Text")
        {
            var value=Get(Values,n);
            var text=value ?? n.Str("text").Replace("{value}","");
            var label=Text(n,text);
            if(document=="Character.editor.json"&&(id=="sheetTitle"||id.StartsWith("eqValue")||id.StartsWith("eqName"))){
                label.TextWrapping=TextWrapping.NoWrap;
                label.TextTrimming=TextTrimming.CharacterEllipsis;
            }
            if(document=="Npcs.editor.json")MoneyLabel(label,binding,text,w);
            if(selected&&binding.StartsWith("security."))label.Foreground=UiCatalog.Brush(state,"ink","#FFFFFF");
            inner=label;
            if(document=="Crafting.editor.json"){
                label.FontWeight=n.Bool("bold",true)?FontWeights.Bold:FontWeights.Normal;
                if(!IsBody(id)){
                    label.TextWrapping=TextWrapping.NoWrap;
                    label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                    if(label.DesiredSize.Width>w&&label.FontSize>9)
                        label.FontSize=Math.Max(9,Math.Floor(label.FontSize*(w-8)/Math.Max(1,label.DesiredSize.Width-6)));
                }
            }
            if(BoundPage){
                label.FontWeight=n.Bool("bold",true)?FontWeights.Bold:FontWeights.Normal;
                label.Margin=PagePadding(id,inStack,Get(Actions,n)!=null);
                if(binding.Contains(".tellInfo.")||(!inStack&&!IsBody(id))){
                    label.TextWrapping=TextWrapping.NoWrap;
                    if(!binding.Contains(".tellInfo.")){
                        label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                        if(label.DesiredSize.Width>w&&label.FontSize>9)
                            label.FontSize=Math.Max(9,Math.Floor(label.FontSize*w/label.DesiredSize.Width));
                    }
                }
            }
            if (Get(Actions,n) is { } action)
            {
                var b=new Button { Content=text, Tag=binding, HorizontalContentAlignment=Align(n), VerticalContentAlignment=VerticalAlignment.Center };
                StyleButton(b,state,!Disabled.Contains(binding));
                if(selected&&binding.StartsWith("security.")){b.FontSize=label.FontSize;b.FontWeight=label.FontWeight;}
                if(document=="Crafting.editor.json"){b.FontWeight=label.FontWeight;b.FontSize=label.FontSize;}
                if(document=="Finder.editor.json"&&inStack){b.Content=label;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;}
                if(BoundPage&&inStack){b.Content=label;b.Padding=new Thickness(0);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;}
                b.Click+=(_,_)=>action(); inner=b;
            }
        }
        else if(n.Str("kind")=="Image")
        {
            var source=Images.ContainsKey(id)?Images[id]:Images.ContainsKey(binding)?Images[binding]:catalog.Graphic(document,n.Str("art"));
            // Crop is clipped to its authored box; no fallback sample art for bound live items.
            inner=new Image { Source=source, Stretch=n.Str("fit") switch {"Crop"=>Stretch.UniformToFill,"Stretch"=>Stretch.Fill,_=>Stretch.Uniform}, ClipToBounds=true };
        }
        else if(n.Str("kind")=="Meter")
        {
            var grid=new Grid(); var ratio=Math.Clamp(Get(Meters,n),0,1);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(ratio,GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1-ratio,GridUnitType.Star) });
            grid.Children.Add(new Border { Background=UiCatalog.Brush(state,"ink","#FFFFFF"),CornerRadius=new CornerRadius(state.Num("radius")) });
            inner=grid;
        }
        else
        {
            var surface=new Canvas { Width=w, Height=h, ClipToBounds=true };
            var stack=n.Str("flow")=="stack";
            var offset=0d; var max=0d;
            var children=Get(Collections,n)?.Invoke() ?? n.Rows("children");
            foreach(var child in children)
            {
                if(!Visible(child) || Box(child,w,h) is not { } box) continue;
                if(Heights.TryGetValue(Key(child),out var height)) box.Height=height;
                // The Android tile remains square when a short window compresses the row.
                if(document=="Character.editor.json" && id.StartsWith("equipment") &&
                    (Key(child).StartsWith("gearArt")||Key(child).StartsWith("eqIcon"))){
                    double size=Math.Min(box.Width,box.Height);
                    box=new Rect(box.X+(box.Width-size)/2,box.Y+(box.Height-size)/2,size,size);
                }
                if(stack) box.Y+=offset;
                if(BoundPage&&stack&&child.Str("kind")=="Text"&&Get(Controls,child)==null&&!Heights.ContainsKey(Key(child))){
                    var measure=Text(child,Get(Values,child)??child.Str("text").Replace("{value}",""));
                    measure.FontWeight=child.Bool("bold",true)?FontWeights.Bold:FontWeights.Normal;
                    measure.Margin=PagePadding(Key(child),true,Get(Actions,child)!=null);
                    measure.Measure(new Size(box.Width,double.PositiveInfinity));
                    box.Height=Math.Max(box.Height,Math.Ceiling(measure.DesiredSize.Height));
                }
                var scope=RowScopes.GetValueOrDefault(child)??ChildDocuments.GetValueOrDefault(Key(child))??this;
                if(stack&&RowScopes.ContainsKey(child)&&child.Str("kind")=="Text"){
                    var label=Text(child,scope.Get(scope.Values,child)??child.Str("text"));
                    label.Measure(new Size(Math.Max(1,box.Width-12),double.PositiveInfinity));
                    box.Height=Math.Max(box.Height,Math.Ceiling(label.DesiredSize.Height)+12);
                }
                var element=scope.Build(child,box.Width,box.Height,stack);
                Put(surface,element,box); max=Math.Max(max,box.Bottom);
                if(stack) offset=Math.Max(offset,box.Bottom);
            }
            if(stack&&!(InlineStacks&&inStack))
            {
                surface.Height=Math.Max(h,max+8);
                inner=new ScrollViewer { Content=surface, VerticalScrollBarVisibility=ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, PanningMode=PanningMode.VerticalOnly, Height=h, Width=w };
                if(BoundPage||InlineStacks||id=="secBody"||document is "Adventurers.editor.json" or "Progress.editor.json")PageScroll=(ScrollViewer)inner;
            }
            else inner=surface;
        }
        if(inner is Button discard && catalog.DiscardGraphic(document,n) is {} icon)
        {
            // Same geometry as the editor's discard-action adornment. Keep
            // the native button, binding, click handler and enabled state.
            var label=Get(Values,n)??discard.Content as string??n.Str("text");
            var side=Math.Max(0,Math.Min(22,Math.Min(w*.28,h-4)));
            var content=new Grid{Margin=new Thickness(5,0,5,0),IsHitTestVisible=false};
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(side+4)});
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            content.Children.Add(new Image{Source=icon,Width=side,Height=side,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Tag="discard.icon"});
            var caption=Text(n,label);caption.Margin=new Thickness(0);Grid.SetColumn(caption,1);content.Children.Add(caption);
            discard.Content=content;discard.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(discard,label);
        }
        if((document is "Combat.layout.json" or "Notices.editor.json" or "AccountPrompts.editor.json"||binding.StartsWith("social.shortcutTitle."))&&inner is TextBlock captionText)captionText.ToolTip=null;
        if(document is "Social.editor.json" or "Guild.editor.json" or "WorldHud.editor.json" or "Npcs.editor.json"){
            if(inner is TextBlock textView)textView.ToolTip=null;
            if((document is "Social.editor.json" or "Guild.editor.json")&&n.Str("kind")=="Text"&&n.Bool("bold",true)){
                if(inner is TextBlock label)label.FontWeight=FontWeights.Bold;
                if(inner is Button action)action.FontWeight=FontWeights.Bold;
            }
        }
        if(inner is not Button && inner is not PasswordField)
        {
            // Android's drawable stroke is an overlay, not layout padding.
            var grid=new Grid { ClipToBounds=true };
            grid.Children.Add(new Border { Background=UiCatalog.Brush(state,"fill","#00000000"), CornerRadius=new CornerRadius(state.Num("radius")), IsHitTestVisible=false });
            if(document=="Character.editor.json" && id is "sheetScene" or "sheetShade" or "sheetStage")
                inner.Clip=new RectangleGeometry(new Rect(0,0,w,h),state.Num("radius"),state.Num("radius"));
            grid.Children.Add(inner);
            grid.Children.Add(new Border { BorderBrush=UiCatalog.Brush(state,"stroke","#FFFFFF"), BorderThickness=new Thickness(state.Num("line")), CornerRadius=new CornerRadius(state.Num("radius")), IsHitTestVisible=false });
            inner=grid;
        }
        if (n.Str("kind")!="Text" && Get(Actions,n) is { } click)
        {
            var b=new Button { Content=inner, Tag=binding, Background=Brushes.Transparent, BorderThickness=new Thickness(0), Padding=new Thickness(0), Margin=new Thickness(0), MinHeight=0, HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch };
            if(document is "Progress.editor.json" or "WorldHud.editor.json" or "Social.editor.json" or "Guild.editor.json" or "AuctionHouse.editor.json" or "Crafting.editor.json" or "Projects.editor.json")b.Template=RowTemplate();
            b.Click+=(_,_)=>click(); inner=b;
        }
        inner.Width=w; inner.Height=h; inner.Opacity=Math.Clamp(state.Num("opacity",1),0,1);
        if(Disabled.Contains(binding)){inner.IsEnabled=false;inner.Opacity=.48;}
        if(inner.Tag==null) inner.Tag=binding;
        UiAudit.Mark(inner,document,n,Get(Factories,n)!=null?"factory":Get(Controls,n)!=null?"control":Get(Collections,n)!=null?"collection":"shared");
        Elements[id]=inner;
        return inner;
    }
    static bool IsBody(string id)=>id.EndsWith("Body")||id.Contains("Body.runtime.");
    Thickness PagePadding(string id,bool stack,bool action){
        if(stack&&document=="Guild.editor.json"&&IsBody(id))return new Thickness(6,8,6,8);
        return stack&&action?new Thickness(9):new Thickness(0);
    }
    public static void Put(Canvas surface,FrameworkElement element,Rect box)
    { element.Width=box.Width;element.Height=box.Height;Canvas.SetLeft(element,box.X);Canvas.SetTop(element,box.Y);surface.Children.Add(element); }
    public static HorizontalAlignment Align(JsonNode n)=>n.Str("align") switch {"Left"=>HorizontalAlignment.Left,"Right"=>HorizontalAlignment.Right,_=>HorizontalAlignment.Center};
    public static TextBlock Text(JsonNode n,string text)=>new()
    {
        Text=text, FontSize=n.Num("font",12), FontWeight=n.Bool("bold")?FontWeights.Bold:FontWeights.Normal, Foreground=UiCatalog.Brush(n,"ink","#FFFFFF"),
        TextAlignment=n.Str("align") switch {"Left"=>TextAlignment.Left,"Right"=>TextAlignment.Right,_=>TextAlignment.Center},
        VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis, TextWrapping=TextWrapping.Wrap, ToolTip=text, Margin=new Thickness(3,0,3,0)
    };
    internal static ControlTemplate RowTemplate(){
        var surface=new FrameworkElementFactory(typeof(Grid));
        surface.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var focus=new FrameworkElementFactory(typeof(Border),"rowFocus");
        focus.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
        focus.SetValue(UIElement.IsHitTestVisibleProperty,false);
        surface.AppendChild(focus);
        var template=new ControlTemplate(typeof(Button)){VisualTree=surface};
        foreach(var (property,brush) in new[]{(UIElement.IsKeyboardFocusedProperty,"#F3B94D"),(Button.IsPressedProperty,"#FFCB60")}){
            var trigger=new Trigger{Property=property,Value=true};
            trigger.Setters.Add(new Setter(Border.BorderBrushProperty,UiCatalog.Brush(null,"",brush),"rowFocus"));
            trigger.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(2),"rowFocus"));
            template.Triggers.Add(trigger);
        }
        return template;
    }
    public static void StyleButton(Button b,JsonNode n,bool dimDisabled=true)
    {
        b.Margin=new Thickness(0); b.Padding=new Thickness(3,0,3,0); b.MinHeight=0;
        b.FontSize=n.Num("font",12);b.FontWeight=n.Bool("bold")?FontWeights.Bold:FontWeights.Normal;
        b.Foreground=UiCatalog.Brush(n,"ink","#FFFFFF");b.Background=UiCatalog.Brush(n,"fill","#00000000");b.BorderBrush=UiCatalog.Brush(n,"stroke","#FFFFFF");b.BorderThickness=new Thickness(n.Num("line"));
        b.HorizontalContentAlignment=Align(n); b.VerticalContentAlignment=VerticalAlignment.Center;
        var border=new FrameworkElementFactory(typeof(Border),"EditorButtonSurface");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(n.Num("radius")));
        border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
        border.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=new(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
        border.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=new(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
        border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty,new System.Windows.Data.Binding("HorizontalContentAlignment"){RelativeSource=new(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);
        var template=new ControlTemplate(typeof(Button)){VisualTree=border};
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.55,"EditorButtonSurface"));if(dimDisabled)template.Triggers.Add(disabled);
        b.Template=template;
    }
}

