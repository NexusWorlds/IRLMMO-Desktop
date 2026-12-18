using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class CraftStation
    {
        const string Doc="Crafting.editor.json";
        SharedUi Ui(string scene="Always")=>new(h.catalog,Doc,"Phone",scene);
        JsonNode Node(string id)=>h.catalog.Node(Doc,id)!;
        readonly TranslateTransform offset=new();
        CraftBook.Filter filter=new();
        CraftBook.Entry? selected;
        int quantity;
        ScrollViewer? results;
        static Brush Ink(string color)=>UiCatalog.Brush(null,"",color);
        ImageSource? Art(JsonNode? item)=>item==null?null:h.catalog.Art(IndoorScene.DecorArt(item).Str("key"))??
            h.catalog.Graphic("Inventory.editor.json",item.Str("iconKey"))??h.catalog.Art(item.Int("stackLimit",99)==1?"icon_inventory_fallback_miscellaneous":"icon_inventory_fallback_material");
        static void StyleItem(JsonNode node,JsonNode? item,bool blocked){
            if(item!=null)node["stroke"]=ItemFrameColor(item);
            if(blocked)node["ink"]="#FFB391";
        }
        JsonNode Sample(string parent,string prefix,int i)=>
            Node(parent).Rows("children").FirstOrDefault(n=>n.Str("id")==prefix+i)??Node(prefix+"0");
        Grid Frame(SharedUi ui,string id){
            var shade=Node(id+"Shade");var n=Node(id);var b=ui.Box(n,PhoneW,PhoneH)!.Value;
            var pane=new Grid();
            pane.Children.Add(ui.Build(shade,Math.Max(1,h.root.ActualWidth),Math.Max(1,h.root.ActualHeight)));
            if(id=="batch"){n=n.DeepClone();StyleItem(n.Rows("children").First(c=>c.Str("id")=="outputArt"),selected?.Primary,false);}
            var face=ui.Build(n,b.Width,b.Height);
            var view=new Viewbox{Child=face,StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(b.X,b.Y,b.X,b.Y),RenderTransform=offset};
            pane.Children.Add(view);
            Point? drag=null;
            face.MouseLeftButtonDown+=(_,e)=>{
                var pos=e.GetPosition(face);
                if(pos.Y>58||pos.X>b.Width-75)return;
                drag=e.GetPosition(window);face.CaptureMouse();e.Handled=true;
            };
            face.MouseMove+=(_,e)=>{
                if(!face.IsMouseCaptured||drag==null)return;
                var pos=e.GetPosition(window);var delta=pos-drag.Value;drag=pos;
                double x=Math.Max(0,(window.ActualWidth-b.Width)/2),y=Math.Max(0,(window.ActualHeight-b.Height)/2);
                offset.X=Math.Clamp(offset.X+delta.X,-x,x);offset.Y=Math.Clamp(offset.Y+delta.Y,-y,y);
            };
            face.MouseLeftButtonUp+=(_,_)=>{if(face.IsMouseCaptured)face.ReleaseMouseCapture();};
            return pane;
        }
        void Menu(FrameworkElement anchor,string[] options,Action<string> choose){
            if(busy||options.Length==0)return;
            var p=anchor.TranslatePoint(new Point(),window);
            double width=Math.Min(248,window.ActualWidth-16),below=window.ActualHeight-p.Y-anchor.ActualHeight-8;
            double height=Math.Min(48*options.Length+8,Math.Max(below,p.Y-8));
            var surface=new Canvas{Background=Ink("#55000000")};
            var ui=Ui();var n=Node("book").DeepClone();n["children"]=new JsonArray();
            var rows=new StackPanel();
            void Close(){window.Children.Remove(surface);back=null;}
            foreach(string option in options){
                var row=Ui();row.Values["craft.class"]=option;
                row.Actions["craft.class"]=()=>{Close();choose(option);};
                rows.Children.Add(row.Render("filterClass",width-8,48));
            }
            var card=new Grid();card.Children.Add(ui.Build(n,width,height));
            card.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,Margin=new Thickness(4)});
            SharedUi.Put(surface,card,new Rect(Math.Clamp(p.X+(anchor.ActualWidth-width)/2,8,window.ActualWidth-width-8),
                height<=below?p.Y+anchor.ActualHeight:p.Y-height,width,height));
            surface.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource==surface){Close();e.Handled=true;}};
            Overlay(surface,Close);
        }
        void ShowBook(string? message=null,bool resetScroll=false){
            selected=null;back=null;
            var ui=Ui();var data=book.Data;
            var learned=data.Rows("recipes").FirstOrDefault(r=>r.Bool("isLearned"));
            ui.Values["craft.station"]=data.Str("stationDisplayName",service.Str("displayName","Crafting Station"));
            ui.Values["craft.profession"]="Station tier "+data.Int("stationTier",1)+(learned!=null?"   •   Skill "+learned.Int("characterProfessionLevel"):"");
            ui.Actions["craft.exit"]=h.CloseTradePrompt;
            var search=new TextBox{Text=filter.Query,Foreground=Ink("#FFF4DE"),CaretBrush=Brushes.White};
            ui.Controls["craft.find"]=search;ui.Values["craft.find"]="Search recipes or ingredients";
            ui.Actions["craft.reset"]=()=>{filter=new();ShowBook(resetScroll:true);};
            void Options(string id,string binding,string all,string value,IEnumerable<string> values,Func<string,CraftBook.Filter> update){
                var options=values.Distinct().Prepend(all).ToArray();
                if(value!=""&&!options.Contains(value)){value="";filter=update("");}
                ui.Values[binding]=(value==""?all:value)+"   ▼";
                ui.Actions[binding]=()=>Menu(ui.Elements[id],options,s=>{filter=update(s==all?"":s);ShowBook(resetScroll:true);});
            }
            Options("filterType","craft.type","All types",filter.Type,book.Entries.Select(x=>x.Type),s=>filter with{Type=s});
            Options("filterTier","craft.tier","All tiers",filter.Tier,book.Entries.OrderBy(x=>x.Recipe.Int("recipeTier")).Select(x=>x.Tier),s=>filter with{Tier=s});
            Options("filterClass","craft.class","All classes",filter.Class,book.Entries.SelectMany(x=>x.Classes).Order().Concat(book.Entries.Any(x=>x.Classes.Length==0)?["Shared"]:Array.Empty<string>()),s=>filter with{Class=s});
            foreach(int i in Enumerable.Range(0,3)){
                ui.Actions["craft.tab."+i]=()=>{filter=filter with{Ready=i};ShowBook(resetScroll:true);};
                if(filter.Ready==i)ui.Selected.Add("readyTab"+i);
            }
            var sources=book.Sources;
            ui.Values["craft.source"]=CraftBook.SourceName(book.Source)+(sources.Length>1?"   ▼":"");
            if(sources.Length>1)ui.Actions["craft.source"]=()=>Menu(ui.Elements["source"],sources.Select(CraftBook.SourceName).ToArray(),s=>{
                var key=sources.First(x=>CraftBook.SourceName(x)==s);if(key!=book.Source)_=Load(key);
            });
            var entries=book.Search(filter);
            string Counter()=>$"{entries.Length} / {book.Entries.Length} recipes";
            ui.Values["craft.count"]=Counter();
            double y=resetScroll?0:results?.VerticalOffset??0;
            ui.Factories["recipeList"]=(w,height)=>results=List(entries,w,height,y,message);
            window.Children.Clear();window.Children.Add(Frame(ui,"book"));
            search.TextChanged+=(_,_)=>{
                if(busy||results==null)return;
                filter=filter with{Query=search.Text};entries=book.Search(filter);
                var count=(Grid)ui.Elements["resultCount"];
                count.Children.OfType<TextBlock>().Single().Text=Counter();
                var parent=(Grid)results.Parent;parent.Children.Remove(results);
                results=List(entries,results.Width,results.Height,0,null);parent.Children.Insert(1,results);
            };
        }

        // Mirror Android's adapter. Only instantiate authored rows in or near the viewport.
        ScrollViewer List(CraftBook.Entry[] entries,double width,double height,double scroll,string? message){
            var ui=Ui();var canvas=new Canvas{Width=width,Height=height};
            var viewer=new ScrollViewer{Content=canvas,Width=width,Height=height,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var rows=new List<(Rect Box,JsonNode Template,int Index,bool Group)>();double y=0;
            void Add(string prefix,int i,bool group){
                var n=Sample("recipeList",prefix,i);
                var b=ui.Box(n,width,height)!.Value;b.Y+=y;y=b.Bottom;
                rows.Add((b,n,i,group));
            }
            for(int i=0;i<entries.Length;i++){
                if(i==0||entries[i-1].Type!=entries[i].Type)Add("group",i,true);
                Add("recipeRow",i,false);
            }
            if(rows.Count==0){
                ui.Values["craft.empty"]=message??(book.Entries.Length==0?"No learned recipes at this station.":"No matching recipes. Reset the filters.");
                var b=ui.Box(Node("emptyBody"),width,height)!.Value;
                SharedUi.Put(canvas,ui.Render("emptyBody",b.Width,b.Height),b);return viewer;
            }
            canvas.Height=Math.Max(y,height);scroll=Math.Min(scroll,canvas.Height-height);
            var shown=new Dictionary<int,FrameworkElement>();
            void Fill(double top){
                for(int i=0;i<rows.Count;i++){
                    var (box,n,index,group)=rows[i];
                    if(box.Bottom<top-76||box.Top>top+height+76){
                        if(shown.Remove(i,out var old))canvas.Children.Remove(old);
                        continue;
                    }
                    if(shown.ContainsKey(i))continue;
                    var row=Ui();var entry=entries[index];var r=entry.Recipe;
                    if(group)row.Values[n.Str("binding")]=entry.Type.ToUpperInvariant();
                    else{
                        n=n.DeepClone();var suffix=n.Str("binding").Split('.').Last();
                        row.Images["craft.icon."+suffix]=Art(entry.Primary);
                        row.Values["craft.name."+suffix]=r.Str("name",r.Str("recipeDefinitionId"));
                        row.Values["craft.skill."+suffix]=$"T{r.Int("recipeTier",1)}  ·  {entry.Scope}  ·  Lv {r.Int("requiredProfessionLevel",1)}";
                        row.Values["craft.ready."+suffix]=entry.Reason;
                        foreach(var child in n.Rows("children")){
                            if(child.Str("kind")=="Image")StyleItem(child,entry.Primary,false);
                            if(child.Str("binding")=="craft.ready."+suffix)StyleItem(child,null,entry.Limit==0);
                        }
                        row.Actions[n.Str("binding")]=()=>Detail(entry,1);
                    }
                    SharedUi.Put(canvas,shown[i]=row.Build(n,box.Width,box.Height),box);
                }
            }
            Fill(scroll);viewer.ScrollChanged+=(_,_)=>Fill(viewer.VerticalOffset);viewer.ScrollToVerticalOffset(scroll);
            return viewer;
        }
    }
}
