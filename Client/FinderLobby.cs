using System.Text.Json.Nodes;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class FinderSession
    {
        string boss="",bossRole="";
        SocialNotice? invitation;
        internal SocialNotice? Invitation=>Active&&host.indoor?.Editing!=true&&boss==""?invitation:null;
        int noticeSerial;
        long nextIndoorNotice;
        Task noticeRequest=Task.CompletedTask;
        internal void PartyChanged(){
            next=nextBoss=0;
            host.run?.RefreshGroup();
        }
        internal void Notice(bool manual=false){
            if(!Active||manual&&host.indoor!=null||boss!="")return;
            nextIndoorNotice=Environment.TickCount64+4000;
            var task=noticeRequest=LoadNotice(++noticeSerial,manual);
            if(manual||host.preview)Pending=task;
        }
        async Task LoadNotice(int serial,bool manual){
            bool Valid()=>Active&&serial==noticeSerial&&boss=="";
            try{
                var notice=await client.GetAsync(Bosses+"/current",token);
                if(!Valid())return;
                var evt=notice.At("activeEvent");
                string id=evt.Str("id"),name=evt.At("boss").Str("name"),check=notice.Str("readyCheckId");
                bool join=notice.Bool("canJoin");
                var server=Time(notice,"serverTimeUtc");
                var time=Time(evt,"closesAt")-server;
                var ready=Time(notice,"readyCheckEndsAt")-server;
                if(invitation?.Id!="summon:"+id||id==""||time<=TimeSpan.Zero||manual)invitation=null;
                void OpenEvent(){
                    if(!Active||boss!="")return;
                    Pending=host.indoor==null?OpenLobby(id):ToWorld(id,fromNotice:true);
                }
                startAllowed=notice.Bool("canStartNow")?id:"";
                nextMarker=0;
                bool accepted=priorEvent==id&&priorState is "confirm" or "ready";
                priorEvent=id;priorState=notice.Str("state");
                if(AtBoss){RenderStage();return;}
                if(id==""){
                    if(manual)await TestOptions(serial);
                    return;
                }
                if(priorState is "staged" or "fighting" or "fight_result"){
                    if(host.indoor==null&&id!=lastLeft)await EnterStage(id,accepted);
                    return;
                }
                if(manual){
                    announced=id;
                    if(startAllowed==id&&notice.Int("atSite")>0)StaffOptions(id,name,notice.Int("atSite"),join);
                    else if(!join)host.ShowInteractionNotice($"World Bosses require level {notice.Int("minimumLevel",40)} on your active class.");
                    else if(time<=TimeSpan.Zero)host.ShowInteractionNotice("The World Boss roster is locked.");
                    else await OpenLobby(id);
                }else if(notice.Str("state")=="confirm"&&check!=""&&notice.At("readyCheckEndsAt")!=null&&ready>TimeSpan.Zero){
                    invitation=new("ready:"+check,"ui526","Group ready check",name,"Your group is preparing to teleport to the boss.",
                        DateTimeOffset.UtcNow+ready,OpenEvent,Primary:"Review Ready Check");
                }else if(time>TimeSpan.Zero&&id!=announced&&id!=lastLeft){
                    announced=id;
                    invitation=new("summon:"+id,"ui517","World Boss",name,join?"The boss has been summoned. Form a group before the shield drops.":
                        $"The boss has been summoned. Join World Boss groups at level {notice.Int("minimumLevel",40)}.",
                        DateTimeOffset.UtcNow+time,OpenEvent,Primary:join?"Join Fight":"");
                }
            }catch(Exception e){if(Valid()&&manual)host.ShowInteractionNotice(e.Message);}
        }
        JsonNode? lobby;
        int bossRevision;
        bool lobbyBusy;
        long nextBoss,received;
        TextBlock? timer;
        string State=>lobby.At("lobby").At("finder").Str("state","outside");
        static DateTimeOffset Time(JsonNode? n,string key)=>DateTimeOffset.TryParse(n.Str(key),out var time)?time:DateTimeOffset.UtcNow;
        void BossBoard(JsonNode notice){
            var evt=notice.At("activeEvent");
            bool open=evt!=null&&Time(notice,"serverTimeUtc")<Time(evt,"closesAt");
            string status=evt==null?"Check back when a world boss is summoned.":!open?"The roster is locked.":
                !notice.Bool("canJoin")?$"Requires level {notice.Int("minimumLevel",40)} on your active class.":
                "Open the finder to leave the tavern and return to the map.";
            var rows=new List<Row>{new("bossName",evt.At("boss").Str("name","No active summons")),new("status",status)};
            if(open&&notice.Bool("canJoin")&&evt.Str("id")!="")rows.Add(new("finder","Open group finder",()=>Pending=ToWorld(evt.Str("id"))));
            rows.Add(new("dungeonBoard","Dungeon board",()=>Pending=LoadBoard(false)));
            Page("ui363",rows);
        }
        async Task ToWorld(string id,bool fromNotice=false){
            if(!Active||changing||(fromNotice?host.tradePrompt!=null:!Open))return;
            if(!fromNotice)host.CloseTradePrompt();
            await host.TravelRoom(false);
            if(host.MyCharacterId==owner&&host.indoor==null&&host.finder is {} nextSession&&nextSession.Active)
                await nextSession.OpenLobby(id);
        }
        internal Task OpenLobby(string id){
            if(!Active||AtBoss||host.tradePrompt!=null||lobbyBusy)return Task.CompletedTask;
            invitation=null;noticeSerial++;host.ClearSocialNotice();boss=id;bossRole="";bossRevision++;
            RequestLobby();
            return Pending;
        }
        void Action(string name,string? choice=null,string? group=null,string? ready=null){
            if(!Open||!Active||boss=="")return;
            var body=new JsonObject{["action"]=name};
            if(choice!=null)body["role"]=choice;
            if(group!=null)body["groupId"]=group;
            if(ready!=null)body["readyCheckId"]=ready;
            RequestLobby(body);
        }
        void RequestLobby(JsonObject? body=null){
            if(lobbyBusy&&body==null)return;
            if(writingBoss)return;
            Pending=LoadLobby(body);
        }
        bool writingBoss;
        async Task LoadLobby(JsonObject? body){
            int serial=++bossRevision;
            string path=Bosses+"/"+Uri.EscapeDataString(boss);
            bool Valid()=>Active&&serial==bossRevision&&(host.tradePrompt==null||Open);
            lobbyBusy=true;writingBoss=body!=null;
            try{
                if(body.Str("action")=="summon_assistant"){
                    if(!CanAdd)return;
                    var snapshot=await AssistantCommand(client,body.Str("role"),token);
                    if(!Valid())return;
                    host.socialRevision++;host.nextSocialRefresh=DateTime.MinValue;
                    host.partyState=snapshot;host.RenderPartyHud();host.chat?.Changed();host.mercs?.Sync();
                    body=null;
                }
                var data=body==null?await client.GetAsync(path,token):await client.PostAsync(path+"/action",body,token);
                if(!Valid())return;
                if(body.Str("action")=="leave"||data.At("fight")!=null||data.At("lobby").At("site")!=null){
                    string id=boss;
                    bool teleport=(data.At("lobby")??lobby.At("lobby")) is {} current&&!current.Bool("isSummoner");
                    if(Open)host.CloseTradePrompt();
                    boss="";
                    lobbyBusy=writingBoss=false;
                    if(body.Str("action")!="leave")await EnterStage(id,teleport);
                    return;
                }
                if(data.At("lobby").At("finder")==null)throw new InvalidOperationException("The World Boss roster is unavailable.");
                received=Environment.TickCount64;
                bool same=lobby!=null&&State==data.At("lobby").At("finder").Str("state");
                lobby=data;
                if(!dialog||body!=null||!same||scene=="ui1224")DrawLobby();
            }catch(Exception e){
                if(!Valid())return;
                bool ended=e is ApiException{Code:"event_unavailable"};
                if(ended||lobby==null){
                    if(Open)host.CloseTradePrompt();
                    boss="";
                    host.ShowInteractionNotice(ended?"The World Boss event has ended.":e.Message);
                }else Prompt("ui1354",e.Message,DrawLobby);
            }finally{
                if(serial==bossRevision){
                    lobbyBusy=writingBoss=false;nextBoss=Environment.TickCount64+2500;
                    if(!Open)boss="";
                }
            }
        }
        DateTimeOffset Now=>Time(lobby.At("lobby").At("finder"),"serverTimeUtc").AddMilliseconds(Environment.TickCount64-received);
        bool Enrollment=>Now<Time(lobby.At("lobby").At("event"),"closesAt");
        string Countdown(){
            var roster=lobby.At("lobby").At("finder");
            bool checking=State is "ready" or "confirm"&&roster.Str("readyCheckEndsAt")!="";
            if(!checking&&!Enrollment)return "Roster locked";
            var end=checking?Time(roster,"readyCheckEndsAt"):Time(lobby.At("lobby").At("event"),"closesAt");
            long seconds=Math.Max(0,(long)Math.Ceiling((end-Now).TotalSeconds));
            return (checking?"Ready check  ":"Summon completes in ")+$"{seconds/60}:{seconds%60:00}";
        }
        void UpdateTimer(){
            if(lobby==null||timer==null||!Open||dialog)return;
            if(wasOpen!=Enrollment){DrawLobby();return;}
            timer.Text=Countdown();timer.ToolTip=null;
        }
        bool wasOpen;
        bool CanAdd=>host.CanManageAssistants&&host.assistantAccess.Summon&&State=="outside"&&Enrollment&&
            host.partyState!=null&&(host.partyState.At("party") is not {} party||party.Bool("canDisband")&&party.Rows("members").Count()<party.Int("maximumMembers",5));
        void ChooseAssistant()=>Options("ui1224",new[]{"tank","healer","damage","support"}
            .Select(role=>(RoleName(role),(Action)(()=>Action("summon_assistant",role=="damage"?"dps":role)))),DrawLobby);
        void Options(string id,IEnumerable<(string Label,Action Click)> choices,Action close){
            var frame=host.catalog.Node(Prompts,id)!.DeepClone();
            var ui=new SharedUi(host.catalog,Prompts,"Phone",frame.Str("when"));
            var template=frame.Rows("children").Single(n=>n.Str("binding")=="ui.option");
            if(id=="ui1327")ui.Hidden.Add("ui.message");
            var buttons=new List<JsonNode>();
            double step=frame.Rows("children").Single(n=>n.Str("binding")=="ui.negative").Num("y")-template.Num("y");
            if(id=="ui1327"){
                double start=frame.Rows("children").Single(n=>n.Str("binding")=="ui.message").Num("y");
                double gap=template.Num("y")-start;
                template["y"]=start;frame["h"]=frame.Num("h")-gap;
            }
            foreach(var (label,click) in choices){
                var n=template.DeepClone();n["y"]=template.Num("y")+buttons.Count*step;
                var scope=new SharedUi(host.catalog,Prompts,"Phone",ui.Scene);
                scope.Values["ui.option"]=label;
                scope.Actions["ui.option"]=click;
                ui.RowScopes[n]=scope;buttons.Add(n);
            }
            var cancel=frame.Rows("children").Single(n=>n.Str("binding")=="ui.negative");
            double extra=(buttons.Count-1)*step;
            cancel["y"]=template.Num("y")+step+extra;frame["h"]=frame.Num("h")+extra;
            ui.Collections["ui.frame"]=()=>frame.Rows("children").SelectMany(n=>n==template?buttons.AsEnumerable():new[]{n});
            ui.Actions["ui.negative"]=close;
            Present(id,ui,frame,close);
        }
        void DrawLobby(){
            var data=lobby!.At("lobby");
            var roster=data.At("finder");
            var members=roster.At("myGroup").Rows("members").ToArray();
            bool open=wasOpen=Enrollment;
            bool summoner=data.Bool("isSummoner");
            var rows=new List<Row>{new("timer",Countdown()),
                new("count",$"{roster.Int("inFinder")} in finder   ·   {roster.Int("atSite")} at boss   ·   {roster.Int("capacity")} seats")};
            string id=State switch{"waiting"=>"ui386","grouped"=>"ui399","confirm"=>"ui413","ready"=>"ui426","staged"=>"ui437",_=>"ui376"};
            // Android adds untagged information even where the scene has no message row.
            // Keep it with the nearest authored informational text, never a selectable button.
            void Note(string text){
                if(State is "waiting" or "confirm" or "ready"&&!rows.Any(r=>r.Key=="message"))rows.Add(new("message",text));
                else {int i=rows.FindLastIndex(r=>r.Click==null);rows[i]=rows[i] with{Text=rows[i].Text+"\n"+text};}
            }
            if(members.Length>0&&State is not ("outside" or "waiting")){
                rows.Add(new("members","Your group"));
                int i=0;
                foreach(var member in members){
                    string state=member.Str("state");
                    string status=member.Bool("isAssistant")&&state!="staged"?"Joins with party":state switch{
                        "staged"=>"at boss","ready"=>"Ready","confirm"=>"Awaiting reply",_=>""};
                    rows.Add(new(i++==0?"member":"member2",string.Join("  /  ",new[]{member.Str("name"),RoleName(member.Str("role")),status}.Where(s=>s!=""))));
                }
            }
            var check=roster.Str("readyCheckId");
            switch(State){
                case "outside":
                    if(!open){Note("The roster is locked.");break;}
                    var ai=host.partyState.At("party").Rows("members").Where(m=>m.Str("memberKind")=="party_assistant").Select(m=>m.Str("displayName")).ToArray();
                    if(ai.Length>0)Note("AI Players joining with your party: "+string.Join(", ",ai));
                    if(CanAdd)rows.Add(new("assistant","Add AI Player",ChooseAssistant));
                    var roles=Strings(lobby!,"roles");
                    if(!roles.Contains(bossRole))bossRole=roles.FirstOrDefault()??"";
                    rows.Add(new("roleTitle","Choose your role"));
                    Roles(rows,roles,bossRole,key=>{bossRole=key;DrawLobby();});
                    rows.Add(new("join","Find a Group",()=>Action("queue",bossRole),bossRole!=""));
                    break;
                case "waiting": Note("Waiting for a seat. The finder will place you when a group can take you.");break;
                case "grouped": if(open)rows.Add(new("start","Join Fight",()=>Action("start_ready")));break;
                case "confirm":case "ready":
                    if(check=="")break;
                    if(State=="confirm"){
                        Note(summoner?"Confirm that you are ready at the summon site.":"Confirm that you are ready to travel with your group.");
                        rows.Add(new("ready",summoner?"Ready at Boss":"Ready to Teleport",()=>Action("ready",ready:check)));
                    }else Note("Ready. Waiting for your group to finish the check.");
                    rows.Add(new("decline",State=="confirm"?"Decline":"Cancel Readiness",()=>Action("decline",ready:check)));
                    break;
                case "staged":
                    if(open&&members.Any(m=>m.Str("state")!="staged")){
                        if(check=="")rows.Add(new("start","Start Group Ready Check",()=>Action("start_ready")));
                        else Note("Waiting for the rest of your group.");
                    }
                    break;
            }
            if(State is "waiting" or "grouped" or "staged")rows.Add(new("leave",State=="staged"?"Return to World Map":"Leave Finder",()=>Action("leave")));
            if(open&&State!="staged"){
                rows.Add(new("open","Open groups"));
                if(!roster.Rows("openGroups").Any())Note("No other groups have open seats.");
                foreach(var g in roster.Rows("openGroups")){
                    int n=g.Int("openSeats");
                    var needed=string.Join(", ",Strings(g,"openRoles").Select(RoleName));
                    string text=$"Group {g.Int("number")} · {n} open seat"+(n==1?"":"s")+(needed==""?"":" · "+needed);
                    if(roster.Bool("canMove"))rows.Add(new("move",text,()=>Action("move",group:g.Str("id"))));
                    else Note(text);
                }
            }
            Page(id,rows,data.At("event").At("boss").Str("name","Group Finder"));
        }
    }
}
