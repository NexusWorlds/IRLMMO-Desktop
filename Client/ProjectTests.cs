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
        var guild=JsonNode.Parse("""
        {"active":true,"title":"Great Guild Snowman","caption":"Packed base","near":true,"stage":2,"have":[24,0,1,0,0],"goal":[24,2,2,1,1],"bag":[0,2,0,1,0],"builders":2,"mine":8,
         "guardian":"Frostlight Yeti","level":50,"ready":2,"joined":true,"seconds":24,"manage":true,"trophies":[{"title":"Frostlight Snowman","edition":"frostlight:guild_snowman:2026:live","spot":1}]}
        """)!;
        Check(GuildStar.Hits(new Rect(520,80,30,30),new Vector())&&!GuildStar.Hits(new Rect(410,510,50,50),new Vector()),"courtyard ring");
        void GuildPage(int mode,string name){
            ShowConstruction(guild,(_,_,_,_)=>{},mode,mode==1?1:0);
            Capture("guild-"+name);CloseTradePrompt();
        }
        GuildPage(0,"build");GuildPage(1,"confirm");GuildPage(2,"trophies");
        var commands=new List<(string Action,int Slot,int Amount,string Edition)>();
        void OpenGuild()=>ShowConstruction(guild,(a,i,n,key)=>commands.Add((a,i,n,key)));
        bool Reads(string text){LayoutMerc();return TutorialParts(tradePrompt!).OfType<TextBlock>().Any(x=>x.Text.Contains(text));}
        guild["edition"]="winter";
        OpenGuild();Check(Reads("25 / 30 delivered")&&Reads("83%")&&Reads("Complete")&&Find("part0")==null,"unit totals and completed slots");
        Press("help");Capture("guild-guide");Check(Reads("Blacksmithing")&&Find("snow")==null,"guide sources");
        Check(Reads("2 Packed Snow every 2 minutes")&&Reads("Pack two snowballs")&&Reads("2 \u00d7 Copper Ingot + 2 \u00d7 Iron Ore")&&Reads("4 Copper Ore"),"snow and forge");
        Check(Reads("2 \u00d7 Linen Thread + 4 \u00d7 Wild Fiber")&&Reads("8 Wild Fiber")&&Reads("2 \u00d7 Rough Hide + 1 \u00d7 Linen Cloth")&&Reads("Tanning Rack"),"tailoring and leatherworking");
        Check(Reads("2 \u00d7 Verdant Herbal Extract + 1 \u00d7 Creature Essence")&&Reads("Alchemy Kit")&&Reads("auction"),"heart and trading");
        var workshop=TutorialParts(tradePrompt!).OfType<ScrollViewer>().First(s=>s.ScrollableHeight>0);
        workshop.ScrollToEnd();LayoutMerc();
        Check(workshop.VerticalOffset>0,"workshop scrolls to hand-in instructions");
        Capture("guild-guide-end");workshop.ScrollToTop();LayoutMerc();
        Press("raid");Check(!Reads("Blacksmith Forge"),"guide details scoped to Guide");Capture("guild-locked");Check(Find("begin")==null&&Find("ready")==null,"raid gated");
        Press("prize");Check(Find("part1")?.IsEnabled==false,"occupied plinth");
        Press("part3");Check(commands.Single()==("place",0,3,"frostlight:guild_snowman:2026:live"),"placement edition");
        OpenGuild();Press("part2");Check(Find("part0")?.IsEnabled==false&&Find("part1")==null,"empty bag");
        Press("close");Press("part1");Press("part1");Check(commands.Last()==("give",1,2,"winter"),"confirmed quantity");
        guild["near"]=false;OpenGuild();Check(Find("snow")?.IsEnabled==false,"distant pack");
        Press("part1");Check(Find("part0")?.IsEnabled==false,"distant give");CloseTradePrompt();
        guild["near"]=true;guild["stage"]=0;guild["have"]=new JsonArray(0,0,0,0,0);
        guild["goal"]=new JsonArray(32,2,2,2,2);guild["bag"]=new JsonArray(2,0,0,0,0);
        guild["builders"]=0;guild["mine"]=0;guild["ready"]=0;guild["joined"]=false;
        OpenGuild();Check(Reads("Snow mound")&&Reads("0 / 40 delivered"),"fresh mound");
        Capture("guild-mound");Press("snow");Check(commands.Last().Action=="snow","packing");
        guild["stage"]=6;guild["caption"]="Heart glowing";guild["ready"]=2;guild["joined"]=true;
        guild["have"]=guild["goal"]!.DeepClone();guild["mine"]=12;guild["builders"]=3;
        var a=JsonNode.Parse("""{"ready":2,"serverTimeMs":100000,"readyUntilMs":130000}""")!;
        var b=JsonNode.Parse("""{"ready":2,"serverTimeMs":105000,"readyUntilMs":130000}""")!;
        GuildStar.Stamp(a,500,700);GuildStar.Stamp(b,80000,80200);
        Check(GuildStar.Remaining(a,5700)==25&&GuildStar.Remaining(b,80200)==25,"shared server deadline across local clocks");
        Check(GuildStar.Remaining(a,30599)==1&&GuildStar.Remaining(a,30600)==0,"ready expires at zero");
        // Simulate a fresh legacy response. Earlier guide captures stamped the reused fixture.
        guild.AsObject().Remove("_readyEnd");
        GuildPage(0,"ready");
        OpenGuild();
        string TimerLabel(string key)=>System.Windows.Automation.AutomationProperties.GetName(Find(key)!);
        Check(TimerLabel("begin").Contains("24s"),"legacy timer");
        void RefreshRaid(int count,bool joined,long remaining){
            var fresh=guild.DeepClone();fresh["ready"]=count;fresh["joined"]=joined;
            fresh["_readyEnd"]=Environment.TickCount64+remaining;
            updateGuildSheet!(fresh);
        }
        RefreshRaid(3,true,12000);
        Check(Reads("3 ready")&&TimerLabel("begin").Contains("12s"),"open raid sheet synchronizes group and countdown");
        RefreshRaid(3,true,0);
        Check(Find("begin")==null&&Reads("0 ready"),"expired countdown removes Awaken");
        RefreshRaid(1,false,8000);
        Check(TimerLabel("ready").Contains("8s")&&Find("begin")==null,"waiting member sees shared countdown");
        RefreshRaid(2,true,24000);
        Press("close");Check(updateGuildSheet==null,"closed sheet stops timer and polling callback");
        OpenGuild();Press("build");Check(Reads("100%")&&Find("snow")==null,"completed build");
        Press("raid");Press("begin");Check(commands.Last().Action=="begin","awaken");
        OpenGuild();Press("ready");Check(commands.Last().Action=="leave","leave group");
        guild["joined"]=false;OpenGuild();Check(Find("begin")==null,"join first");Press("ready");Check(commands.Last().Action=="ready","ready");
        guild["_raidError"]="Start failed. Ready again at the star.";
        OpenGuild();RefreshRaid(0,false,0);
        Check(Reads("Start failed. Ready again at the star.")&&Find("ready")?.IsEnabled==true&&Find("begin")==null,"failed launch survives polling with immediate retry");
        Press("ready");Check(commands.Last().Action=="ready","retry after failed launch");
        guild.AsObject().Remove("_raidError");
        guild["stage"]=7;guild["busy"]=true;
        guild["fight"]=new JsonObject{["combatSessionId"]="existing"};
        OpenGuild();Check(Reads("Rejoin battle")&&Find("ready")==null,"existing participant can rejoin");
        Press("part0");Check(commands.Last().Action=="rejoin","rejoin requests a fresh server session");
        guild.AsObject().Remove("fight");
        OpenGuild();Capture("guild-battle");
        Check(Find("begin")==null&&Find("ready")==null,"already fighting");Press("part0");Check(commands.Last().Action=="open","refresh group");
        guild["active"]=false;
        guild["trophies"]!.AsArray().Add(JsonNode.Parse("""{"title":"Test","edition":"winter:guild:2026:staff","spot":0}"""));
        OpenGuild();Capture("guild-archive");Press("next");Check(Find("part0")==null&&Find("build")==null,"staff and inactive restrictions");Press("close");
        guild["trophies"]=new JsonArray();OpenGuild();Capture("guild-empty");
        Check(Reads("first trophy")&&Find("prize")==null&&Find("part0")==null,"trophy archive");Press("close");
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
