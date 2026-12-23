using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace IRLMMO.Desktop;
public sealed partial class MainWindow
{
    async Task CheckProject(Action<string,int,int> render,Func<DependencyObject,IEnumerable<AnimatedAvatar>> visualAvatars){
        if(!preview)throw new InvalidOperationException();
        var book=JsonNode.Parse("""
        {"title":"Great Frostlight Tree","revision":"a","percent":76,"score":"1,642 / 2,160 Spirit  •  76%  •  You 352",
         "remaining":5,"limit":"5 donation tokens left today","claim":false,
         "offers":[{"label":"Winter greenery","detail":"31/10 wild herb • 10 Spirit • 1 token per bundle","material":"wild_herb","available":3,"count":10,"tokens":1,"spirit":10},
                   {"label":"Copper bells","detail":"4/2 copper ingots • 15 Spirit • 2 tokens per bundle","material":"copper_ingot","available":2,"count":2,"tokens":2,"spirit":15},
                   {"label":"Festive ribbons","detail":"0/2 linen thread • 8 Spirit • 1 token per bundle","material":"linen_thread","available":0,"count":2,"tokens":1,"spirit":8}],
         "pages":[]}
        """)!;
        var posts=new List<string>();
        string[] notices=["Kragthorn broke the bells. Restore their magic by bringing supplies and celebrating together.","","Reserved until Dec 25, 08:00 UTC. Donation tokens are immediate.","Your rank 2 of 12","Guild standings • Credit stays with the guild you helped.","Event Journal • Tree tender"];
        foreach(int i in Enumerable.Range(0,6)){
            var rows=new JsonArray();
            void Row(string label,string detail)=>rows.Add(new JsonObject{["label"]=label,["detail"]=detail});
            switch(i){
                case 0:
                    Row("Lighting ceremony","Dec 25, 08:00 UTC • even if the tree is unfinished");
                    Row("Help decorate the tree","Gather herbs, fibre or ore. Craft ingots, thread and cloth for larger gifts.");
                    Row("The Heart of Frostlight","Santa's quest +20 • Kragthorn victory +30 Spirit");
                    Row("Snowgrounds","Eligible round +10 • win bonus +3 Spirit");
                    Row("Tree tender","12 contributors • 120 Spirit donated by you");break;
                case 2:
                    foreach(var n in new[]{25,75,150,300,500})Row(n>352?"In progress • 30 tokens + tree":"Reserved • 5 tokens",n+" personal Spirit");
                    Row("Celebration presents","0/50 Spirit today • 5 tokens per UTC day");break;
                case 3:foreach(var n in Enumerable.Range(1,12))Row(n+"    Adventurer "+n,(380-n*14)+" Spirit • 120 donations");break;
                case 4:Row("1    Winterguard","615 Spirit • 3 contributors");Row("2    Keepers","300 Spirit • 2 contributors");break;
                case 5:Row("Frostlight 2026","352 Spirit • 3 gifts • community 76%");break;
            }
            book["pages"]!.AsArray().Add(new JsonObject{["notice"]=notices[i],["rows"]=rows});
        }
        void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException("Project test "+msg);}
        Button? Find(string key){LayoutMerc();return tradePrompt==null?null:MercButtons(tradePrompt).SingleOrDefault(b=>b.Tag?.ToString()=="ui."+key);}
        void Press(string key){var b=Find(key);Check(b?.IsEnabled==true,key);b!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
        void Capture(string name){LayoutMerc();render("smoke-project-"+name+".png",1440,900);}
        book["festival"]=JsonNode.Parse("""{"heading":"The Frostlight Festival","headlines":["A village waits for a song","Garlands","Bells","Lights","Only the star remains","Ready","Let the celebration begin!"],"stories":["Kragthorn silenced the bells.","","","","The square is filling with parcels. A little more Spirit will make this a night to remember.","The village is saving the star for tonight.","The star is shining! Look for a parcel with your name on it."],"gold":"#FFD78A"}""");
        book["begins"]=1796457600;book["lights"]=1798185600;book["ends"]=1798790400;book["clock"]=1797915300;
        book["stage"]=75;book["chapter"]=4;book["needed"]=518;book["next"]=100;book["rank"]=2;book["guildRank"]=1;
        book["players"]=new JsonArray();book["guildTable"]=new JsonArray();
        foreach(int index in Enumerable.Range(1,14)){
            book["players"]!.AsArray().Add(new JsonObject{["name"]="Adventurer "+index,["job"]="bard",["portrait"]="{}",["mine"]=index==2,["points"]=380-index*14});
            book["guildTable"]!.AsArray().Add(new JsonObject{["name"]="Winterguard "+index,["tag"]="WG",["mine"]=index==1,["members"]=5,["points"]=820-index*12});
        }
        var screen=new ProjectSheet(this,book,posts.Add);
        screen.Show();Capture("tree");Press("tab1");
        Check(Find("bag2")==null&&Find("action")?.IsEnabled==false,"empty");
        Press("bag1");Press("all");Press("less");Press("less");Press("bag0");Press("all");Capture("donate");Press("action");Capture("review");Press("action");
        Check(posts.Single()=="a|donate:1,2,0","ordered cart");
        screen.Show();Check(Find("tab2")==null&&Find("tab4")==null&&Find("tab5")==null,"old tabs retired");
        Press("guide");Capture("guide");Press("close");Press("tab3");LayoutMerc();
        var faces=visualAvatars(tradePrompt!).ToArray();
        foreach(var face in faces)await face.PrimeAsync();
        Check(faces.Any(x=>x.HasFrame),"visible player portraits loaded");
        Capture("standings");
        var boards=TutorialParts(tradePrompt!).OfType<ScrollViewer>().Where(s=>s.Content is StackPanel).ToArray();
        Check(boards.Length==2,"separate standings scroll views");boards[0].ScrollToEnd();LayoutMerc();
        Check(boards[0].VerticalOffset>0&&boards[1].VerticalOffset==0,"independent player scroll");Press("close");
        book["chapter"]=5;book["score"]="2,160 / 2,160 Spirit  •  100%  •  You 352";book["percent"]=100;screen.Show();Capture("ready");Press("close");
        book["stage"]=100;book["chapter"]=6;book["clock"]=1798272000;screen.Show();Capture("celebration");Press("close");
        book["notice"]="Supplies delivered! +175 Spirit • +28 tokens.";screen.Show();Capture("thanks");Press("close");book.AsObject().Remove("notice");
        var wreath=book["offers"]![1]!;
        wreath["label"]="Frostlight Bell Wreath";wreath["itemName"]="Frostlight Bell Wreath";
        wreath["material"]="frostlight_bell_wreath";wreath["count"]=1;wreath["spirit"]=25;wreath["tokens"]=3;
        wreath["detail"]="2 in bag • Anvil • 25 Spirit • 3 tokens";
        var handIn=new ProjectSheet(this,book,posts.Add);
        handIn.Show(1);Press("bag1");Press("bag0");Press("action");Capture("delivery");
        Check(posts.Count==1,"review does not consume");Press("close");Press("bin1");Press("action");Press("action");
        Check(posts.Last()=="a|donate:0,1,0","only finished decoration");
        var mixed=book.DeepClone();
        var offers=mixed["offers"]!.AsArray();
        foreach(var o in offers)o!["available"]=0;
        new ProjectSheet(this,mixed,posts.Add).Show(1);
        Check(Find("bag0")==null&&Find("action")?.IsEnabled==false,"nothing eligible");
        Capture("empty");Press("close");
        offers.Clear();
        void Offer(string key,string name,int qty,int count=1){
            offers.Add(new JsonObject{["label"]=name,["material"]=key,["itemName"]=name,["count"]=count,
                ["available"]=qty,["spirit"]=key switch {"frostlight_stockings"=>30,"frostlight_garland"=>20,_=>count==1?25:10},
                ["tokens"]=key=="frostlight_stockings"?4:count==1?3:1});
        }
        Offer("wild_herb","Wild Herb",12,10);
        Offer("frostlight_stockings","Frostlight Stockings",2);
        Offer("frostlight_garland","Frostlight Garland",4);
        Offer("copper_ingot","Copper Ingot",7,2);
        Offer("linen_thread","Linen Thread",3,2);
        Offer("frostlight_lights","Frostlight Lights",3);
        Offer("frostlight_bell_wreath","Frostlight Bell Wreath",2);
        mixed["remaining"]=15;
        string before=mixed.ToJsonString();
        var cart=new ProjectSheet(this,mixed,posts.Add);
        cart.Show(1);
        Check(!cart.Transfer(0,false,false)&&!cart.Transfer(0,true,false),"same side or empty bin");
        Press("bag0");Press("all");Check(Find("bag0")==null&&Find("bag1")!=null,"stable slots");
        Check(cart.Transfer(6,true,false)&&cart.Transfer(5,false,true),"drag both ways");
        Press("bag1");Capture("bin");
        Press("bag3"); // Two tokens left. No more three- or four-token decorations fit.
        Check(Find("bag0")?.IsEnabled==false&&Find("bag6")?.IsEnabled==true,"only affordable bundles");
        Check(!cart.Transfer(6,false,true)&&Find("moreOne")?.IsEnabled==false&&Find("all")?.IsEnabled==false,"blocked transfer and quantity buttons");
        Capture("limit");
        Press("bag6");Press("all");
        Check(Find("bag6")?.IsEnabled==false&&Find("moreOne")?.IsEnabled==false&&Find("all")?.IsEnabled==false,"All stops at exact cap");
        Check(Find("action")?.IsEnabled==true&&!cart.Transfer(0,false,true),"can review exact cap, cannot exceed it");
        Capture("cap");
        Press("action");Press("close");Press("less");
        Check(Find("bag6")?.IsEnabled==true&&Find("bag0")?.IsEnabled==false,"removing frees one token");
        Press("moreOne");Press("clear");
        Check(Find("bin0")==null&&Find("action")?.IsEnabled==false,"clear");
        Press("bag2");Press("moreOne");Press("close");
        Check(mixed.ToJsonString()==before&&posts.Count==2,"no edits, no submission before confirmation");
        Offer("silk_cloth","Silk Cloth",9,2);
        Offer("wool_cloth","Wool Cloth",6,2);
        Offer("iron_bar","Iron Bar",8,2);
        mixed["remaining"]=0;
        var spent=new ProjectSheet(this,mixed,posts.Add);
        spent.Show(1);
        Check(Enumerable.Range(0,10).All(i=>Find("bag"+i)?.IsEnabled==false)&&!spent.Transfer(0,false,true),"exhausted on open");
        Check(Find("moreOne")?.IsEnabled==false&&Find("all")?.IsEnabled==false&&Find("action")?.IsEnabled==false,"nothing to submit at reset boundary");
        Capture("spent");Press("close");
        mixed["remaining"]=19;
        var full=new ProjectSheet(this,mixed,posts.Add);
        full.Show(1);
        for(int i=0;i<10;i++)Press("bag"+i);
        Check(Find("bin9")!=null&&Find("bag9")!=null,"full grid");
        foreach(var offer in offers)
            Check(catalog.Graphic(PanelDocument("Inventory"),ProjectSheet.Icon(offer!))!=null,"bound inventory art "+offer.Str("material"));
        Capture("full");Press("close");
        book["tag"]="For Rowan";book["notice"]="Two gifts collected • 15 tokens";book["reveal"]=new JsonArray("+5 Frostlight tokens","+10 Frostlight tokens","Frostlight Garland");
        screen.Show(2);Capture("present");
        // RenderSmokeAsync uses an off-screen visual root. Run the same Loaded lifecycle as the visible window.
        var animated=TutorialParts(tradePrompt!).OfType<FestivalPicture>().Single();
        if(!animated.IsLoaded)animated.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent,animated));
        for(int attempt=0;attempt<50&&!TutorialParts(tradePrompt!).OfType<TextBlock>().Any(t=>t.Text.Contains("Frostlight Garland"));attempt++)await Task.Delay(75);
        LayoutMerc();
        Check(TutorialParts(tradePrompt!).OfType<TextBlock>().Any(t=>t.Text.Contains("Frostlight Garland")),"reward reveal completed");Capture("unwrapped");if(!animated.IsLoaded)animated.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent,animated));Check(Find("action")==null&&Find("tab0")==null,"receipt never sends a second claim");Press("close");
        var art=new ProjectArt();
        var data=JsonNode.Parse("""{"watch":true,"stage":100,"edition":"winter/100","site":{"left":1,"top":3,"baseWidth":4,"baseHeight":3}}""");
        art.Update(data);Check(art.Blocks(1,3)&&!art.Blocks(0,3)&&!art.Blocks(5,4),"base");
        data!["present"]=JsonNode.Parse("""{"revision":"a","parcel":"gifts","tag":"For Rowan","sparkles":16}""");
        data["site"]!["width"]=6;data["site"]!["height"]=8;data["site"]!["scale"]=100;
        var view=new DrawingVisual();
        using(var dc=view.RenderOpen())art.World(dc,new(0,0),32);
        Check(art.Claim==null,"wait for lighting");
        int sound=0,seen=0;art.Elapsed=20;art.Tick(true,()=>sound++,id=>{seen++;return true;});art.Update(data);
        Check(sound==1&&seen==1&&art.Watching==null,"one ceremony");
        using(var dc=view.RenderOpen())art.World(dc,new(0,0),32);
        Check(art.Claim=="a|claim"&&!art.ParcelHit.IsEmpty,"personal parcel");
        data.AsObject().Remove("present");art.Update(data);Check(art.Claim==null,"gift gone after collection");
        data!["edition"]="next/75";data["stage"]=75;data["previous"]=10;art.Update(data);
        Check(art.Moment()==10,"begin at personal last view");
        art.Elapsed=2.5;Check(art.Moment()==50,"catch-up across missed stages");
        art.Elapsed=5;Check(art.Moment()==75,"latest decoration");
        art.Elapsed=6;art.Tick(true,()=>sound++,id=>{seen++;return true;});art.Update(data);
        Check(art.Watching==null&&seen==2,"one watch per stage");
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(Brushes.MidnightBlue,null,new Rect(0,0,1080,270));
            int i=0;
            foreach(int stage in new[]{0,10,25,50,75,100})ProjectArt.Tree(dc,7+180*i++,20,166,stage,3,false);
        }
        var bmp=new RenderTargetBitmap(1080,270,96,96,PixelFormats.Pbgra32);
        bmp.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(Path.Combine(AppContext.BaseDirectory,"tree-stages.png"));encoder.Save(output);
    }
}
