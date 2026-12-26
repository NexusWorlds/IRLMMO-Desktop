using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    FinderSession? finder;
    sealed partial class FinderSession(MainWindow host,GameApi client,string owner,CancellationToken token)
    {
        const string Doc="Finder.editor.json", Prompts="AdventurePrompts.editor.json";
        const string Endpoint="/api/game/dungeon-finder", Bosses="/api/game/world-bosses";
        bool Current=>host.finder==this&&!token.IsCancellationRequested&&host.MyCharacterId==owner;
        bool Active=>Current&&!host.InProcedural&&!host.CombatOwnsInput&&!host.changingRoom&&!host.changingFloor&&(host.run?.FinderActive==true||host.run==null&&host.indoor?.Scene?.Dungeon==null);
        bool Open=>window!=null&&host.tradePrompt==window;
        FrameworkElement? window;
        ScrollViewer? scroll;
        JsonNode? catalogue,queue;
        string scene="",role="";
        string? dungeon,dungeonType;
        bool changing,polling,travelling;
        int revision;
        long next,second;
        internal Task Pending {get;private set;}=Task.CompletedTask;
        bool CanFestival=>host.run==null&&Active&&!AtBoss&&!changing&&!travelling&&queue==null;
        internal Task FestivalLookup{get;private set;}=Task.CompletedTask;
        internal void CheckFestival(Func<bool> open,Action show){
            if(CanFestival)FestivalLookup=LookupFestival(open,show);
        }
        async Task LookupFestival(Func<bool> open,Action show){
            bool Live()=>CanFestival&&open();
            JsonNode? access;
            try{
                try{access=await client.GetAsync(Endpoint+"/festival",token);}
                catch(Exception e) when(e is System.Net.Http.HttpRequestException or TaskCanceledException ||
                    e is ApiException apiError&&(int)apiError.Status>=500){
                    await Task.Delay(350,token);
                    if(!Live())return;
                    access=await client.GetAsync(Endpoint+"/festival",token);
                }
            }catch(ApiException e) when((int)e.Status==404){return;}
            catch(Exception){
                if(Live())host.ShowInteractionNotice("Couldn’t check festival access. Reopen Social to retry.");
                return;
            }
            if(!Live())return;
            if(access.Bool("available"))show();
            else if(access.Str("reason") is {Length:>0} reason)host.ShowInteractionNotice(reason);
        }
        internal void EnterFestival(){if(CanFestival)Change("festival");}
        internal void Tick(long now){
            if(panel!=null)panel.Visibility=Active&&!AtBoss?Visibility.Visible:Visibility.Collapsed;
            if(!Active||travelling||!host.IsActive&&!host.preview)return;
            if(host.indoor==null)BossTick(now);
            else if(host.run==null&&now>=nextIndoorNotice&&noticeRequest.IsCompleted&&boss=="")Notice();
            if(AtBoss)return;
            if(now>=second){second=now+1000;ShowQueue();UpdateTimer();}
            if(boss!=""&&Open&&!dialog&&!lobbyBusy&&now>=nextBoss)RequestLobby();
            if(!changing&&!polling&&now>=next)Poll();
        }
        internal void Poll(){
            if(!Active||AtBoss||changing||polling||travelling)return;
            Pending=Status(null);
        }
        void Change(string action,string? ticket=null,string? selected=null){
            if(!Active||AtBoss||changing||travelling||(action is "queue" or "role")&&role=="")return;
            if(ticket!=null&&(ticket!=Check?.Str("id")||action=="declineReady"&&Check.Bool("leader")))return;
            bool service=catalogue.At("spawn")!=null && action is ("queue" or "role");
            if(Open)host.CloseTradePrompt();
            var body=new JsonObject{["action"]=action,["role"]=action switch{"festival" or "leave" or "declineReady"=>null,"ready"=>selected,_=>role},
                ["dungeonId"]=action=="queue"?dungeon:null,["dungeonType"]=action=="queue"?dungeonType:null,
                ["offerId"]=action is "accept" or "decline"?queue.At("offer").Str("offerId"):null};
            if(service){
                body["action"]=action=="role"?"serviceRole":"serviceQueue";
                body["dungeonId"]=dungeon;
            }
            if(ticket!=null)body["readyCheckId"]=ticket;
            Pending=Status(body);
        }
        async Task Status(JsonObject? command){
            bool write=command!=null;
            if(write){revision++;changing=true;EnableLeave(false);}else polling=true;
            int serial=revision;
            next=Environment.TickCount64+3000;
            try{
                var data=write?await client.PostAsync(Endpoint,command!,token):await client.GetAsync(Endpoint,token);
                if(!Active||AtBoss||revision!=serial)return;
                bool changed=(queue==null)!=(data.At("queue")==null);
                var previous=Check;
                queue=data.At("queue");
                stale=false;
                ShowQueue();
                string id=data.At("travel").Str("runId");
                if(string.IsNullOrWhiteSpace(id)){
                    UpdateConfirmation(previous);
                    if(changed&&Open&&reviewing==null&&catalogue!=null&&!dialog&&scene is "ui337" or "ui348" or "ui355")DrawBoard();
                }
                if(!string.IsNullOrWhiteSpace(id)&&!travelling&&host.run==null&&host.CanEnterRun){
                    travelling=true;
                    if(Open)host.CloseTradePrompt();
                    await host.EnterRun(client,id,token);
                }
            }catch(Exception e){
                if(!Active||revision!=serial)return;
                if(command?.At("readyCheckId")!=null){asked=null;next=0;}
                if(write||travelling)host.ShowInteractionNotice(e.Message);
                else stale=true;
            }
            finally{
                if(write){changing=false;EnableLeave(true);}else polling=false;
                travelling=false;
            }
        }
        internal void Board(){
            if(Active&&!changing&&!travelling&&host.tradePrompt==null&&Check!=null){Review();return;}
            if(Active&&!changing&&!travelling&&host.indoor?.Tavern==true&&host.tradePrompt==null)
                Pending=LoadBoard(false);
        }
        async Task LoadBoard(bool bosses){
            if(changing||!Active)return;
            changing=true;
            var origin=host.tradePrompt;
            bool Valid()=>Active&&host.indoor?.Tavern==true&&host.tradePrompt==origin;
            try{
                var data=await client.GetAsync(bosses?Bosses+"/current":Endpoint+"/catalogue",token);
                if(!Valid())return;
                if(bosses){BossBoard(data);return;}
                catalogue=data;
                var roles=Strings(data,"roles");
                role=roles.Contains(data.Str("preferredRole"))?data.Str("preferredRole"):roles.FirstOrDefault()??"";
                dungeon=dungeonType=null;
                DrawBoard();
            }catch(Exception e){
                if(!Valid())return;
                if(bosses)Prompt("ui1354",e.Message,DrawBoard);
                else host.ShowInteractionNotice(e.Message);
            }finally{changing=false;}
        }
        static string[] Strings(JsonNode value,string key)=>value.At(key) is JsonArray a?a.OfType<JsonValue>().Select(v=>v.ToString()).Where(s=>s!="").ToArray():[];
        static string RoleName(string key)=>key switch{"tank"=>"Tank","damage"=>"DPS","support"=>"Support","healer"=>"Healer",_=>key};
        static string Choice(bool selected,string text)=>(selected?"◉    ":"○    ")+text;
        sealed record Row(string Key,string Text,Action? Click=null,bool Enabled=true);
        void Roles(List<Row> rows,string[] roles,string selected,Action<string> select){
            for(int i=0;i<roles.Length;i++){
                string key=roles[i];
                rows.Add(new(i==0?"role":"roleAlt",Choice(selected==key,RoleName(key)),()=>select(key)));
            }
        }
        internal void Service(JsonNode offer){
            if(!Active||host.run==null||changing||travelling)return;
            if(Check!=null){Review();return;}
            var options=offer.Rows("dungeons").ToArray();
            if(options.Length!=1||options[0].Str("id")=="")return;
            catalogue=offer;
            dungeon=options[0].Str("id");
            dungeonType=null;
            var roles=Strings(offer,"roles");
            role=roles.Contains(offer.Str("preferredRole"))?offer.Str("preferredRole"):roles.FirstOrDefault()??"";
            DrawBoard();
        }
        void DrawBoard(){
            var data=catalogue!;
            bool service=data.At("spawn")!=null;
            var rows=service?new List<Row>():new List<Row>{new("bossBoard","World bosses",()=>Pending=LoadBoard(true))};
            if(!service&&data.Rows("rituals").Any())rows.Add(new("rituals","World Boss Ritual Recipes",Recipes));
            var options=data.Rows("dungeons").Where(d=>d.Str("id")!="").ToArray();
            bool leader=data.Bool("canQueue");
            if(queue!=null||options.Length==0){
                rows.Add(new("message",queue!=null?"Your group is already queued.":"Complete a dungeon's unlock quest to see it here."));
                Page("ui355",rows);
                return;
            }
            if(!leader)rows.Add(new("message","Your party leader can join the queue."));
            rows.Add(new("roleTitle","Preferred role"));
            Roles(rows,Strings(data,"roles"),role,key=>{role=key;DrawBoard();});
            if(leader){
                var types=options.Select(d=>d.Str("dungeonType")).Where(x=>x!="").Distinct().ToArray();
                if(!service&&types.Length>0)rows.Add(new("type","Type • "+(dungeonType??"Any")+"  ›",()=>{
                    dungeonType=types.ElementAtOrDefault(Array.IndexOf(types,dungeonType)+1);
                    dungeon=null;DrawBoard();
                }));
                rows.Add(new("dungeonTitle","Dungeon"));
                if(!service)rows.Add(new("random",Choice(dungeon==null,"Random Dungeon"),()=>{dungeon=null;DrawBoard();}));
                foreach(var d in options.Where(d=>dungeonType==null||d.Str("dungeonType")==dungeonType)){
                    int minutes=d.Int("targetMinutes");
                    string prefix=d.Str("stage") is "Test" or "Pre-Release" ? $"[{d.Str("stage")}] " : "";
                    string name=$"{prefix}{d.Str("name")}  ·  Lv {d.Int("minimumRecommendedLevel")}–{d.Int("maximumRecommendedLevel")}";
                    if(minutes>0)name+=$"  ·  ~{minutes} min";
                    if(d.Str("partySummary")!="")name+="\n"+d.Str("partySummary");
                    if(!string.IsNullOrWhiteSpace(d.Str("description")))name+="\n"+d.Str("description");
                    rows.Add(new("dungeon",Choice(dungeon==d.Str("id"),name),()=>{dungeon=d.Str("id");DrawBoard();}));
                }
                rows.Add(new("queue","Join Dungeon Queue",()=>Change("queue"),role!=""));
            }else rows.Add(new("preference","Save Preferred Role",()=>Change("role"),role!=""));
            Page(leader?"ui337":"ui348",rows);
        }
        void Recipes(){
            var data=catalogue!;
            var parts=new List<string>{$"Find rare reagents in level {data.Int("ritualDungeonLevel",48)}+ dungeons. Bramble offers a daily ritual at level {data.Int("ritualQuestLevel",50)}."};
            foreach(var r in data.Rows("rituals"))
                parts.Add(r.Str("questTitle")+" · "+r.Str("itemName")+"\n"+string.Join("\n",r.Rows("ingredients").Select(i=>$"{i.Int("quantity")} x {i.Str("name")} · {i.Str("source")}")));
            Prompt("ui1358",string.Join("\n\n",parts),DrawBoard);
        }
        void Page(string id,List<Row> rows,string? heading=null){
            var frame=host.catalog.Node(Doc,id)!;
            var list=frame.Rows("children").Single(n=>n.Str("binding")=="ui.list");
            var ui=new SharedUi(host.catalog,Doc,"Phone",frame.Str("when"));
            if(heading!=null)ui.Values["ui.heading"]=heading;
            ui.Actions["ui.close"]=()=>Back();
            var items=new List<JsonNode>();
            foreach(var row in rows){
                var template=list.Rows("children").Single(n=>n.Str("binding")=="ui."+row.Key);
                var node=template.DeepClone();
                var scope=new SharedUi(host.catalog,Doc,"Phone",ui.Scene);
                var key=node.Str("binding");
                scope.Values[key]=row.Text;
                if(row.Key=="dungeon"||row.Key=="message"&&reviewing!=null){
                    var label=SharedUi.Text(node,row.Text);
                    label.Measure(new Size(286,double.PositiveInfinity));
                    node["h"]=Math.Max(node.Num("h"),label.DesiredSize.Height+22);
                }
                if(row.Click!=null)scope.Actions[key]=row.Click;
                if(!row.Enabled)scope.Disabled.Add(key);
                ui.RowScopes[node]=scope;
                items.Add(node);
            }
            ui.Collections["ui.list"]=()=>items;
            double offset=scene==id?scroll?.VerticalOffset??0:0;
            Present(id,ui,frame);
            scroll=(ui.Elements[list.Str("id")] as Grid)?.Children.OfType<ScrollViewer>().SingleOrDefault();
            if(offset>0)scroll?.ScrollToVerticalOffset(offset);
            timer=null;
            if(items.FirstOrDefault(n=>n.Str("binding")=="ui.timer") is {} t)
                timer=(ui.RowScopes[t].Elements[t.Str("id")] as Grid)?.Children.OfType<TextBlock>().SingleOrDefault();
        }
        bool dialog;
        Action? goBack;
        void Present(string id,SharedUi ui,JsonNode frame,Action? back=null){
            if(Open){host.promptDismissed=null;host.CloseTradePrompt();}
            host.held.Clear();host.ShowPrompt(ui,frame);
            window=host.tradePrompt;scene=id;goBack=back;dialog=back!=null;
            host.promptDismissed=()=>{window=null;reviewing=null;scene=boss="";goBack=null;dialog=false;scroll=null;timer=null;lobby=null;lobbyBusy=writingBoss=false;bossRevision++;};
        }
        void Prompt(string id,string message,Action back,Action? accept=null,string doc=Prompts,string? title=null){
            var frame=host.catalog.Node(doc,id)!.DeepClone();
            var ui=new SharedUi(host.catalog,doc,"Phone",frame.Str("when"));
            if(title!=null)ui.Values["ui.title"]=title;
            ui.Hidden.Add("ui.custom");
            ui.Actions["ui.negative"]=back;
            ui.Actions["ui.positive"]=accept??back;
            var body=frame.Rows("children").Single(n=>n.Str("binding")=="ui.message");
            var box=ui.Box(frame,PhoneW,PhoneH)!.Value;
            var area=ui.Box(body,box.Width,box.Height)!.Value;
            var label=SharedUi.Text(body,message);
            label.Measure(new Size(area.Width,double.PositiveInfinity));
            double extra=Math.Clamp(Math.Ceiling(label.DesiredSize.Height)-area.Height,0,PhoneH-box.Height);
            if(label.DesiredSize.Height>area.Height+extra)
                ui.Controls["ui.message"]=new ScrollViewer{Content=label,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
            else ui.Values["ui.message"]=message;
            body["h"]=area.Height+extra;frame["h"]=box.Height+extra;
            foreach(var n in frame.Rows("children").Where(n=>n.Num("y")>area.Y))n["y"]=n.Num("y")+extra;
            Present(id,ui,frame,back);
        }
        internal bool Back(){
            if(!Open)return false;
            if(goBack!=null)goBack();
            else if(boss!=""&&State is "confirm" or "ready")Prompt("ui1267","Leaving gives up your place in the raid group.",DrawLobby,()=>Action("leave"));
            else host.CloseTradePrompt();
            return true;
        }
    }
}
