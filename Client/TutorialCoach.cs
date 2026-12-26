using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string CoachDoc="AdventurePrompts.editor.json";
    Canvas? coach;
    Action? coachEscape;
    Action? positionCoach;
    TutorialBook? tutorialBook;
    TutorialBook Book=>tutorialBook??=new(catalog.Document("Tutorials.json"));

    static IEnumerable<FrameworkElement> TutorialParts(DependencyObject? parent){
        if(parent==null)yield break;
        if(parent is FrameworkElement item)yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            foreach(var child in TutorialParts(VisualTreeHelper.GetChild(parent,i)))yield return child;
    }
    Rect? LiveBounds(FrameworkElement? node){
        if(node==null||!root.IsAncestorOf(node)||node.Visibility!=Visibility.Visible||node.ActualWidth<=0||node.ActualHeight<=0)return null;
        Rect b=node.TransformToAncestor(root).TransformBounds(new Rect(node.RenderSize));
        for(DependencyObject? p=node;p!=null&&p!=root;p=VisualTreeHelper.GetParent(p)){
            if(p is not FrameworkElement element)continue;
            if(element.Visibility!=Visibility.Visible)return null;
            if(element.ClipToBounds||element is ScrollViewer)
                b.Intersect(element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize)));
        }
        b.Intersect(new Rect(root.RenderSize));return b.IsEmpty||b.Width<1||b.Height<1?null:b;
    }
    void HideCoach(){
        if(coach!=null)root.Children.Remove(coach);
        coach=null;coachEscape=null;positionCoach=null;
    }
    void ShowCoach(JsonNode page,string title,string message,string next,Action? advance,Action options,Action cancel,
        Func<Rect?> resolve,JsonNode? portrait=null,bool training=false){
        HideCoach();held.Clear();CloseHudMenu(false);
        var overlay=coach=new Canvas{ClipToBounds=true};
        coachEscape=cancel;Panel.SetZIndex(overlay,training?2050:1590);root.Children.Add(overlay);
        var visual=page.At("layout");
        var template=catalog.Node(CoachDoc,"trainingCoachOverlay")!.DeepClone();
        JsonNode Find(string id)=>template.Rows("children").Single(n=>n.Str("id")==id);
        var card=Find("trainingCoachFrame");var highlight=Find("trainingFocus");var arrow=Find("trainingArrow");
        var body=card.Rows("children").First(n=>n.Str("binding")=="ui.explanation");
        void Color(JsonNode node,string key,string source){
            var value=visual.Str(source);
            if(System.Text.RegularExpressions.Regex.IsMatch(value,"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$"))node[key]=value;
        }
        Color(template,"fill","dimColor");Color(card,"fill","panelFill");Color(body,"ink","textColor");
        Color(highlight,"stroke","highlightColor");Color(arrow,"ink","highlightColor");
        if(visual.Num("bodyFont") is >=8 and <=40)body["font"]=visual.Num("bodyFont");
        var ui=new SharedUi(catalog,CoachDoc,"Phone",template.Str("when"));
        ui.Values["ui.speaker"]=title;ui.Values["ui.explanation"]=message;
        if(!training)ui.Values["ui.options"]="Skip";
        ui.Actions["ui.options"]=options;
        if(advance!=null){ui.Values["ui.next"]=next;ui.Actions["ui.next"]=advance;}else ui.Hidden.Add("ui.next");
        ui.Controls["ui.portrait"]=new AnimatedAvatar(portrait??map?.Appearance??SpineAvatar.PreviewAppearance,"portrait");
        var text=SharedUi.Text(body,message);text.TextWrapping=TextWrapping.Wrap;
        ui.Controls["ui.explanation"]=new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        // The shared nodes stay independent so the aperture tracks the actual control during reflow.
        template["children"]=new JsonArray();
        Rect? oldTarget=null;Size oldSize=default;FrameworkElement? panel=null;Size oldPanel=default;
        var shade=ui.Build(template,1,1);var focus=ui.Build(highlight,1,1);var pointer=ui.Build(arrow,1,1);
        // SharedUi draws decorative layers without hit testing. Block clicks everywhere
        // except the exact live action cutout, including behind the coach card.
        if(shade is Panel blocker)blocker.Background=Brushes.Transparent;
        focus.IsHitTestVisible=pointer.IsHitTestVisible=false;
        overlay.Children.Add(shade);overlay.Children.Add(focus);overlay.Children.Add(pointer);
        if(advance!=null)overlay.Background=Brushes.Transparent;
        var halo=new DropShadowEffect{Color=((SolidColorBrush)UiCatalog.Brush(highlight,"stroke","#FFE65B")).Color,
            ShadowDepth=0,BlurRadius=12,Opacity=.9};
        if(SystemParameters.ClientAreaAnimation)halo.BeginAnimation(DropShadowEffect.BlurRadiusProperty,
            new DoubleAnimation(6,20,TimeSpan.FromMilliseconds(800)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
        focus.Effect=halo;
        static void Move(FrameworkElement el,Rect b){
            Canvas.SetLeft(el,b.X);Canvas.SetTop(el,b.Y);el.Width=b.Width;el.Height=b.Height;
        }
        void Position(){
            var size=root.RenderSize;double w=size.Width,h=size.Height;if(w<2||h<2)return;
            var target=(advance==null?null:TutorialBook.Box(visual.At("focus"),w,h))??resolve();
            if(size==oldSize&&oldTarget==target)return;
            oldSize=size;oldTarget=target;Move(shade,new Rect(size));
            var preferred=ui.Box(card,w,h)!.Value;
            var textBox=ui.Box(body,preferred.Width,preferred.Height)!.Value;
            if(visual.At("panel")==null&&visual.At("parts").At("explanation")==null){
                text.Measure(new Size(Math.Max(1,textBox.Width-12),double.PositiveInfinity));
                preferred.Height+=Math.Max(0,Math.Ceiling(text.DesiredSize.Height)+6-textBox.Height);
            }
            var r=TutorialBook.Place(w,h,preferred.Width,preferred.Height,target);
            if(TutorialBook.Box(visual.At("panel"),w,h) is {Width:>=180,Height:>=100} manual&&
                (advance!=null||target==null||!manual.IntersectsWith(target.Value)))r=manual;
            if(r.Size!=oldPanel){
                if(panel!=null)overlay.Children.Remove(panel);
                var copy=card.DeepClone();
                foreach(var part in copy.Rows("children")){
                    if(TutorialBook.Box(visual.At("parts").At(part.Str("binding")[3..]),r.Width,r.Height) is not {} box)continue;
                    part["x"]=box.X;part["y"]=box.Y;part["w"]=box.Width;part["h"]=box.Height;
                    foreach(var k in new[]{"wp","hp","ax","ay","rules"})part.AsObject().Remove(k);
                }
                if(panel!=null){
                    ui.Controls["ui.portrait"]=new AnimatedAvatar(portrait??map?.Appearance??SpineAvatar.PreviewAppearance,"portrait");
                    text=SharedUi.Text(body,message);text.TextWrapping=TextWrapping.Wrap;
                    ui.Controls["ui.explanation"]=new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
                }
                panel=ui.Build(copy,r.Width,r.Height);if(panel is Panel surface)surface.Background=Brushes.Transparent;overlay.Children.Add(panel);oldPanel=r.Size;
            }
            Move(panel!,r);
            focus.Visibility=pointer.Visibility=target==null?Visibility.Hidden:Visibility.Visible;
            shade.Clip=null;
            if(target is not {} hit)return;
            var rect=hit;rect.Inflate(3,3);
            Move(focus,rect);
            var radius=highlight.Num("radius");
            shade.Clip=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(size)),
                new RectangleGeometry(advance==null?hit:rect,radius,radius));
            var a=ui.Box(arrow,w,h)!.Value;
            bool above=r.Top<hit.Top;
            Move(pointer,new Rect(hit.X+(hit.Width-a.Width)/2,above?rect.Top-a.Height:rect.Bottom,a.Width,a.Height));
            pointer.RenderTransformOrigin=new(.5,.5);pointer.RenderTransform=new RotateTransform(above?0:180);
        }
        positionCoach=Position;Position();
    }
}
