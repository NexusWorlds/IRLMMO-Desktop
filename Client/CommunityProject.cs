using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed partial class DungeonMap
{
    internal readonly ProjectArt Project=new();
}

internal sealed partial class ProjectArt
{
    internal JsonNode? State;
    internal Rect Hit=Rect.Empty;
    internal JsonNode? Focus;
    internal long FocusStart;
    internal string? Watching,Completed;
    internal double Elapsed;
    long previous;
    bool sounded;
    int target,from;
    double Duration=>target==100?20:6;
    static readonly Lazy<(JsonNode Row,BitmapSource Image)[]> Art=new(()=>{
        var cache=new Dictionary<string,BitmapSource>();
        return JsonNode.Parse(ClientData.Text("project/layers.dat"))!.AsArray().Select(node=>{
            var row=node!;
            string name=row[0]!.GetValue<string>();
            if(!cache.TryGetValue(name,out var art)){
                using var stream=new MemoryStream(ClientData.Bytes("project/"+name+".png"));
                art=BitmapDecoder.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                if(row.AsArray().Count==10)art=new CroppedBitmap(art,new Int32Rect(row[6]!.GetValue<int>(),row[7]!.GetValue<int>(),row[8]!.GetValue<int>(),row[9]!.GetValue<int>()));
                art.Freeze();cache[name]=art;
            }
            return (row,art);
        }).ToArray();
    });
    internal void Update(JsonNode? state){
        State=state;
        if(state==null){Hit=Rect.Empty;Watching=null;return;}
        var id=state.Str("edition");
        if(state.Bool("watch")&&Completed!=id&&Watching==null){
            target=state.Int("stage");from=state.Int("previous");Watching=id;Elapsed=0;previous=0;sounded=false;
        }
    }
    internal bool Blocks(int x,int y){
        if(State?.At("site") is not {} site)return false;
        int left=site.Int("left"),top=site.Int("top");
        return x>=left&&y>=top&&x<left+site.Int("baseWidth")&&y<top+site.Int("baseHeight");
    }
    internal void World(DrawingContext dc,Point origin,double tile){
        Hit=Rect.Empty;ParcelHit=Rect.Empty;
        if(State?.At("site") is not {} site)return;
        var w=site.Int("width")*tile*site.Int("scale")/100;
        var x=origin.X+(site.Int("x")+site.Int("width")*.5)*tile-w/2;
        var y=origin.Y+(site.Int("y")+site.Int("height")-site.Int("lift"))*tile-1.29*w;
        if(Watching==null)Hit=new Rect(x,y,w,w*1.29);
        Tree(dc,x,y,w,Watching==null?State.Int("stage"):from,Environment.TickCount64/1000d,false);
        Parcel(dc,x,y+1.29*w,w);
    }
    internal void Tick(bool active,Action sound,Func<string,bool> ack){
        if(Watching is not {} id)return;
        var now=Environment.TickCount64;
        if(active&&previous!=0)Elapsed+=Math.Clamp(now-previous,0,125)/1000d;
        previous=active?now:0;
        if(Elapsed>=(target==100?12:3)&&!sounded){sounded=true;sound();}
        if(Elapsed>=Duration&&ack(id)){Completed=id;Watching=null;}
    }
    internal int Moment(){
        if(target==100)return Elapsed<3?from:Elapsed<7?Math.Max(from,50):Elapsed<12?75:100;
        int[] steps=[10,25,50,75];
        var show=steps.Where(x=>x>from&&x<=target).ToArray();
        if(Elapsed<1.5||show.Length==0)return from;
        return show[Math.Clamp((int)((Elapsed-1.5)*show.Length/2.5),0,show.Length-1)];
    }
    internal void Ceremony(DrawingContext dc,double width,double height,DungeonMap map,Point origin,double tile,double zoom,double dpi){
        if(State?.At("site") is not {} site)return;
        if(Focus!=null){
            double time=Math.Clamp((Environment.TickCount64-FocusStart)/760d,0,1),p=time*time*(3-2*time);
            double span=site.Int("width")*site.Int("scale")*.01;
            double scale=Focus.Int("giftScale",100)*.0032;
            double tw=tile*span*(1-p)+Math.Min(width,height)*.33/scale*p,unit=tw/span;
            double center=site.Int("x")+site.Int("width")*.5,bottom=site.Int("y")+site.Int("height")-site.Int("lift");
            double offset=Focus.Int("giftOffset")*.01*tw,d=tw*scale;
            double left=origin.X*zoom*(1-p)+(width*.5-center*unit-offset)*p;
            double top=origin.Y*zoom*(1-p)+(height*.5-bottom*unit+d*.34)*p;
            dc.PushOpacity(Math.Min(1,p*4));
            dc.DrawRectangle(Brushes.MidnightBlue,null,new Rect(0,0,width,height));
            map.DrawTerrain(dc,new(left,top),unit,width,height,dpi);
            double x=left+center*unit,y=top+bottom*unit;
            Tree(dc,x-tw/2,y-1.29*tw,tw,100,time,false);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(115*p),8,21,36)),null,new(0,0,width,height));
            dc.DrawImage(Sprite(Focus.Str("parcel","gifts")),new(x+offset-d/2,y-d*.84,d,d));
            Burst(dc,x+offset,y-d*.34,d,time,Focus.Int("sparkles",18),UiCatalog.Brush(Focus,"gold","#FFD78A"));
            dc.Pop();return;
        }
        if(Watching==null)return;
        var u=Math.Clamp(Math.Min(Elapsed,Duration-Elapsed)/1.45,0,1);
        var f=u*u*(3-2*u);
        var full=site.Int("width")*site.Int("scale")/100d;
        var size=tile*zoom*(1-f)+Math.Min(width*.72,height*.65)/full*f;
        var w=full*size;
        var cx=site.Int("x")+site.Int("width")*.5;
        var cy=site.Int("y")+site.Int("height")-site.Int("lift")-full*.645;
        var ox=origin.X*zoom*(1-f)+(width*.5-cx*size)*f;
        var oy=origin.Y*zoom*(1-f)+(height*.5-cy*size)*f;
        dc.PushOpacity(Math.Min(1,f*3));
        dc.DrawRectangle(Brushes.MidnightBlue,null,new Rect(0,0,width,height));
        map.DrawTerrain(dc,new Point(ox,oy),size,width,height,dpi);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(f*(target==100?144:75)),4,16,36)),null,new Rect(0,0,width,height));
        Tree(dc,ox+cx*size-w/2,oy+cy*size-w*.645,w,Moment(),Elapsed,true);
        dc.Pop();
    }
    internal static void Tree(DrawingContext dc,double x,double y,double w,int stage,double t,bool show){
        double unit=w/100;
        void Glow(double cx,double cy,double r,Brush brush){
            var center=new Point(x+cx*unit,y+cy*unit);
            dc.PushOpacity(.125);
            for(int i=4;i>=2;i--)dc.DrawEllipse(brush,null,center,i*r*unit,i*r*unit);
            dc.Pop();dc.DrawEllipse(brush,null,center,r*unit,r*unit);
        }
        if(stage==100)Glow(50,18,9,Brushes.Gold);
        foreach(var (row,bmp) in Art.Value){
            int N(int i)=>row[i]!.GetValue<int>();
            if(N(1)>stage)continue;
            dc.DrawImage(bmp,new Rect(x+N(2)*unit,y+N(3)*unit,N(4)*unit,N(5)*unit));
            if(N(1)>=50&&N(4)>N(5)*1.5)for(int i=1;i<=5;i++)
                Glow(N(2)+N(4)*i/6d,N(3)+N(5)*(.73-.07*Math.Abs(i-3)),.8+.38*Math.Sin(t*3+i),Brushes.LightGoldenrodYellow);
        }
        if(stage>=75||show)for(int i=0;i<24;i++)Glow(i*37%104-2+Math.Sin(i+t)*3,125-(t*10+i*61)%120,.45+.25*Math.Cos(i+t*2),Brushes.PaleGoldenrod);
        if(show&&stage==100)for(int n=0;n<6;n++){
            double f=t-12-n*1.03;
            if(f is <0 or >2)continue;
            for(int i=0;i<24;i++){
                double a=i*Math.PI/12;
                Glow((n%2==0?10:90)+Math.Cos(a)*f*16,14+n%3*10+Math.Sin(a)*f*16+5*f*f,.72*(2-f),n%2==0?Brushes.Aquamarine:Brushes.Gold);
            }
        }
    }
}

