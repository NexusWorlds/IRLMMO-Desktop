using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // The server owns discoveries. This queue belongs to one visit and can be replayed.
    sealed class DungeonStory : IDisposable
    {
        readonly MainWindow host;
        readonly Action done;
        readonly JsonNode plan, map;
        readonly JsonNode[] pages;
        readonly HashSet<string> delivered=[],observed=[];
        readonly HashSet<int> heard=[];
        internal NpcPatrol? Escort {get;}
        bool Generic=>plan.Bool("generic");
        JsonNode? Rewards=>host.catalog.Document(ProgressDoc).Rows("nodes").Any(n=>n.Str("id")=="dungeonRewards")
            ?host.catalog.Node(ProgressDoc,"dungeonRewards"):null;
        static string Caption(JsonNode? scene,string name,string fallback)=>scene.Rows("children")
            .FirstOrDefault(p=>p.Str("binding")=="ui."+name).Str("text") is {Length:>0} text?text:fallback;
        static string ReadCaption(JsonNode? scene,string name,string fallback)=>scene.At("labels").Str(name) is {Length:>0} text?text:fallback;
        readonly ILookup<string,JsonNode> actors;
        readonly Queue<JsonNode> pending = new();
        readonly List<(string Speaker,string Text)> panels = new();
        readonly Grid overlay = new();
        readonly GalleryActor portrait = new(){Right=true};
        readonly Action<Point?> highlight;
        readonly System.Windows.Threading.DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(100)};
        readonly long durationMs;
        long remainingMs;
        long? lastTick;
        string actionText="",countdown="";
        bool Leaving=>Finished&&pending.Count==1&&index+1==panels.Count;
        bool Timed=>!disposed&&Showing&&durationMs>0&&!ReceiptShowing&&!Leaving;
        string NextLabel=>!Timed?actionText:countdown.Replace("{action}",actionText).Replace("{seconds}",((remainingMs+999)/1000).ToString());
        Button? NextButton=>Screen?.Elements.GetValueOrDefault("guide_next") as Button;
        bool Reading=>host.IsActive&&overlay.IsVisible&&NextButton is {IsVisible:true,IsPressed:false};
        void Tick(object? sender,EventArgs e){
            long? previous=lastTick;
            lastTick=Reading?Environment.TickCount64:null;
            if(previous is long start&&lastTick is long now)Elapse(now-start);
        }
        internal void Elapse(long ms){
            if(!Timed)return;
            remainingMs=Math.Max(0,remainingMs-Math.Max(0,ms));
            if(remainingMs==0){Advance(false);return;}
            string label=NextLabel;
            if(Screen!=null&&Screen.Values["ui.next"]!=label){
                Screen.Values["ui.next"]=label;
                if(NextButton is {} button)button.Content=label;
            }
        }
        void StopTimer(){timer.Stop();lastTick=null;}

        JsonNode? last;
        int through,index;
        bool paused,disposed,receiptSeen;
        string task="",direction="",rendered="";
        internal PetVisual? Follower=>plan.Str("portrait")==""?null:new("@guide:"+plan.Str("portrait"),plan.Str("speaker"),plan.Str("portrait"),false,false);
        internal bool Acknowledged {get;private set;}
        bool ReceiptShowing=>Showing&&pending.Peek().At("receipt")!=null;
        internal bool Finished {get;private set;}
        internal bool Showing => pending.Count>0 && !paused;
        internal string Title => pending.Peek().Str("title");
        internal Task Ready {get;}=Task.CompletedTask;
        internal bool Animated => portrait.Drawn;
        internal SharedUi? Screen {get;private set;}

        internal static DungeonStory Receipt(MainWindow host,Action done)=>new(host,new JsonObject(),
            new JsonObject{["speaker"]="Dungeon rewards",["book"]="@receipt"},_=>{},done);

        static bool HasContent(JsonNode p)=>!string.IsNullOrWhiteSpace(p.Str("cue"))||!string.IsNullOrWhiteSpace(p.Str("passage"));
        internal static DungeonStory? Create(MainWindow host,JsonNode map,Action<Point?> highlight,Action done){
            if(!map.Rows("stories").Any(HasContent))return null;
            var layout=host.catalog.Node(ProgressDoc,"guideStory");
            var guide=layout.Rows("guides").FirstOrDefault(g=>map.Rows("stories").Any(p=>p.Str("book")==g.Str("book")));
            if(layout==null||host.catalog.Node(ProgressDoc,"guideTask")==null)return null;
            return new(host,map,guide??new JsonObject{["generic"]=true},highlight,done);
        }

        DungeonStory(MainWindow host,JsonNode map,JsonNode plan,Action<Point?> highlight,Action done){
            this.host=host;this.map=map;this.plan=plan;this.highlight=highlight;this.done=done;
            var scene=host.catalog.Node(ProgressDoc,"guideStory");
            durationMs=Math.Clamp(scene.Int("autoAdvanceSeconds",5),0,60)*1000L;
            countdown=ReadCaption(scene,"countdown","{action} ({seconds}s)");
            timer.Tick+=Tick;
            if(plan.Str("portrait")!=""&&map.At("escort") is {} guide&&guide.Str("group")==plan.Str("book")&&guide.Rows("walkPath").Count()>1)
                Escort=new(guide);
            pages=map.Rows("stories").Where(p=>Generic?HasContent(p):p.Str("book")==plan.Str("book")).OrderBy(p=>p.Int("order")).ToArray();
            actors=map.Rows("objects").Where(o=>o.Str("encounterId")!="").ToLookup(o=>o.Str("encounterId"));
            var art=portrait.Sprites.GalleryEntries.FirstOrDefault(p=>p.Str("visualAssetKey")==plan.Str("portrait"));
            if(art!=null){portrait.Play(art,"idle");Ready=portrait.Prime();}
            overlay.SizeChanged+=(_,_)=>Render(true);
            overlay.Unloaded+=(_,_)=>Dispose();
            host.root.Children.Add(overlay);
        }

        void Start(){
            index=0;panels.Clear();remainingMs=durationMs;
            if(!pending.TryPeek(out var page))return;
            void Say(string who,string line){
                var text=line.Trim();
                while(text.Length>116){
                    int end=Math.Min(116,text.Length-32),cut=end;
                    while(cut>=42&&(text[cut]!=' '||!".!?".Contains(text[cut-1])))cut--;
                    if(cut<42)cut=text.LastIndexOf(' ',end);
                    if(cut<=32)cut=end;
                    panels.Add((who,text[..cut]));
                    text=text[cut..].Trim();
                }
                if(text.Length!=0)panels.Add((who,text));
            }
            string speaker=plan.Str("speaker");
            if(page.Str("escortLine") is {Length:>0} lineAtStop){Say(speaker,lineAtStop);return;}
            if(page.Str("receipt") is { Length:>0 } notice){Say(plan.Str("portrait")==""?Caption(Rewards,"speaker","Dungeon rewards"):speaker,notice);return;}
            if(page==pages[0])foreach(var line in (plan.At("intro") as JsonArray ?? []).OfType<JsonValue>())Say(speaker,line.ToString());
            var source=page.Str("source").Split(" · ",2);
            Say(Generic?page.Str("source"):source.Length==2?source[1]:ReadCaption(host.catalog.Node(ProgressDoc,"guideStory"),"source","Journal"),page.Str("cue"));
            foreach(var paragraph in page.Str("passage").Split("\n\n"))Say(Generic?page.Str("source"):source.Length==2?source[1]:ReadCaption(host.catalog.Node(ProgressDoc,"guideStory"),"source","Journal"),paragraph);
            Say(speaker,plan.At("lines").Str(page.Int("order").ToString()));
            if(panels.Count==0)panels.Add((speaker,page.Str("cue")));
        }

        void Advance(bool skip){
            if(!Showing||disposed)return;
            if(skip&&ReceiptShowing)return;
            StopTimer();remainingMs=durationMs;rendered="\0";
            if(skip||++index==panels.Count){
                if(ReceiptShowing)Acknowledged=true;
                last=pending.Dequeue();Start();
            }
            Render();
            if(!Showing&&Finished)done();
        }

        void Replay(){
            if(disposed||pending.Count!=0||Finished||paused||last==null)return;
            pending.Enqueue(last);Start();Render();
        }

        internal void Update(JsonNode state){
            if(disposed)return;
            var survey=state.At("exploration");
            var here=survey.At("here");
            var switches=survey.Rows("markers").Where(m=>m.Int("kind")==3).ToLookup(m=>m.Str("id"));
            var gates=(state.At("open") as JsonArray ?? []).OfType<JsonValue>().Select(n=>n.ToString()).ToHashSet();
            var hidden=(state.At("defeated") as JsonArray ?? []).OfType<JsonValue>().Select(n=>n.ToString()).ToHashSet();
            if(state.Bool("reviewClear")){
                pending.Clear();through=pages.Length;receiptSeen=false;Finished=true;
            }
            Finished|=state.Bool("completed");
            paused=!Finished&&(state.At("combat")!=null||state.Bool("encounterInProgress")||state.Rows("npcClocks").Any(n=>n.Bool("approaching")));
            // Catch up in authored order when someone else opens a gate.
            bool Matches(JsonNode p)=>p.Str("trigger") switch{
                "arrival"=>true,
                "area"=>here!=null&&(uint)(here.Int("x")-p.Int("x"))<p.Int("width")&&(uint)(here.Int("y")-p.Int("y"))<p.Int("height"),
                "activated"=>switches[p.Str("target")].Any(m=>m.Bool("opening")),
                "open"=>gates.Contains(p.Str("target")),
                "defeated"=>hidden.Contains(p.Str("target"))?observed.Contains(p.Str("target"))||state.Str("storyNotice").EndsWith(p.Str("cue"),StringComparison.Ordinal):Remember(p.Str("target")),
                "complete"=>Finished,
                _=>false
            };
            bool Remember(string id){observed.Add(id);return false;}
            bool empty=pending.Count==0;
            if(!receiptSeen&&state.Str("clearNotice") is {Length:>0} notice){
                pending.Enqueue(new JsonObject{["title"]=Caption(Rewards,"title","Clear rewards"),["receipt"]=notice});
                receiptSeen=true;
            }
            if(Generic){
                if(!state.Bool("reviewClear"))foreach(var page in pages)
                    if(Matches(page)&&delivered.Add(page.Str("id")))pending.Enqueue(page);
            }else{
                int latest=Array.FindLastIndex(pages,Matches);
                while(through<=latest)pending.Enqueue(pages[through++]);
            }
            if(Escort!=null&&state.Rows("npcClocks").FirstOrDefault(n=>n.Str("id")==map.At("escort").Str("id")) is {} row){
                Escort.Sync(row,Environment.TickCount64);
                if(!Finished&&!paused&&row.At("point")!=null&&row.Int("point")>=0&&row.Str("escortLine") is {Length:>0} line&&heard.Add(row.Int("point"))){
                    pending.Enqueue(new JsonObject{["escortLine"]=line,["order"]=-1-row.Int("point"),["book"]=plan.Str("book"),
                        ["title"]=through>0?pages[through-1].Str("title"):plan.Str("book")});
                }
            }
            if(empty&&pending.Count>0)Start();
            JsonNode? EnemyCell(JsonNode? actor){
                if(actor==null)return null;
                var sample=state.Rows("npcClocks").FirstOrDefault(row=>row.Str("id")==actor.Str("id")).Rows("pursuit").FirstOrDefault();
                return sample==null?actor.At("cell"):new JsonObject{
                    ["x"]=(int)Math.Floor(sample.Num("x")+.5),["y"]=(int)Math.Floor(sample.Num("y")+.5)};
            }
            if(here!=null&&!Finished)foreach(var step in plan.Rows("steps")){
                string key=step.Str("target");
                var cell=step.Str("kind") switch{
                    "page"=>pages.Skip(through).FirstOrDefault(p=>p.Int("order").ToString()==key),
                    "switch"=>switches[key].FirstOrDefault(m=>!m.Bool("opening")).At("cell"),
                    "fight"=>EnemyCell(actors[key].FirstOrDefault(o=>!hidden.Contains(o.Str("id")))),
                    "exit"=>map.At("exit"),
                    _=>null
                };
                if(cell==null)continue;
                int x=cell.Int("x")+cell.Int("width")/2,y=cell.Int("y")+cell.Int("height")/2;
                int dx=x-here.Int("x"),dy=y-here.Int("y");
                string bearing=(dy<0?"N":dy>0?"S":"")+(dx<0?"W":dx>0?"E":"");
                var distance=Math.Round(Math.Sqrt(dx*dx+dy*dy));
                var guide=host.catalog.Node(ProgressDoc,"guideTask");
                var location=distance==0?ReadCaption(guide,"here","Here"):ReadCaption(guide,"distance","{bearing}   {tiles} tiles")
                    .Replace("{bearing}",bearing).Replace("{tiles}",distance.ToString());
                direction=ReadCaption(guide,"direction","{name}   ·   {location}   ·   Replay")
                    .Replace("{name}",plan.Str("speaker")).Replace("{location}",location);
                task=step.Str("label");
                highlight(new Point(x,y));
                break;
            }
            Render();
        }

        void Render(bool resize=false){
            if(disposed)return;
            string key=Showing?$"{Title}/{index}/{pending.Peek().Int("order")}/{Leaving}":paused||Finished||plan.At("portrait")==null?"":direction+task;
            if(!resize&&rendered==key)return;
            if(!Timed)StopTimer();
            bool entering=Showing&&overlay.Background==null;
            rendered=key;
            overlay.Children.Clear();
            overlay.Background=null;
            if(key=="")return;
            bool payout=ReceiptShowing&&Rewards!=null;
            string id=payout?"dungeonRewards":Showing?"guideStory":"guideTask";
            var node=host.catalog.Node(ProgressDoc,id)!;
            if(UiCatalog.Frame(node,host.root.ActualWidth,host.root.ActualHeight,"Tablet") is not {} frame)return;
            var ui=Screen=new SharedUi(host.catalog,ProgressDoc,"Tablet",node.Str("when"));
            if(portrait.Parent is Panel parent)parent.Children.Remove(portrait);
            if(plan.Str("portrait")!="")ui.Factories["ui.actor"]=(_,_)=>portrait;
            if(Showing){
                host.held.Clear();
                overlay.Background=UiCatalog.Brush(node,"shade","#99101B30");
                ui.Values["ui.book"]=ReceiptShowing?Caption(Rewards,"book","DUNGEON CLEAR"):
                    Generic||pending.Peek().At("escortLine")!=null||pending.Peek()==pages[0]?pending.Peek().Str("book").ToUpperInvariant():
                    ReadCaption(node,"chapter","Chapter {number} / {total}").Replace("{number}",pending.Peek().Int("order").ToString()).Replace("{total}",pages.Length.ToString());
                ui.Values["ui.speaker"]=panels[index].Speaker;
                ui.Values["ui.title"]=Title;
                ui.Values["ui.count"]=$"{index+1} / {panels.Count}";
                ui.Values["ui.speech"]=panels[index].Text;
                actionText=index+1<panels.Count?
                    (ReceiptShowing?ReadCaption(Rewards,"continue","Continue"):Caption(node,"next","Continue")):
                    Finished&&pending.Count==1?ReadCaption(node,"leave","Leave"):ReceiptShowing?Caption(Rewards,"next","Got it"):ReadCaption(node,"onward","Onward");
                ui.Values["ui.next"]=NextLabel;
                ui.Actions["ui.next"]=()=>Advance(false);
                ui.Actions["ui.skip"]=()=>Advance(true);
            }else{
                ui.Values["ui.direction"]=direction;
                ui.Values["ui.task"]=task;
                ui.Actions["ui.frame"]=Replay;
            }
            var card=ui.Render(id,frame.Width,frame.Height);
            if(ReceiptShowing&&ui.Elements.TryGetValue("guide_skip",out var skip))skip.Visibility=Visibility.Hidden;
            card.HorizontalAlignment=HorizontalAlignment.Left;
            card.VerticalAlignment=VerticalAlignment.Top;
            card.Margin=new Thickness(frame.X,frame.Y,0,0);
            overlay.Children.Add(card);
            if(Timed&&!timer.IsEnabled){
                lastTick=Reading?Environment.TickCount64:null;
                timer.Start();
            }
            if(entering){
                overlay.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(360)));
                var slide=new TranslateTransform();
                card.RenderTransform=slide;
                slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(40,0,TimeSpan.FromMilliseconds(420)));
            }
            if(Showing&&ui.Elements.TryGetValue(payout?"reward_speech":"guide_speech",out var speech))speech.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)));
        }

        public void Dispose(){
            if(disposed)return;
            disposed=true;StopTimer();timer.Tick-=Tick;
            highlight(null);
            portrait.Sprites.Dispose();
            if(overlay.Parent==host.root)host.root.Children.Remove(overlay);
        }
    }
}
