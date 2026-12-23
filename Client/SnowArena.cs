using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    SnowArena? arena;
    void OpenArena(HashSet<string>? modes,string title,string queue="",string spawn=""){
        if(arena!=null||run==null||api==null)return;
        CloseHudMenu();held.Clear();arena=new(this){Allowed=modes,ArenaTitle=title,QueueId=queue,Spawn=spawn};arena.Open();
    }
    sealed partial class SnowArena(MainWindow host):FrameworkElement
    {
        internal HashSet<string>? Allowed;
        internal string ArenaTitle="",QueueId="",Spawn="";
        const string Doc="AdventurePrompts.editor.json";
        readonly Grid layer=new();
        readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(20)};
        HubConnection? link;
        SharedUi? ui;
        FrameworkElement? panel;
        readonly Dictionary<string,string> labels=[];
        JsonNode? rules,state;
        DungeonMap? terrain;
        JsonNode[] players=[],actors=[];
        long stamp,lastMove,until;
        string page="",mode="",hint="";
        int me;
        readonly List<(long At,JsonNode Effect)> bursts=[];
        readonly Dictionary<int,IndoorView.Guest> views=[];
        internal void Open(){
            layer.Children.Add(this);
            host.root.Children.Add(layer);Panel.SetZIndex(layer,10000);
            layer.SizeChanged+=(_,_)=>Layout();
            layer.Unloaded+=(_,_)=>Close();
            MouseLeftButtonDown+=(_,e)=>{Tap(e.GetPosition(this));e.Handled=true;};
            timer.Tick+=(_,_)=>{
                if(host.run==null||host.worldLifetime?.IsCancellationRequested!=false){Close();return;}
                if(page!="Match")return;
                long now=Environment.TickCount64;
                if(now-lastMove>=85){
                    lastMove=now;
                    bool Down(Key key)=>host.IsActive&&Keyboard.IsKeyDown(key);
                    var v=new Vector();
                    if(Down(Key.W)||Down(Key.Up))v.Y--;
                    if(Down(Key.S)||Down(Key.Down))v.Y++;
                    if(Down(Key.A)||Down(Key.Left))v.X--;
                    if(Down(Key.D)||Down(Key.Right))v.X++;
                    Send("move",v);
                }
                InvalidateVisual();
            };
            Show("Lobby");if(!host.preview)timer.Start();
        }
        internal void Close(){
            if(host.arena!=this)return;
            host.arena=null;timer.Stop();Stop();host.root.Children.Remove(layer);host.held.Clear();
        }
        void Stop(){
            var old=link;link=null;views.Clear();
            if(old!=null)_=Dispose(old);
            static async Task Dispose(HubConnection old){
                try{await old.InvokeAsync("Leave");}catch(Exception){}
                await old.DisposeAsync();
            }
        }
        void Show(string screen){
            page=screen;labels.Clear();
            if(page=="Lobby"){
                if(QueueId!="")labels["back"]="Back to map";
                if(ArenaTitle.Length>0)labels["title"]=ArenaTitle;
                if(Allowed!=null&&!Allowed.Contains("duel"))labels["line"]="Choose an available queue to join.";
            }
            Layout();InvalidateVisual();
        }
        void Layout(){
            if(page==""||layer.ActualWidth<1)return;
            if(panel!=null)layer.Children.Remove(panel);
            ui=new(host.catalog,Doc,"Phone","Snowgrounds · "+page);
            foreach(var (id,value) in labels)ui.Values["arena_"+id]=value;
            foreach(string key in new[]{"duel","teams","solo","guild","practice"}){
                if(Allowed!=null && !Allowed.Contains(key))ui.Hidden.Add("ui."+key);
                else ui.Actions["ui."+key]=()=>{if(link==null&&!host.preview)_=Join(key);};
            }
            foreach(string key in new[]{"back","exit","return"})ui.Actions["ui."+key]=Close;
            ui.Actions["ui.again"]=()=>{Stop();Show("Lobby");};
            string root="arena"+(page=="Match"?"Play":page);
            var b=ui.Box(host.catalog.Node(Doc,root)!,layer.ActualWidth,layer.ActualHeight)!.Value;
            if(page=="Match")ui.Hidden.Add("ui.stick");
            panel=ui.Render(root,b.Width,b.Height);
            panel.HorizontalAlignment=HorizontalAlignment.Left;panel.VerticalAlignment=VerticalAlignment.Top;
            panel.Margin=new Thickness(b.Left,b.Top,0,0);layer.Children.Add(panel);
            if(page!="Match")return;
            foreach(var (key,element) in ui.Elements){
                if(key==root||element is System.Windows.Controls.Button)continue;
                if(element is Grid g)g.Background=Brushes.Transparent;
                element.MouseLeftButtonDown+=(_,e)=>e.Handled=true;
            }
        }
        void SetCaption(string id,string value){
            labels[id]=value;
            if(ui?.Elements.GetValueOrDefault("arena_"+id) is Grid g&&g.Children[1] is TextBlock text){
                text.Text=value;text.ToolTip=null;
            }
        }
        async Task Join(string choice){
            var client=host.api!;
            var hub=new HubConnectionBuilder().WithUrl(client.Resolve("/realtime/arena"),client.ConfigureHub).Build();
            link=hub;mode=choice;var title=choice=="duel"?"1v1":choice;SetCaption("line","Joining "+title+"…");
            void Listen(string key,Action<JsonNode> apply)=>hub.On<string>(key,s=>{Dispatcher.BeginInvoke(new Action(()=>{
                if(link==hub&&host.arena==this)apply(JsonNode.Parse(s)!);
            }));});
            void Fail(string message){
                if(link!=hub||page=="Results")return;
                Stop();Show("Lobby");SetCaption("line",message.Length>100?message[^100..]:message);
            }
            Listen("Closed",_=>Fail("Arena closed. Speak to the marshal again."));
            Listen("Waiting",n=>SetCaption("line",$"Queued · {title} · {n.Int("count")} ready. Back cancels."));
            Listen("StartRound",Begin);
            Listen("Frame",Update);
            Listen("Reward",Reward);
            hub.Closed+=_=>Dispatcher.InvokeAsync(()=>Fail("Disconnected. Select the same mode within 15s to rejoin.")).Task;
            try{
                await hub.StartAsync(host.worldLifetime!.Token);
                if(link==hub){if(QueueId=="")await hub.InvokeAsync("Join",choice);else await hub.InvokeAsync("JoinQueue",QueueId,Spawn,choice);}
            }catch(Exception ex){Fail(ex.Message);}
        }
        void Begin(JsonNode n){
            me=n.Int("me");mode=n.Str("mode");rules=n.At("rules");actors=n.Rows("actors").ToArray();
            try{
                terrain=DungeonMap.Activity(rules.Str("layout"),host.preview?null:host.run?.Map,
                    host.preview?System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"arena-test.png")):null);
            }catch(Exception) when (!host.preview){
                Stop();Show("Lobby");SetCaption("line","Update the arena and host map before playing.");return;
            }
            players=[];views.Clear();bursts.Clear();state=null;
            for(int i=0;i<actors.Length;i++){
                JsonNode look;
                try{look=JsonNode.Parse(actors[i].Str("appearance"))??new JsonObject();}catch(System.Text.Json.JsonException){look=new JsonObject();}
                views[i]=new(i.ToString(),actors[i].Str("name"),look,default);
            }
            Show("Match");
        }
        void Reward(JsonNode n){
            int credit=n.Int("credit");
            SetCaption("reward",n.Bool("exhibition")?"Exhibition · no tokens":credit<0?"Reward could not be confirmed":!n.Bool("eligible")?mode=="practice"?"Practice · no tokens":"Participation requirement not met":
                credit==0?"Daily token limit reached":$"+{credit} Frostlight Tokens");
        }
        void Send(string action,Vector v,int id=-1){
            if(link is {State:HubConnectionState.Connected} hub)_=SendControl(hub,action,v,id);
            static async Task SendControl(HubConnection h,string action,Vector v,int id){
                try{await h.SendAsync("Control",action,v.X,v.Y,id);}catch(Exception)when(h.State!=HubConnectionState.Connected){}
            }
        }
        void Update(JsonNode n){
            if(page!="Match")return;
            foreach(string field in new[]{"piles","walls","shots"})if(n.At(field)==null&&state?.At(field) is {} priorField)n[field]=priorField.DeepClone();
            state=n;stamp=Environment.TickCount64;
            var prior=players;players=n.Rows("players").ToArray();
            var p=players[me];var scores=n.At("scores")!.AsArray();
            for(int i=0;i<players.Length;i++){
                var g=views[i];var q=players[i];
                g.From=prior.Length==0?World(q):World(prior[i]);g.To=World(q);g.Changed=stamp;
                if(g.To.X!=g.From.X)g.Right=g.To.X>g.From.X;
            }
            foreach(var f in n.Rows("fx")){
                double distance=(World(p)-World(f)).Length;
                string cue=f.Str("kind") switch{"throw"=>"SWING","hit"=>"ICE_HIT","freeze" or "crack"=>"ICE_CAST","pickup"=>"BUFF","thaw"=>"HEAL",_=>"ARROW_HIT"};
                if(distance<10&&!host.preview)host.audio.Play(cue,true,1-distance/11,3,1.05+Random.Shared.NextDouble()*.14);
                bursts.Add((stamp,f));
            }
            bool solo=mode=="solo";
            string Side(int i){
                if(mode!="duel")return i==0?rules.Str("team1","Frostfangs"):rules.Str("team2","Emberbells");
                var name=actors[i].Str("name").Trim();
                if(name.Length==0)return i==0?"Blue":"Red";
                return name[..Math.Min(9,name.Length)];
            }
            string blue=solo?"You  "+p.Int("score"):Side(0)+"  "+scores[0];
            string red=solo?"Leader  "+players.Max(x=>x.Int("score")):Side(1)+"  "+scores[1];
            SetCaption("blue",blue);SetCaption("red",red);
            int s=(Math.Max(0,n.Int("remaining"))+999)/1000;
            SetCaption("clock",(n.Bool("overtime")?"OT ":"")+$"{s/60}:{s%60:00}");
            int count=p.Int("ammo"),limit=rules.Int("capacity");
            SetCaption("ammo",new string('●',count)+new string('○',Math.Max(0,limit-count))+$"  {count}/{limit}");
            Cursor=count>0?Cursors.Cross:Cursors.Arrow;
            string Ms(string key)=>$"{p.Int(key)/1000.0:0.0}s";
            SetCaption("tip",p.Int("ice")>0?"Frozen · "+Ms("ice"):p.Int("take")>0?"Collecting · "+Ms("take"):
                stamp<until?hint:p.Int("shield")>0?"Protected · "+Ms("shield"):count==0?"Click a nearby pile and stand still":
                p.Int("cd")>0?"Next throw · "+Ms("cd"):$"Click to throw · {p.Int("hits")}/{rules.Int("freezeHits")} hits taken");
            InvalidateVisual();
            if(!n.Bool("done"))return;
            Show("Results");Cursor=Cursors.Arrow;
            int win=n.Int("winner");
            SetCaption("result",win<0?"Draw":solo||mode=="duel"?actors[win].Str("name")+" wins!":Side(win)+" win!");
            SetCaption("final",blue+"   ·   "+red);
            int hits=p.Int("score"),shots=p.Int("throws");
            SetCaption("stats",$"{hits} hits  ·  {shots} throws  ·  {hits*100/Math.Max(1,shots)}% accuracy\n{p.Int("frozen")} freezes  ·  {p.Int("thaws")} rescues\nLongest hit  {p.Num("best"):0.0} tiles");
            SetCaption("reward","Checking rewards…");
        }
        static Point World(JsonNode n)=>new(n.Num("x"),n.Num("y"));
        Point Center=>new(ActualWidth/2,ActualHeight/2);
        // Keep the standard phone pitch on large displays. Lobby art retains its viewport sizing.
        double Tile=>Math.Min(page=="Match"?48.0:double.PositiveInfinity,Math.Min(ActualWidth,ActualHeight)/8.3);
        Rect Sight {
            get {
                double w=Math.Min(Center.X,Tile*4.15),h=Math.Min(Center.Y,Tile*8.8);
                return new Rect(Center.X-w,Center.Y-h,2*w,2*h);
            }
        }
        Point Project(JsonNode n)=>Center+(World(n)-World(players[me]))*Tile;
        void Tap(Point at){
            if(page!="Match"||players.Length==0)return;
            var p=players[me];if(p.Int("ice")>0||p.Int("take")>0)return;
            var q=state.Rows("piles").Where(row=>Sight.Contains(Project(row))).OrderBy(x=>(Project(x)-at).Length).FirstOrDefault();
            if(q!=null&&(Project(q)-at).Length<Tile*.56&&(p.Int("ammo")==0||(World(p)-World(q)).Length<=1.45)){
                hint=p.Int("ammo")>=rules.Int("capacity")?"Already full":(World(p)-World(q)).Length>1.45?"Move closer to the pile":"Stand still to collect";
                until=Environment.TickCount64+800;
                Send("take",default,q.Int("id"));return;
            }
            if(p.Int("ammo")>0)Send("throw",(at-Center)/Tile);
        }
    }
}
