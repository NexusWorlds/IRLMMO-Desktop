using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private sealed partial class ChatSession
    {
        private sealed record Preferences(double? X,double? Y,double Width,double Height,bool Collapsed,string[] Channels,bool Time);
        private static readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop","chat.json");
        readonly Border frame=new(){ClipToBounds=true,BorderThickness=new Thickness(1),Padding=new Thickness(4)};
        readonly DockPanel layout=new();
        readonly StackPanel lines=new();
        readonly ScrollViewer scroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly TextBox input=new(){Background=UiCatalog.Brush(null,"","#151D24"),Foreground=Brushes.White,CaretBrush=Brushes.White,Padding=new Thickness(5),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
        readonly TextBlock latest=new(){TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        readonly Grid head=new(){Height=38};
        readonly DockPanel compose=new(){Height=34};
        readonly Thumb grip=new(){Width=23,Height=25,Cursor=Cursors.SizeNWSE,VerticalAlignment=VerticalAlignment.Bottom};
        readonly Popup channelPicker=new(){Placement=PlacementMode.Top,StaysOpen=false,AllowsTransparency=true,PopupAnimation=PopupAnimation.Fade};
        readonly Button select=new(),expand=new(),minimize=new(),filters=new();
        HashSet<string> shown=ChatProtocol.Channels.Keys.ToHashSet();
        bool collapsed,full,timestamps=true;
        double? x,y;
        double width,height;
        FrameworkElement? prompt;
        string lastRender="";
        JsonNode Skin=>owner.catalog.Node("WorldHud.editor.json","hud_chat")!;
        void Save(){
            if(owner.layoutPreferences==null||owner.preview)return;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file,JsonSerializer.Serialize(new Preferences(x,y,width,height,collapsed,shown.ToArray(),timestamps)));
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        }
        void Style(Button b,string caption,Action click){
            SharedUi.StyleButton(b,Skin);b.HorizontalContentAlignment=HorizontalAlignment.Center;
            b.Content=caption;b.Margin=new Thickness(1);b.MinHeight=0;b.Padding=new Thickness(4,0,4,0);b.FontSize=12;
            b.Foreground=Brushes.Wheat;b.Background=UiCatalog.Brush(null,"","#392F20");
            b.BorderBrush=UiCatalog.Brush(Skin,"stroke","#B38A4B");b.BorderThickness=new Thickness(1);
            b.Click+=(_,_)=>{owner.audio.Play("SELECT");click();};
        }
        static FrameworkElement Chevron(bool up){
            return new System.Windows.Shapes.Path{Data=Geometry.Parse(up?"M 1 10 L 9 2 L 17 10":"M 1 2 L 9 10 L 17 2"),
                Stroke=Brushes.Wheat,StrokeThickness=2.6,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                Width=19,Height=13,IsHitTestVisible=false};
        }
        void StyleGrip(){
            var backdrop=new FrameworkElementFactory(typeof(Grid));
            backdrop.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
            var strokes=new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            strokes.SetValue(System.Windows.Shapes.Path.DataProperty,Geometry.Parse("M 5 20 L 19 6 M 11 20 L 19 12 M 17 20 L 19 18"));
            strokes.SetValue(System.Windows.Shapes.Shape.StrokeProperty,Brushes.Wheat);
            strokes.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty,1.8);
            strokes.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty,PenLineCap.Round);
            strokes.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty,PenLineCap.Round);
            backdrop.AppendChild(strokes);grip.Template=new ControlTemplate(typeof(Thumb)){VisualTree=backdrop};
            System.Windows.Automation.AutomationProperties.SetName(grip,"Resize chat");
        }
        internal void Build(){
            StyleGrip();
            if(owner.preview)caps=new JsonObject{["localAvailable"]=true,["tellAvailable"]=true,["regionalAvailable"]=true};
            if(!owner.preview&&owner.layoutPreferences!=null)try{
                if(JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file)) is {Channels:not null} p){
                    x=p.X;y=p.Y;width=p.Width;height=p.Height;collapsed=p.Collapsed;shown=p.Channels.ToHashSet();timestamps=p.Time;
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){}
            UiAudit.Mark(frame,"WorldHud.editor.json",Skin,"control");
            frame.Background=UiCatalog.Brush(Skin,"fill","#EC1E1C18");frame.BorderBrush=UiCatalog.Brush(Skin,"stroke","#B38A4B");frame.CornerRadius=new(Skin.Num("radius",10));
            frame.Child=layout;owner.hud!.Children.Add(frame);Panel.SetZIndex(frame,2);
            Style(expand,"↑",()=>{full=!full;collapsed=false;Resize();});
            Style(minimize,"↓",()=>{collapsed=!collapsed;full=false;Resize();Save();});
            Style(filters,"Filter",Filter);
            var drag=new TextBlock{Text="━━",Foreground=Brushes.Wheat,Background=Brushes.Transparent,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Stretch,Padding=new Thickness(0,9,0,0),Cursor=Cursors.SizeAll};
            Point start=default;double left=0,top=0;
            drag.MouseLeftButtonDown+=(_,e)=>{if(full||collapsed)return;start=e.GetPosition(owner.hud);left=Canvas.GetLeft(frame);top=Canvas.GetTop(frame);drag.CaptureMouse();e.Handled=true;};
            drag.MouseMove+=(_,e)=>{if(!drag.IsMouseCaptured)return;var d=e.GetPosition(owner.hud)-start;x=left+d.X;y=top+d.Y;Position();};
            drag.MouseLeftButtonUp+=(_,_)=>{drag.ReleaseMouseCapture();Save();};
            foreach(var c in new FrameworkElement[]{expand,drag,filters,minimize}){
                head.ColumnDefinitions.Add(new ColumnDefinition{Width=c==drag?new GridLength(1,GridUnitType.Star):new GridLength(c==filters?53:39)});
                Grid.SetColumn(c,head.Children.Count);head.Children.Add(c);
            }
            Grid.SetColumn(latest,1);Grid.SetColumnSpan(latest,2);head.Children.Add(latest);
            latest.MouseLeftButtonUp+=(_,_)=>{collapsed=false;Resize();Save();};
            DockPanel.SetDock(head,Dock.Top);layout.Children.Add(head);
            Style(select,"Local",()=>Channels());select.MaxWidth=92;select.ClipToBounds=true;compose.Children.Add(select);
            var send=new Button();Style(send,"Send",()=>_=Send());DockPanel.SetDock(send,Dock.Right);
            DockPanel.SetDock(grip,Dock.Right);compose.Children.Add(grip);compose.Children.Add(send);compose.Children.Add(input);
            grip.DragDelta+=(_,e)=>{width=Math.Clamp(frame.Width+e.HorizontalChange,190,420);height=Math.Clamp(frame.Height+e.VerticalChange,120,420);Position();};
            grip.DragCompleted+=(_,_)=>Save();
            input.TextWrapping=TextWrapping.Wrap;input.GotKeyboardFocus+=(_,_)=>owner.held.Clear();
            input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(e.IsRepeat)return;if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){int index=input.SelectionStart;input.SelectedText="\n";input.CaretIndex=index+1;}else _=Send();}else if(e.Key==Key.Escape){owner.Focus();e.Handled=true;}};
            DockPanel.SetDock(compose,Dock.Bottom);layout.Children.Add(compose);scroll.Content=lines;layout.Children.Add(scroll);
            Changed();Resize();
        }
        internal void Suspend(){channelPicker.IsOpen=false;ClosePrompt();if(full)CloseReader();}
        internal void BeginTyping(){if(collapsed){collapsed=false;Resize();}input.Focus();Keyboard.Focus(input);}
        internal bool CloseReader(){
            if(channelPicker.IsOpen){channelPicker.IsOpen=false;return true;}
            if(prompt!=null){ClosePrompt();return true;}
            if(!full)return false;
            full=false;Resize();return true;
        }
        void Resize(){
            expand.Content=Chevron(!full);minimize.Content=Chevron(collapsed);
            System.Windows.Automation.AutomationProperties.SetName(expand,full?"Restore chat":"Expand chat");
            System.Windows.Automation.AutomationProperties.SetName(minimize,collapsed?"Show chat":"Minimize chat");
            channelPicker.IsOpen=false;
            filters.Visibility=head.Children[1].Visibility=scroll.Visibility=compose.Visibility=collapsed?Visibility.Collapsed:Visibility.Visible;
            latest.Visibility=collapsed?Visibility.Visible:Visibility.Collapsed;grip.Visibility=full?Visibility.Collapsed:Visibility.Visible;
            if(full&&frame.Parent==owner.hud){
                owner.hud!.Children.Remove(frame);owner.root.Children.Add(frame);
            }else if(!full&&frame.Parent==owner.root){
                owner.root.Children.Remove(frame);owner.hud!.Children.Add(frame);
            }
            Panel.SetZIndex(frame,full?15:2);
            Position();RenderLines();
        }
        internal void Position(){
            double w=owner.root.ActualWidth,h=owner.root.ActualHeight;
            if(w<190||h<120||DesktopHudFrame(owner.catalog,"hud_chat",w,h) is not {} box)return;
            if(width==0)width=Math.Clamp(Math.Max(240,box.Width),190,420);
            if(height==0)height=Math.Clamp(Math.Max(154,box.Height),120,420);
            frame.Width=full?w-24:Math.Clamp(width,190,Math.Min(w,420));
            frame.Height=full?h-24:collapsed?48:Math.Clamp(height,120,Math.Min(h,420));
            double goldTop=DesktopHudFrame(owner.catalog,"hud_gold",w,h)?.Top??h-96;
            Canvas.SetLeft(frame,full?12:Math.Clamp(collapsed?w-frame.Width-12:x??w-frame.Width-12,0,w-frame.Width));
            Canvas.SetTop(frame,full?12:Math.Clamp((collapsed?null:y)??goldTop-frame.Height-8,0,h-frame.Height));
        }
        void Select(string key){channel=key;userSelected=true;UpdateLabel();}
        void UpdateLabel(){
            select.Content=channel=="tell"&&target!=null?"@"+target.Name:channel=="local"?"Say":ChatProtocol.Channels[channel].Title;
            if(channel=="tell"&&target!=null)select.Content=new TextBlock{Text="@"+target.Name,MaxWidth=82,TextTrimming=TextTrimming.CharacterEllipsis};
            select.Foreground=UiCatalog.Brush(null,"",ChatProtocol.Channels[channel].Ink);
            filters.Content=shown.Count==8?"Filter":"Filter •";
        }
        void Channels(bool show=true){
            if(sending)return;
            if(channelPicker.IsOpen){channelPicker.IsOpen=false;return;}
            if(available.Length==0){Status("No send channels available.");return;}
            var menu=new StackPanel{Width=204};
            foreach(var key in available){
                var spec=ChatProtocol.Channels[key];
                string caption=key=="tell"&&target!=null?"Tell "+target.Name:key=="regional"?caps.Str("regionalDisplayName","Regional"):spec.Title;
                var row=new Button{Height=38,Cursor=Cursors.Hand};
                Style(row,caption,()=>{
                    channelPicker.IsOpen=false;
                    if(key=="tell"&&target==null){CloseReader();owner.OpenSocial("Private messages");return;}
                    Select(key);BeginTyping();
                });
                var active=key==channel;
                var ink=UiCatalog.Brush(null,"",spec.Ink);
                var contents=new DockPanel{Width=182,LastChildFill=true};
                contents.Children.Add(new TextBlock{Width=25,Text=active?"\u2713":"\u25CF",Foreground=active?Brushes.Wheat:ink,FontSize=active?17:10,VerticalAlignment=VerticalAlignment.Center});
                contents.Children.Add(new TextBlock{Text=caption,Foreground=ink,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,FontSize=14,FontWeight=FontWeights.SemiBold});
                row.Content=contents;
                var normal=UiCatalog.Brush(null,"",active?"#493B25":"#201E1B");
                row.Background=normal;row.BorderBrush=active?Brushes.Goldenrod:Brushes.Transparent;
                row.MouseEnter+=(_,_)=>row.Background=UiCatalog.Brush(null,"","#57472F");
                row.MouseLeave+=(_,_)=>row.Background=normal;
                System.Windows.Automation.AutomationProperties.SetName(row,caption);menu.Children.Add(row);
            }
            channelPicker.Child=new Border{Background=UiCatalog.Brush(null,"","#191916"),BorderThickness=new Thickness(1),BorderBrush=UiCatalog.Brush(Skin,"stroke","#B38A4B"),Padding=new Thickness(5),CornerRadius=new CornerRadius(10),Child=menu};
            channelPicker.PlacementTarget=select;if(show)channelPicker.IsOpen=true;
        }
        void ClosePrompt(){if(prompt!=null)owner.root.Children.Remove(prompt);prompt=null;}
        void Filter(){
            ClosePrompt();const string doc="SocialPrompts.editor.json";
            var node=owner.catalog.Node(doc,"ui1155")!.DeepClone();
            var ui=new SharedUi(owner.catalog,doc,"Phone",node.Str("when"));
            var list=new StackPanel();var checks=new Dictionary<string,CheckBox>();
            var all=new Button{Height=32};Style(all,"Show all",()=>{foreach(var c in checks.Values)c.IsChecked=true;});list.Children.Add(all);
            foreach(var (k,spec) in ChatProtocol.Channels){
                var row=new DockPanel{Height=35};var only=new Button{Width=68};
                Style(only,"Only",()=>{foreach(var pair in checks)pair.Value.IsChecked=pair.Key==k;});
                DockPanel.SetDock(only,Dock.Right);row.Children.Add(only);
                var check=new CheckBox{Content=spec.Title,IsChecked=shown.Contains(k),Foreground=UiCatalog.Brush(null,"",spec.Ink),VerticalAlignment=VerticalAlignment.Center};
                checks[k]=check;row.Children.Add(check);list.Children.Add(row);
            }
            var time=new CheckBox{Content="Show timestamps",Foreground=Brushes.White,IsChecked=timestamps,Margin=new Thickness(0,9,0,0)};list.Children.Add(time);
            foreach(var child in node.Rows("children")){
                if(child.Str("binding")=="ui.custom")child["h"]=350;
                if(child.Str("binding") is "ui.negative" or "ui.positive")child["y"]=488;
            }
            ui.Values["ui.title"]="Filter chat";ui.Values["ui.message"]="Filters only change what you see. Choose where to send beside the message box.";
            ui.Factories["ui.custom"]=(_,_)=>list;ui.Values["ui.negative"]="Cancel";ui.Actions["ui.negative"]=ClosePrompt;
            ui.Values["ui.positive"]="Apply";ui.Actions["ui.positive"]=()=>{shown=checks.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToHashSet();timestamps=time.IsChecked==true;ClosePrompt();Save();UpdateLabel();RenderLines();};
            var shade=new Grid{Background=UiCatalog.Brush(null,"","#77000000")};
            shade.Children.Add(new Viewbox{Child=ui.Build(node,410,552),StretchDirection=StretchDirection.DownOnly});prompt=shade;owner.root.Children.Add(shade);Panel.SetZIndex(shade,1500);
        }
        private void RenderLines(){
            if(!Live)return;
            var visible=history.Values.Where(m=>shown.Contains(m.Channel)&&!Hidden(m.Sender)).OrderBy(m=>m.At).TakeLast(full?300:100).ToArray();
            string key=$"{timestamps}/{full}/{collapsed}/{owner.socialState.At("settings").Bool("clientBadWordFilterEnabled",true)}/{shown.Count}/"+string.Join('|',visible.Select(m=>m.GetHashCode()));
            if(lastRender==key)return;lastRender=key;
            bool follow=scroll.ScrollableHeight-scroll.VerticalOffset<5;
            lines.Children.Clear();latest.Text=shown.Count==0?"No channels":"Chat";latest.Foreground=Brushes.Wheat;
            foreach(var m in visible){
                var style=ChatProtocol.Channels[m.Channel];
                var ink=UiCatalog.Brush(null,"",style.Ink);
                string sender=m.Sender!=""&&m.Sender==owner.MyCharacterId?"You":Clean(m.Name);
                if(m.Channel=="tell"&&m.Sender==owner.MyCharacterId&&m.Conversation!=""){
                    var other=Conversations.FirstOrDefault(t=>t.Str("conversationId")==m.Conversation).Str("counterpartDisplayName");
                    if(other==""&&target?.Conversation==m.Conversation)other=target.Name;
                    if(other!="")sender="You to "+Clean(other);
                }
                string text=m.Removed?"Message removed":Clean(m.Text);
                latest.Text=(sender!=""?sender+"  ":"")+text;latest.Foreground=ink;
                if(collapsed)continue;
                var line=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=ink,FontSize=full?17:12,Margin=new Thickness(4,2,4,2)};
                if(timestamps)line.Inlines.Add(new Run(m.At.LocalDateTime.ToString("HH:mm ")){Foreground=Brushes.LightSlateGray});
                line.Inlines.Add(new Run("["+(m.Channel=="local"?"Say":m.Channel=="system"?"System":style.Title)+"] "));
                if(sender!=""){
                    var name=new Run(sender){FontWeight=FontWeights.SemiBold};
                    if(!m.Removed&&!m.Event&&m.Channel!="system"&&m.Sender!=""&&m.Sender!=owner.MyCharacterId){
                        var link=new Hyperlink(name){Foreground=ink};link.Click+=(_,_)=>{CloseReader();owner.ChatActions(m);};line.Inlines.Add(link);
                    }else line.Inlines.Add(name);
                    line.Inlines.Add("  ");
                }
                line.Inlines.Add(text);lines.Children.Add(line);
            }
            if(visible.Length==0)lines.Children.Add(new TextBlock{Text=shown.Count==0?"Choose a channel in Filter.":"No visible messages.",Foreground=Brushes.BurlyWood,Margin=new Thickness(4)});
            if(follow)scroll.ScrollToEnd();
        }
    }
}
