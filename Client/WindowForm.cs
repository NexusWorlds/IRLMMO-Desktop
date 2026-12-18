using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// WindowBinding.kt uses the current sheet's named roles for runtime rows.
// Keep the search local even when several windows share the same ui.* names.
internal sealed class WindowForm
{
    const string Doc="Windows.editor.json";
    readonly UiCatalog catalog;
    readonly JsonNode root;
    readonly JsonNode[] roles;
    internal WindowForm(UiCatalog catalog,string id){
        this.catalog=catalog;
        root=catalog.Node(Doc,id)??throw new InvalidOperationException("Missing window "+id);
        roles=Walk(root).ToArray();
    }
    static IEnumerable<JsonNode> Walk(JsonNode node){
        yield return node;
        foreach(var child in node.Rows("children"))foreach(var part in Walk(child))yield return part;
    }
    internal JsonNode Part(string role){
        JsonNode? Find(string key)=>roles.FirstOrDefault(n=>n.Str("binding")=="ui."+key||n.Str("id")==key);
        if(Find(role) is {} node)return node;
        string[] fallback=role switch{
            "body" or "detail" or "section" or "status" or "cardTitle"=>["body","detail","status","section"],
            "primary" or "secondary" or "tab" or "selectedTab"=>["secondary","primary","option"],
            _=>[]
        };
        return fallback.Select(Find).FirstOrDefault(n=>n!=null)??throw new InvalidOperationException(root.Str("name")+" lacks "+role);
    }
    internal T Bind<T>(T element,string role,bool row=true) where T:FrameworkElement{
        var n=Part(role);
        if(element is Button b)SharedUi.StyleButton(b,n);
        if(element is Border box){
            box.Background=UiCatalog.Brush(n,"fill","#00000000");
            box.BorderBrush=UiCatalog.Brush(n,"stroke","#00000000");
            box.BorderThickness=new Thickness(n.Num("line"));box.CornerRadius=new(n.Num("radius"));
        }
        if(row){
            element.Margin=new Thickness(0,n.Num("y"),0,0);
            element.MinHeight=Math.Max(0,n.Num("h"));
            if(n.Num("wp")>=95){
                void Fit(double w){
                    if(w<=0||UiCatalog.Frame(n,w,840,"Phone") is not {} r)return;
                    element.Margin=new Thickness(r.X,n.Num("y"),w-r.Right,0);
                    element.MinHeight=r.Height;
                }
                element.Loaded+=(_,_)=>{if(element.Parent is FrameworkElement parent){
                    Fit(parent.ActualWidth);parent.SizeChanged+=(_,e)=>Fit(e.NewSize.Width);
                }};
            }
        }
        if(n.Bool("hidden"))element.Visibility=Visibility.Collapsed;
        element.Opacity=Math.Clamp(n.Num("opacity",1),0,1);
        UiAudit.Mark(element,Doc,n,"role");
        return element;
    }
    internal TextBlock Text(string role,string value,bool row=true)=>Bind(SharedUi.Text(Part(role),value),role,row);
    internal Button Action(string role,string caption,Action run,bool row=true){
        var b=Bind(new Button{Content=caption},role,row);b.Click+=(_,_)=>run();return b;
    }
    internal TextBox Input(StackPanel list,string role,string hint,int max,string value="",bool multiline=false){
        var n=Part(role);var ui=new SharedUi(catalog,Doc,"Phone",root.Str("when"));
        var input=new TextBox{MaxLength=max,Text=value.Length<=max?value:value[..max],AcceptsReturn=multiline,
            TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalScrollBarVisibility=multiline?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,
            Foreground=UiCatalog.Brush(n,"ink","#FFFFFF"),CaretBrush=Brushes.White};
        ui.Controls[n.Str("id")]=input;ui.Values[n.Str("id")]=hint;
        var field=ui.Build(n,1,n.Num("h")*(multiline?3:1));field.Width=double.NaN;
        field.Margin=new Thickness(0,n.Num("y"),0,0);list.Children.Add(field);
        return input;
    }
    internal Border Card(FrameworkElement inside)=>Bind(new Border{Child=inside,Padding=new Thickness(12,8,12,8)},"card");
    internal void ApplyRows(StackPanel list){
        for(int i=0;i<list.Children.Count;i++){
            switch(list.Children[i]){
                case Button b:Bind(b,b.Tag as string??"secondary");break;
                case TextBlock label:
                    var text=Text(label.Tag as string??"body",label.Text);
                    list.Children.RemoveAt(i);list.Children.Insert(i,text);break;
                case TextBox field:
                    var n=Part("input");field.Foreground=UiCatalog.Brush(n,"ink","#FFFFFF");
                    field.FontSize=n.Num("font");field.Background=Brushes.Transparent;field.BorderThickness=new Thickness(0);
                    field.VerticalContentAlignment=VerticalAlignment.Center;
                    list.Children.RemoveAt(i);list.Children.Insert(i,Bind(new Border{Child=field},"input"));break;
            }
        }
    }
}