public sealed partial class MainWindow
{
    sealed record DonationDrag(ProjectSheet Owner,int Index,bool FromBin,JsonNode Item);
    sealed class ProjectSheet(MainWindow host,JsonNode book,Action<string> send)
    {
        const string DragFormat="irlmmo.project.donation";
        static string Tokens(int count,string kind="")=>$"{count} {kind}"+(count==1?"token":"tokens");
        int focus=-1;
        int Max(int i)=>Math.Clamp(offers[i].Int("available"),0,999);
        int Sum(string key)=>offers.Select((o,i)=>counts[i]*o.Int(key)).Sum();
        int Remaining()=>book.Int("remaining")-Sum("tokens");
        int Room(int i){
            int stock=Max(i)-counts[i],cost=offers[i].Int("tokens");
            return cost==0?stock:Math.Min(stock,Math.Max(0,Remaining())/cost);
        }
        bool CanSubmit()=>Remaining()>=0&&counts.Any(c=>c>0);
        string Hint(int[] bag){
            var stocked=bag.Where(i=>Units(i,false)>0).ToArray();
            if(stocked.Length==0)return "All items in bin";
            if(!stocked.Any(i=>Room(i)>0))return Remaining()==0?"Daily limit":"No bundle fits";
            return stocked.Any(i=>Room(i)==0)?"Dimmed items exceed limit":"Tap or drag to add";
        }
        string LimitText(){
            int left=Remaining(),tokens=Sum("tokens");
            if(left==0)return tokens==0?"Daily token limit reached":"This donation reaches today’s limit";
            return Tokens(left)+(tokens==0?" left today":" left after donation");
        }
        int Units(int i,bool bin)=>offers[i].Int("count",1)*(bin?counts[i]:Max(i)-counts[i]);
        string Name(int i){
            var name=offers[i].Str("itemName");
            if(string.IsNullOrWhiteSpace(name))name=offers[i].Str("material").Replace('_',' ');
            return string.IsNullOrWhiteSpace(name)?offers[i].Str("label"):name;
        }
        internal static string Icon(JsonNode o){
            var icon=o.Str("iconKey");
            if(!string.IsNullOrWhiteSpace(icon))return icon;
            var id=o.Str("material");
            return id switch {
                "wild_herb"=>"inventory.material.herb.wild",
                "silk_cloth" or "wool_cloth"=>"inventory.material.tailoring."+id,
                "frostlight_lights" or "frostlight_garland" or "frostlight_stockings" or "frostlight_bell_wreath"=>"inventory.frostlight."+id["frostlight_".Length..],
                _=>"inventory.material."+id
            };
        }
        // The presentation order must never become the submission order.
        int[] Eligible()=>Enumerable.Range(0,offers.Length).Where(i=>Max(i)>0)
            .OrderBy(i=>offers[i].Int("count",1)!=1).ThenBy(Name,StringComparer.OrdinalIgnoreCase).ToArray();
        internal bool Transfer(int i,bool fromBin,bool toBin){
            if(fromBin==toBin||current!=1||i<0||i>=offers.Length||Units(i,fromBin)<=0||(!fromBin&&Room(i)==0))return false;
            focus=i;counts[i]+=fromBin?-1:1;
            Show(1);
            return true;
        }
        const string Doc="Projects.editor.json";
        internal static readonly string[] Scenes=["Tree","Donate","Present","Standings","Guide","Unused","Review"];
        readonly JsonNode[] offers=book.Rows("offers").ToArray();
        readonly int[] counts=new int[book.Rows("offers").Count()];
        ScrollViewer? scroll;
        int current=-1;
        FrameworkElement Table(string key,JsonNode template,double w,double h,string scene){
            bool player=key=="players";
            var table=new StackPanel();
            var scroll=new ScrollViewer{Content=table,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            int i=0;
            var portraits=new List<(Grid frame,string json,double y)>();
            foreach(var entry in book.Rows(key)){
                int pos=++i;
                var local=new SharedUi(host.catalog,Doc,"Phone",scene);
                var row=template.DeepClone();
                if(entry.Bool("mine"))row["fill"]="#246459";
                var rank=row.Rows("children").Single(c=>c.Str("binding")=="ui."+key+"Rank");
                rank["ink"]=pos switch{1=>"#FFD78A",2=>"#C7E2F5",3=>"#E59C69",_=>"#FFFFFF"};
                void Put(string field,string value)=>local.Values["ui."+key+field]=value;
                Put("Name",entry.Str("name"));Put("Rank",pos switch{1=>"❶",2=>"❷",3=>"❸",_=>pos.ToString()});if(pos<=3)rank["font"]=20;Put("Points",entry.Long("points").ToString("N0"));
                var job=entry.Str("job","Adventurer").Split('.').Last();
                Put("Sub",player?System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(job):entry.Int("members")+" contributors");
                local.Factories["ui."+key+"Icon"]=(width,height)=>{
                    if(!player)return new Border{Background=UiCatalog.Brush(book.At("festival"),"ribbon","#922E45"),CornerRadius=new CornerRadius(3,3,15,15),
                        Child=new TextBlock{Text=entry.Str("tag"),FontSize=10,Foreground=Brushes.Gold,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
                    var frame=new Grid{ClipToBounds=true};
                    portraits.Add((frame,entry.Str("portrait","{}"),(pos-1)*row.Num("h")));
                    return frame;
                };
                table.Children.Add(local.Build(row,w-SystemParameters.VerticalScrollBarWidth,row.Num("h")));
            }
            if(i==0)table.Children.Add(new TextBlock{Text=player?"Be the first to contribute!":"No guild contributions yet",TextAlignment=TextAlignment.Center,Margin=new Thickness(0,22,0,0),Foreground=Brushes.Gold});
            void Faces(){
                foreach(var (frame,json,y) in portraits){
                    if(y<scroll.VerticalOffset-60||y>scroll.VerticalOffset+h){frame.Children.Clear();continue;}
                    if(frame.Children.Count!=0)continue;
                    JsonNode? appearance=null;
                    try{appearance=JsonNode.Parse(json);}catch(System.Text.Json.JsonException){}
                    frame.Children.Add(new AnimatedAvatar(appearance as JsonObject??new JsonObject(),"portrait"));
                }
            }
            scroll.ScrollChanged+=(_,_)=>Faces();Faces();
            return scroll;
        }
        internal void Show(int tab=0,int page=0){
            double old=tab==1&&current==tab?scroll?.VerticalOffset??0:0;
            var name="Project "+Scenes[tab];
            var template=host.catalog.Document(Doc).Rows("nodes").Single(n=>n.Str("when")==name);
            var ui=new SharedUi(host.catalog,Doc,"Phone",name);
            void Set(string key,string value)=>ui.Values["ui."+key]=value;
            void BindAction(string key,Action onClick,bool enabled=true){
                ui.Actions["ui."+key]=onClick;
                if(!enabled)ui.Disabled.Add("ui."+key);
            }
            void Submit(string command){host.CloseTradePrompt();send(book.Str("revision")+"|"+command);}
            Set("heading",book.Str("title"));Set("score",book.Str("score"));
            template=template.DeepClone();
            var f=book.At("festival");
            int chapter=book.Int("chapter");
            string Pick(string k,int i,string fallback)=>FestivalPicture.Pick(f,k,i,fallback);
            void Theme(JsonNode p){
                foreach(var k in new[]{"fill","ink","stroke"}){
                    var field=p.Str(k) switch{"#10243C"=>"background","#FFD78A"=>"gold","#922E45"=>"ribbon","#FFE6B3"=>"paper",_=>null};
                    if(field!=null&&f?.At(field)!=null)p[k]=f.Str(field);
                }
                foreach(var c in p.Rows("children"))Theme(c);
            }
            Theme(template);
            Set("heading",f.Str("heading",book.Str("title")));
            JsonNode Part(string key)=>template.Rows("children").Single(n=>n.Str("binding")=="ui."+key);
            if(tab!=2){
                Part("rail").Rows("children").Single()["wp"]=book.Int("percent");
                ui.Factories["ui.strand"]=(_,_)=>new FestivalPicture(book,"strand");
            }
            int[] nav=[0,1,3];
            if(nav.Contains(tab))foreach(int index in nav){
                Set("tab"+index,Pick("navigation",Array.IndexOf(nav,index),index==0?"Festival":Scenes[index]));
                BindAction("tab"+index,()=>Show(index));
            }
            BindAction("close",()=>{if(tab==6)Show(1);else if(tab==4)Show(0);else host.CloseTradePrompt();});
            int n=0;
            void Row(string label,string detail){Set("label"+n,label);Set("detail"+n,detail);n++;}
            var sources=new Dictionary<string,DonationDrag>();
            TextBlock? clock=null;
            if(tab==0){
                ui.Factories["ui.hero"]=(_,_)=>new FestivalPicture(book,"hero");
                Set("headline",Pick("headlines",chapter,"Welcome to Frostlight Village"));
                Set("story",Pick("stories",chapter,book.At("pages")![0].Str("notice")));
                Set("notice",book.Str("notice"));if(book.Str("notice")=="")ui.Hidden.Add("ui.notice");
                Set("next",chapter==6?(book.Bool("claim")?"Your present is waiting under the tree!":"The star shines for everyone"):
                    chapter==5?"The tree is ready for the lighting!":book.At("needed")==null?"Bring the village together":$"{book.Long("needed"):N0} Spirit to {book.Int("next")}%");
                Set("invitation",f.Str("invitation","You're invited!"));
                Set("guide",f.Str("guide","How to earn Spirit"));BindAction("guide",()=>Show(4));
                if(book.At("lights")==null)ui.Hidden.Add("ui.paper");
                else{
                    DateTime Local(long seconds)=>DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime;
                    string Date(long seconds)=>Local(seconds).ToString("MMM d, h:mm tt");
                    long lights=book.Long("lights"),ends=book.Long("ends");
                    string[] dates=[Date(book.Long("begins")),Date(lights),$"{Local(lights):MMM d} – {Local(ends-1):MMM d}",Date(ends)];
                    string[] labels=["Festival opens","Tree lighting","Celebration","Farewell"];
                    for(int i=0;i<4;i++)Set("date"+i,Pick("dates",i,labels[i])+"   •   "+dates[i]);
                    var node=Part("paper").Rows("children").Single(n=>n.Str("binding")=="ui.countdown");
                    clock=SharedUi.Text(node,"");
                    long start=Environment.TickCount64;
                    void Tick(){
                        long left=(chapter==6?ends:lights)-book.Long("clock")-(Environment.TickCount64-start)/1000;
                        long m=(left+59)/60;
                        clock.Text=left<=0?"Reopen the tree for the latest news":(chapter==6?"Farewell in ":"Lighting in ")+(m>=1440?$"{m/1440}d ":"")+$"{m/60%24}h {m%60}m";
                    }
                    var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
                    Tick();timer.Tick+=(_,_)=>Tick();clock.Loaded+=(_,_)=>timer.Start();clock.Unloaded+=(_,_)=>timer.Stop();
                    ui.Factories["ui.countdown"]=(_,_)=>clock;
                }
            }else if(tab==2){
                Set("tag",book.Str("tag","Your present"));Set("note",f.Str("giftNote","With love from Frostlight Village"));
                Set("notice",book.Str("notice",book.At("pages")![2].Str("notice")));
                var prizes=book.At("reveal")?.AsArray().Select(x=>x!.GetValue<string>()).ToArray()??[];
                var label=SharedUi.Text(Part("prizes"),"");
                Part("prizes")["h"]=Math.Max(52,prizes.Length*23+12);
                Set("prizes",string.Join("\n",prizes));
                if(prizes.Length==0)ui.Hidden.Add("ui.prizes");
                ui.Factories["ui.prizes"]=(_,_)=>label;
                ui.Factories["ui.unbox"]=(_,_)=>new FestivalPicture(book,"unbox",shown=>{
                    if(shown==1&&!host.preview&&label.IsLoaded)host.audio.Play("TELEPORT");
                    label.Text=string.Join("\n",prizes.Take(shown));
                });
            }else if(tab==3){
                Set("playersTitle",f.Str("players","Frostlight champions"));
                Set("guildsTitle",f.Str("guilds","Guilds of Frostlight"));
                string Rank(string k)=>book.Int(k)>0?"#"+book.Int(k):"Unranked";
                Set("myRank","Your rank   "+Rank("rank"));Set("myGuild","Your guild   "+Rank("guildRank"));
                foreach(var key in new[]{"players","guildTable"})
                    ui.Factories["ui."+key]=(w,h)=>Table(key,Part(key).Rows("children").Single(),w,h,name);
            }else if(tab is 1 or 6){
                Set("notice",$"+{Sum("spirit")} Spirit   •   +{Tokens(Sum("tokens"))}\n{LimitText()}");
                var bag=Eligible();
                var bins=bag.Where(i=>counts[i]>0).ToArray();
                if(tab==1){
                    if(bins.Length<=5)ui.Hidden.Add("ui.binRow1");
                    if(bag.Length<=8)ui.Hidden.Add("ui.bagRow2");
                    if(bag.Length==0){
                        ui.Hidden.UnionWith(new[]{"ui.bagRow0","ui.bagRow1","ui.focus","ui.unit","ui.adjust"});
                        Set("hint","Nothing available");
                    }else{ui.Hidden.Add("ui.empty");Set("hint",Hint(bag));}
                    if(focus<0)focus=bag.FirstOrDefault(-1);
                    void Tile(int i,bool bin,int slot){
                        int qty=Units(i,bin);
                        if(qty<=0)return;
                        string key=(bin?"bin":"bag")+slot;
                        var item=new JsonObject{["iconKey"]=Icon(offers[i]),["quantity"]=qty,["category"]="material",["name"]=Name(i)};
                        sources[key]=new DonationDrag(this,i,bin,item);
                        ui.Factories["ui."+key]=(w,h)=>{
                            var local=host.PanelUi("Inventory");
                            local.Images["inventory.cell.icon"]=host.ItemArt("Inventory",item);
                            local.Hidden.UnionWith(new[]{"cellCaption","cellFlag","cellEmpty"});
                            local.Values["inventory.cell.quantity"]=qty.ToString();
                            var tile=host.catalog.Node("Inventory.editor.json","itemCell")!.DeepClone();
                            tile.Rows("children").Single(c=>c.Str("id")=="cellQty")["w"]=Math.Min(w-6,Math.Max(26,qty.ToString().Length*7+10));
                            if(i==focus)tile["stroke"]="#FFCD73";
                            return local.Build(tile,w,h);
                        };
                        var slotNode=template.Rows("children").SelectMany(c=>c.Rows("children")).Single(c=>c.Str("binding")=="ui."+key);
                        slotNode["line"]=0;
                        BindAction(key,()=>Transfer(i,bin,!bin),bin||Room(i)>0);
                    }
                    for(int slot=0;slot<bins.Length;slot++)Tile(bins[slot],true,slot);
                    for(int slot=0;slot<bag.Length;slot++)Tile(bag[slot],false,slot);
                    BindAction("clear",()=>{Array.Clear(counts);Show(1);},bins.Length>0);
                    if(focus>=0){
                        int i=focus;
                        var o=offers[i];
                        Set("focus",Name(i));
                        Set("unit",$"{o.Int("count")} per bundle  •  {o.Int("spirit")} Spirit  •  {Tokens(o.Int("tokens"))}");
                        Set("selected",$"{Units(i,true)} in bin");
                        BindAction("less",()=>Transfer(i,true,false),counts[i]>0);
                        BindAction("moreOne",()=>Transfer(i,false,true),Room(i)>0);
                        BindAction("all",()=>{counts[i]+=Room(i);Show(1);},Room(i)>0);
                    }
                }else foreach(int i in bins){
                    var o=offers[i];
                    Row(o.Str("label")+"  × "+counts[i],$"{Units(i,true)} {Name(i)} • +{o.Int("spirit")*counts[i]} Spirit");
                }
                BindAction("action",()=>{if(!CanSubmit())return;if(tab==1)Show(6);else Submit("donate:"+string.Join(",",counts));},CanSubmit());
            }else{
                var section=book.At("pages")![0]!;
                Set("notice",f.Str("guide","How to earn Spirit"));
                var all=section.Rows("rows").ToArray();
                foreach(var row in all.Skip(10*page).Take(10))Row(row.Str("label"),row.Str("detail"));
                if(all.Length>10)BindAction("more",()=>Show(tab,(page+1)*10>=all.Length?0:page+1));
                else ui.Hidden.Add("ui.more");
            }
            for(int i=n;i<10;i++)ui.Hidden.Add("ui.row"+i);
            if(host.tradePrompt!=null)host.CloseTradePrompt();
            host.held.Clear();host.ShowPrompt(ui,template,sheet:true);
            current=tab;
            if(nav.Contains(tab))foreach(var i in nav){
                if(ui.Elements["project"+tab+"_tab"+i] is not Button button)continue;
                var j=Array.IndexOf(nav,i);
                var icon=new FestivalPicture(book,Pick("symbols",j,new[]{"tree","basket","trophy"}[j])){Width=22,Height=22};
                var stack=new StackPanel();
                stack.Children.Add(icon);
                stack.Children.Add(new TextBlock{Text=ui.Values["ui.tab"+i],HorizontalAlignment=HorizontalAlignment.Center});
                button.Content=stack;
            }
            if(tab==1){
                var window=host.tradePrompt;
                foreach(var (key,drag) in sources){
                    var cell=ui.Elements["project1_"+key];
                    if(!cell.IsEnabled){
                        cell.ToolTip=Name(drag.Index)+" exceeds the remaining daily token limit.";
                        ToolTipService.SetShowOnDisabled(cell,true);
                        continue;
                    }
                    cell.ToolTip=(drag.FromBin?"Remove ":"Add ")+offers[drag.Index].Int("count")+" "+Name(drag.Index);
                    host.DragSource(cell,DragFormat,drag);
                }
                foreach(bool bin in new[]{true,false}){
                    for(int row=0;row<(bin?2:3);row++){
                        if(!ui.Elements.TryGetValue("project1_"+(bin?"binRow":"bagRow")+row,out var zone))continue;
                        DropTarget<DonationDrag>(zone,DragFormat,d=>d.Owner==this&&d.FromBin!=bin&&(!bin||Room(d.Index)>0),
                            d=>{if(host.tradePrompt==window)Transfer(d.Index,d.FromBin,bin);});
                    }
                }
            }
            scroll=(ui.Elements[template.Str("id")] as Grid)?.Children.OfType<ScrollViewer>().FirstOrDefault();
            if(old>0)scroll?.ScrollToVerticalOffset(old);
        }
    }
}
