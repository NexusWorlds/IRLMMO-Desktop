using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    // Exercise the original overlapping-hit regression even though idle formation
    // now moves actors apart. Recreate the instant two moving hires pass each other.
    internal void CloseHirePair(){
        if(!Preview)throw new InvalidOperationException("Preview only");
        var lead=FindActor("assistant","hire")!;
        var near=assistantTracks["hire"].ToGeo(Pixel(lead.Point,Zoom)+new Vector(34,24));
        presentedActors=presentedActors.Select(a=>a.Kind=="assistant"&&a.Id=="bot"?a with{Point=near}:a).ToArray();
    }
    internal void CheckPartyRoute(Action<string,int,int> render){
        if(!Preview)throw new InvalidOperationException("Preview only");
        var original=position;var look=facingRight;
        long now=Environment.TickCount64;
        var origin=Pixel(position,Zoom);
        var route=assistantTracks.Values.First();
        try{
            foreach(var (name,step) in new[]{("east",new Vector(1,0)),("north",new Vector(0,-1)),("south",new Vector(0,1))}){
                // Let the player pass even the farthest initial spawn before checking rear clearance.
                for(int i=0;i<260;i++){
                    origin+=step;
                    position=route.ToGeo(origin);
                    RefreshActorPositions(now+=20);
                }
                var group=presentedActors.Where(a=>a.Kind=="assistant").ToArray();
                if(group.Length!=4||group.Any(a=>Vector.Multiply(Pixel(a.Point,Zoom)-origin,step)>-32))
                    throw new InvalidOperationException("Companion ahead of leader going "+name+" "+string.Join(" / ",group.Select(a=>Pixel(a.Point,Zoom)-origin)));
                var feet=group.Select(a=>Pixel(a.Point,Zoom)-origin).ToArray();
                for(int j=0;j<feet.Length;j++){
                    var delta=feet[j];
                    if(delta.Length>157||feet.Take(j).Any(other=>(other-delta).Length<32))
                        throw new InvalidOperationException("Party crowded or straggling heading "+name+" "+string.Join(" / ",feet));
                }
                InvalidateVisual();render("smoke-world-follow-"+name+".png",1440,900);
            }
        }finally{
            position=original;facingRight=look;assistantTracks.Clear();
            followers.Sample([],Zoom,now+1);RefreshActorPositions(Environment.TickCount64);
        }
    }
    internal async Task CheckPetFrames(){
        if(!Preview)throw new InvalidOperationException("Preview only");
        RefreshActorPositions(Environment.TickCount64);
        foreach(var pet in new[]{ActiveCompanion!,ActiveClassPet!}){
            var actor=FindActor(pet.ClassPet?"class_pet":"companion",localActorId+":"+pet.Id)
                ??throw new InvalidOperationException("Missing follower "+pet.Id);
            bool ready=false;
            for(int i=0;i<80&&!ready;i++){
                using(var dc=new DrawingGroup().Open())ready=DrawActorVisual(dc,actor,new Point(100,100));
                if(!ready)await Task.Delay(25);
            }
            if(!ready)throw new InvalidOperationException("Missing pet frames for "+actor.VisualAssetKey);
        }
        InvalidateVisual();
    }
}

public sealed partial class MainWindow
{
    static void VerifyMerc(bool ok,string reason){
        if(!ok)throw new InvalidOperationException("AI party / "+reason);
    }
    void LayoutMerc(){
        root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
    }
    static IEnumerable<Button> MercButtons(DependencyObject node){
        if(node is Button button)yield return button;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
            foreach(var child in MercButtons(VisualTreeHelper.GetChild(node,i)))yield return child;
    }
    static GameApi MockMerc(Func<string,JsonNode,JsonNode> reply){
        var handler=new SelfTest.FakeHandler{Handle=async request=>{
            string path=request.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}""");
            return SelfTest.Json(reply(path,JsonNode.Parse(await request.Content!.ReadAsStringAsync())!).ToJsonString());
        }};
        return new GameApi("https://test.invalid",handler,"offline-merc");
    }
    static JsonNode MercReceipt(int count,int gold=2200,bool fighting=false,bool limit=false)=>JsonSerializer.SerializeToNode(new{
        gold,hireGold=500,renewGold=100,minutes=60,maxPeriods=3,warningMinutes=5,fighting,
        roster=IndoorView.Posts.Select((p,i)=>new{role=p.Role,name=p.Name,displayRole=p.Label,classId=new[]{"warrior","priest","mage","bard"}[i],
            lines=new[]{"Ready to head out?|Aye!"}}),
        contracts=IndoorView.Posts.Take(count).Select((p,i)=>new{id="id"+i,role=p.Role,periodSeconds=3600,paid=limit||i==2?3:i==1?2:1,limit=3,
            remaining=new[]{3500,170,0,0}[i],finalSeconds=i==3?54:0,paused=i==1})
    })!;
    async Task CheckMercenaries(IndoorView room,Action<string,int,int> render){
        VerifyMerc(preview,"requires preview");
        var previous=partyState;var oldGold=goldBalanceText?.Text;var oldTip=goldBalanceText?.ToolTip;
        var commands=new List<JsonNode>();
        JsonNode data=MercReceipt(0,45);
        using var client=MockMerc((path,request)=>{
            VerifyMerc(path=="/api/game/party/mercenaries","route");
            commands.Add(request);return data;
        });
        await client.LoginAsync("test@example.invalid","fixture");
        var session=mercs=new MercenarySession(this,client,MyCharacterId,worldLifetime!.Token);
        void Capture(string name)=>render("smoke-merc-"+name+".png",1440,900);
        Button? Find(string id){
            LayoutMerc();
            return tradePrompt==null?null:MercButtons(tradePrompt).SingleOrDefault(b=>b.Tag?.ToString()=="ui."+id);
        }
        async Task Press(string id){
            var b=Find(id);
            VerifyMerc(b?.IsEnabled==true,"missing or disabled "+id+" in "+tradePrompt?.GetType().Name);
            b!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await session.Pending;
        }
        try{
            var warnings=new ContractWarnings();
            var near=MercReceipt(2);
            near["contracts"]![0]!["remaining"]=300;near["contracts"]![1]!["remaining"]=415;
            VerifyMerc(!warnings.Pending(MercenaryBook.Parse(MercReceipt(2),true)),"paused");
            near["contracts"]![1]!["paused"]=false;
            var due=MercenaryBook.Parse(near,true);
            VerifyMerc(warnings.Pending(due)&&!warnings.Pending(due with{Fighting=true}),"warning threshold");
            warnings.Seen(due);near["contracts"]![1]!["remaining"]=285;
            VerifyMerc(!warnings.Pending(MercenaryBook.Parse(near,true)),"grouped warnings");
            near["contracts"]![0]!["finalSeconds"]=50;
            VerifyMerc(warnings.Pending(MercenaryBook.Parse(near,true)),"last call");
            bool rejected=false;
            try{MercenaryBook.Parse(new JsonObject(),true);}catch(System.IO.InvalidDataException){rejected=true;}
            VerifyMerc(rejected,"incomplete Tavern roster");
            room.Local.Location=room.Local.Server=new Point(-605,520);room.InvalidateVisual();LayoutMerc();
            TalkStaff(room,"tank");await session.Pending;
            VerifyMerc(Find("hire")?.IsEnabled==false,"low funds");Capture("poor");
            await Press("contracts");VerifyMerc(Find("all")==null,"empty");Capture("empty");await Press("close");
            data=MercReceipt(0);
            TalkStaff(room,"tank");await session.Pending;Capture("hire");await Press("hire");Capture("confirm");
            await Press("cancel");await Press("hire");
            VerifyMerc(commands.All(x=>x.Str("action")=="sync"),"payment before approval");
            data=new JsonObject{["error"]="Party is full."};await Press("accept");
            VerifyMerc(!session.HasContracts&&tradePrompt==null&&commands.Count(x=>x.Str("action")=="hire")==1,"party full");
            data=MercReceipt(0);TalkStaff(room,"tank");await session.Pending;await Press("hire");
            data=MercReceipt(1,1700);await Press("accept");
            VerifyMerc(commands.Last().Str("role")=="tank"&&commands.Last().Int("cost")==500&&session.HasContracts,"hire");
            Capture("single");await Press("close");
            session.Open("tank",true);await session.Pending;
            VerifyMerc(Find("hire")?.IsEnabled==false,"already held");Capture("held");await Press("close");
            TalkStaff(room,"tank");Capture("ring");
            var ring=(ContractRing)tradePrompt!;ring.Follow();
            VerifyMerc(ring.Center==room.StaffCenter("tank")&&ring.Hit(ring.Center)<0,"Tavern ring anchor");
            ring.EndPress(ring.Center);
            VerifyMerc(tradePrompt==ring,"opening release must leave the Tavern ring open");
            var contractPoint=ring.Center+new Vector(ring.Center.X<720?90:-90,0);
            ring.BeginPress(contractPoint);ring.EndPress(contractPoint);await session.Pending;
            VerifyMerc(Find("renew")?.IsEnabled==true,"role preselection");await Press("close");
            data=MercReceipt(4,2200,true);session.Open();await session.Pending;
            VerifyMerc(Find("all")?.IsEnabled==false&&Find("dismiss0")?.IsEnabled==false,"fight lock");Capture("fight");await Press("close");
            data=MercReceipt(4);session.Sync();await session.Pending;Capture("contracts");
            VerifyMerc(Find("add2")?.IsEnabled==false,"paid limit");
            await Press("add0");await Press("renew");await Press("cancel");await Press("all");await Press("cancel");
            await Press("maximum");Capture("renew");await Press("accept");
            var renewal=commands.Last();
            VerifyMerc(renewal.Str("action")=="renew"&&renewal.Int("cost")==500&&renewal.Rows("lines").Count()==3&&
                renewal.Rows("lines").First().Int("paid")==1&&renewal.Rows("lines").First().Int("periods")==2,"group renewal");
            await Press("dismiss0");Capture("dismiss");data=MercReceipt(0);await Press("accept");
            VerifyMerc(commands.Last().Str("action")=="dismiss"&&commands.Last().Int("cost")==0&&
                commands.Last().Rows("lines").Single().Int("periods")==0&&!session.HasContracts&&tradePrompt==null,"dismiss");
            data=MercReceipt(1,2200,false,true);session.Open();await session.Pending;
            VerifyMerc(Find("maximum")==null&&Find("add0")?.IsEnabled==false,"maximum");Capture("limit");await Press("close");
            VerifyMerc(commands.All(c=>c.Bool("tavern")&&c.Str("characterId")==MyCharacterId&&Guid.TryParse(c.Str("actionId"),out _))
                &&commands.Select(c=>c.Str("actionId")).Distinct().Count()==commands.Count,"request scope");
        }finally{
            CloseTradePrompt();mercs=null;partyState=previous;RenderPartyHud();
            if(goldBalanceText!=null){goldBalanceText.Text=oldGold;goldBalanceText.ToolTip=oldTip;}
        }
    }
    async Task CheckAssistants(Action<string,int,int> render){
        VerifyMerc(preview,"requires preview");
        var previous=partyState;
        var originalNearby=map!.Nearby;
        var originalCompanion=map.ActiveCompanion;var originalClassPet=map.ActiveClassPet;
        var originalApi=api;var originalSession=assistantSession;var originalAccess=assistantAccess;
        var me=JsonNode.Parse("""{"currentSessionId":"demo","authenticatorEnabled":true,"currentSessionMfaSatisfied":true,"gameAccess":{"canSummonPartyAssistants":true,"canDismissPartyAssistants":true}}""")!;
        VerifyMerc(ActorRadialMenu.SplitLabel("Summon Healer\n(Priest)",11,s=>s.Length)=="Summon Hea.\n(Priest)","two-line radial label");
        var access=AssistantAccess.From(me,"demo");
        VerifyMerc(access.Any&&!AssistantAccess.From(me,"other").Any,"session mismatch");
        me["currentSessionMfaSatisfied"]=false;VerifyMerc(!AssistantAccess.From(me,"demo").Any,"MFA required");
        var member=JsonSerializer.SerializeToNode(new{characterId="hire",displayName="[ai] Garrick Ironvale",memberKind="party_assistant",
            assistantRoleKey="tank",assistantSummonerCharacterId=MyCharacterId,assistantFormationIndex=1,level=42,
            effectiveAppearance=SpineAvatar.PreviewAppearance})!;
        var bot=member.DeepClone();bot["characterId"]="bot";bot["displayName"]="AI Healer";bot["assistantRoleKey"]="healer";bot["assistantFormationIndex"]=2;
        var party=JsonSerializer.SerializeToNode(new{leaderCharacterId=MyCharacterId,maximumMembers=5,members=new object[]{
            new{characterId=MyCharacterId,displayName="Preview adventurer",role="leader"},bot,member}})!;
        var commands=new List<JsonNode>();
        using var client=MockMerc((path,request)=>{
            commands.Add(request);
            if(path=="/api/game/party/mercenaries")return MercReceipt(1);
            if(path=="/admin/testing/party-assistants/summon")return new JsonObject{["snapshot"]=new JsonObject{["party"]=party.DeepClone()}};
            VerifyMerc(path=="/admin/testing/party-assistants/dismiss-all","admin route");
            return new JsonObject{["party"]=null};
        });
        await client.LoginAsync("test@example.invalid","fixture");
        var session=mercs=new MercenarySession(this,client,MyCharacterId,worldLifetime!.Token);
        try{
            VerifyMerc(access.Actions(null,MyCharacterId,false).Count(a=>a.Enabled)==5,"solo actions");
            var full=party.DeepClone();full["maximumMembers"]=3;
            VerifyMerc(access.Actions(full,MyCharacterId,false).Where(a=>a.Enabled).Select(a=>a.Id).SequenceEqual(["dismiss_all","back"]),"full");
            full["leaderCharacterId"]="other";
            VerifyMerc(access.Actions(full,MyCharacterId,false).Single(a=>a.Enabled).Id=="back","leader only");
            foreach(string id in new[]{"tank","healer","dps","support"}){
                partyState=await AssistantCommand(client,id,default);
                VerifyMerc(commands.Last().Str("roleKey")==id&&Guid.TryParse(commands.Last().Str("clientActionId"),out _),"role");
            }
            session.Sync();await session.Pending;
            VerifyMerc(!commands.Last().Bool("tavern")&&session.HasContracts&&session.Owned(member)&&!session.Owned(bot),"paid controls");
            var foreign=member.DeepClone();foreign["assistantSummonerCharacterId"]="another";
            VerifyMerc(!session.Owned(foreign),"ownership");
            RenderPartyHud();LayoutMerc();map!.InvalidateVisual();await map.RefreshAmbientAvatarAsync(Environment.TickCount64);
            var pair=party.DeepClone();
            pair["members"]![1]!["displayName"]="[ai] Sister Elara";
            map.SetAssistants(MyCharacterId,pair,session.Target);
            await map.RefreshAmbientAvatarAsync(Environment.TickCount64);
            render("smoke-followers.png",1440,900);
            map.Nearby=null;
            map.ActiveCompanion=new("griffin","Griffin","pet.griffin",false);
            map.ActiveClassPet=new("wolf","Wolf","enemy.wolf.gray",true);
            await map.CheckPetFrames();
            render("smoke-pet-flanks.png",1440,900);
            var group=FullFormation(MyCharacterId);map.SetAssistants(MyCharacterId,group,session.Target);
            for(int i=0;i<4;i++)await map.RefreshAmbientAvatarAsync(Environment.TickCount64);
            render("smoke-world-party-four.png",1440,900);
            var feet=group.Rows("members").Select(m=>map.ActorScreenPoint(map.FindActor("assistant",m.Str("characterId"))!)).ToArray();
            VerifyMerc(feet.Length==4&&feet.All(p=>feet.Count(q=>(p-q).Length<40)==1),"four distinct overworld assistants");
            map.CheckPartyRoute(render);
            var visitors=map.Nearby=new NearbyPlayers(MyCharacterId);
            var location=map.Position.Offset(10,-32);
            var stranger=FullFormation("spoof").Rows("members").First().DeepClone();
            stranger["characterId"]="neighbor-merc";
            var visitor=new JsonObject{["characterId"]="neighbor",["displayName"]="Neighbor",["sequence"]=9,
                ["latitude"]=location.Latitude,["longitude"]=location.Longitude,["partyAssistants"]=new JsonArray(stranger)};
            void Roster(){
                visitors.Accept("NearbyStateUpdated",new JsonObject{["updateKind"]="roster",["players"]=new JsonArray(visitor.DeepClone())},
                    map.Position,Environment.TickCount64);
                map.RefreshActorPositions(Environment.TickCount64);
            }
            map.SetAssistants(MyCharacterId,null,session.Target);
            Roster();
            VerifyMerc(map.FindActor("assistant","neighbor-merc")!=null&&visitors.Assistants("neighbor").Single().Str("assistantSummonerCharacterId")=="neighbor",
                "another party follows the visible player without joining our roster");
            await map.RefreshAmbientAvatarAsync(Environment.TickCount64);
            render("smoke-nearby-assistants.png",1440,900);
            visitor["sequence"]=8;visitor["partyAssistants"]=new JsonArray();Roster();
            VerifyMerc(visitors.Assistants("neighbor").Length==1,"stale roster ignored");
            visitor["sequence"]=10;visitor.AsObject().Remove("partyAssistants");Roster();
            VerifyMerc(visitors.Assistants("neighbor").Length==1,"movement preserves roster");
            visitor["partyAssistants"]=new JsonArray();Roster();
            VerifyMerc(map.FindActor("assistant","neighbor-merc")==null,"empty roster removes assistant on equal sequence");
            visitor["partyAssistants"]=new JsonArray(stranger.DeepClone());Roster();
            visitors.Accept("PlayerDisappeared",new JsonObject{["characterId"]="neighbor",["sequence"]=11},map.Position,Environment.TickCount64);
            map.RefreshActorPositions(Environment.TickCount64);
            VerifyMerc(map.FindActor("assistant","neighbor-merc")==null,"assistant leaves with owner");
            map.SetAssistants(MyCharacterId,pair,session.Target);
            map.Nearby=originalNearby;
            map.ActiveCompanion=originalCompanion;map.ActiveClassPet=originalClassPet;
            map.RefreshActorPositions(Environment.TickCount64);
            map.CloseHirePair();
            var first=map.RadialScreenCenter(map.FindActor("assistant","hire")!);
            var second=map.RadialScreenCenter(map.FindActor("assistant","bot")!);
            VerifyMerc((second-first).Length<60&&map.SelectMercenary(map.ActorScreenPoint(map.FindActor("assistant","bot")!)-new Vector(0,22))&&tradePrompt is ContractRing,"nearby hire selection");
            LayoutMerc();var selected=(ContractRing)tradePrompt!;selected.Follow();
            VerifyMerc(selected.Center==second,"overlapping hits resolve to the intended hire");
            selected.EndPress(second);
            VerifyMerc(tradePrompt==selected,"opening release must leave the follower ring open");
            selected.BeginPress(second);selected.EndPress(second);
            VerifyMerc(tradePrompt==null,"a subsequent click outside the actions dismisses the ring");
            RenderPartyHud();
            api=client;assistantAccess=access;assistantSession="demo";
            VerifyMerc(CanManageAssistants,"verified staff access");
            SelfActions();render("smoke-assistant-self.png",1440,900);
            VerifyMerc(tradePrompt is ContractRing self&&self.Center==map.PlayerEffectPoint,"self ring");
            CloseTradePrompt();ShowAssistantActions();
            render("smoke-assistant-admin.png",1440,900);
            var menu=(ContractRing)tradePrompt!;
            VerifyMerc(menu.Hit(menu.Center-new Vector(0,90))==0,"admin hit");CloseTradePrompt();
            OpenSocial("Party roster");render("smoke-merc-party.png",1440,900);
            LayoutMerc();
            var status=MercButtons(panelHosts["Social"]).Single(b=>b.Tag?.ToString()=="social.status");
            status.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await session.Pending;
            VerifyMerc(tradePrompt!=null&&tradePrompt is not ContractRing,"manage contracts link");
            CloseTradePrompt();
            session.Target(member);render("smoke-merc-follower.png",1440,900);
            var ring=(ContractRing)tradePrompt!;
            var actor=map.FindActor("assistant","hire")!;
            VerifyMerc(actor!=null&&map.FindActor("assistant","bot")!=null&&ring.Center==map.RadialScreenCenter(actor),"follower anchor");
            partyState=await AssistantCommand(client,"dismiss_all",default);
            RenderPartyHud();ring.Follow();
            VerifyMerc(commands.Last().At("roleKey")==null&&commands.Last().AsObject().Count==1&&tradePrompt==null&&
                map.FindActor("assistant","hire")==null,"dismiss and detach");
            session.Target(member);await session.Pending;
            VerifyMerc(tradePrompt!=null&&tradePrompt is not ContractRing,"offscreen fallback");
        }finally{
            map.Nearby=originalNearby;map.ActiveCompanion=originalCompanion;map.ActiveClassPet=originalClassPet;
            api=originalApi;assistantSession=originalSession;assistantAccess=originalAccess;
            ClosePanel("Social");CloseTradePrompt();mercs=null;partyState=previous;RenderPartyHud();
        }
    }
}
