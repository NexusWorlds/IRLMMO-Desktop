using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckFinder(Action<string,int,int> render,Func<DependencyObject,IEnumerable<AnimatedAvatar>> avatars,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Finder / "+why);}
        Check(preview,"offline only");
        await TravelRoom(true);
        var oldApi=api;var access=assistantAccess;var oldSession=assistantSession;
        var posts=new List<JsonNode>();
        const string endpoint="/api/game/dungeon-finder";
        var catalogue=JsonNode.Parse("""
            {"canQueue":true,"roles":["tank","damage","support"],"preferredRole":"damage",
            "dungeons":[{"id":"halls","name":"Sunken Halls","minimumRecommendedLevel":45,"maximumRecommendedLevel":50,"targetMinutes":52,"description":"Follow the flooded passages to the keeper."},
            {"id":"vault","name":"Vault of Ash","minimumRecommendedLevel":48,"maximumRecommendedLevel":50}],
            "rituals":[{"questTitle":"Light the beacon","itemName":"Ember","ingredients":[{"quantity":2,"name":"Ash","source":"Vault of Ash"}]}]}
            """)!;
        var now=DateTimeOffset.UtcNow;
        var waiting=JsonSerializer.SerializeToNode(new{queue=new{partySize=4,queuedAt=now.AddSeconds(-3678),waitingReason="Waiting for a healer"}})!;
        Check(FinderSession.Summary(waiting.At("queue")!,now)=="Random Dungeon\n4/5 in your party  ·  1:01:18\nWaiting for a healer","clock and party");
        var empty=JsonNode.Parse("""{"queue":null}""")!;
        JsonNode status=empty;
        var evt=JsonSerializer.SerializeToNode(new{id="ember",boss=new{name="Cinderback"},closesAt=now.AddMinutes(4)})!;
        var notice=JsonSerializer.SerializeToNode(new{activeEvent=evt,serverTimeUtc=now,canJoin=true,minimumLevel=48})!;
        string state="outside";
        bool replaced=false;
        JsonNode Lobby(){
            var group=JsonSerializer.SerializeToNode(new{members=new[]{
                new{name="Preview adventurer",role="damage",state,isAssistant=false},
                new{name=replaced?"River":"[ai] Sage",role="healer",state="ready",isAssistant=!replaced}}});
            return JsonSerializer.SerializeToNode(new{roles=new[]{"damage","tank","healer"},lobby=new{@event=evt,isSummoner=false,
                finder=new{state,serverTimeUtc=now,inFinder=8,atSite=3,capacity=25,canMove=true,
                readyCheckId=state is "confirm" or "ready"?"check-7":null,readyCheckEndsAt=now.AddSeconds(29),
                myGroup=state is "outside" or "waiting"?null:group,openGroups=new[]{new{id="seat",number=3,openSeats=1,openRoles=new[]{"tank"}}}}}})!;
        }
        JsonNode Hire(string id,string name,string leader,int index)=>JsonSerializer.SerializeToNode(new{characterId=id,displayName=name,
            memberKind="party_assistant",assistantSummonerCharacterId=leader,assistantFormationIndex=index,assistantRoleKey=index==2?"tank":"healer",level=45,effectiveAppearance=SpineAvatar.PreviewAppearance})!;
        JsonNode Member(string id,int x)=>JsonSerializer.SerializeToNode(new{characterId=id,name=id,positionXCm=x,positionYCm=-7500,appearance="{}"})!;
        var arrival=JsonSerializer.SerializeToNode(new{runId="run-1",positionXCm=10300,positionYCm=-7500,facingDegrees=90,movementSequence=8,open=Array.Empty<string>(),defeated=Array.Empty<string>(),
            members=new[]{Member("Casey",10900)},activeHires=new[]{"hire","remote"},assistants=new[]{Hire("hire","[ai] Sage",MyCharacterId,1),Hire("bot","AI Tank",MyCharacterId,2),Hire("remote","[ai] Flint","Casey",1)}})!;
        var runState=arrival.DeepClone();runState.AsObject().Remove("assistants");
        var files=System.IO.Path.Combine(AppContext.BaseDirectory,"Content","test_dungeon");
        var layout=System.IO.File.ReadAllText(System.IO.Path.Combine(files,"dungeon.json")).Replace("\r\n","\n");
        var assets=new JsonObject();
        foreach(var path in System.IO.Directory.GetFiles(System.IO.Path.Combine(files,"assets")))
            assets[System.IO.Path.GetFileName(path)]=Convert.ToBase64String(System.IO.File.ReadAllBytes(path));
        arrival["package"]=new JsonObject{["dungeonJson"]=layout,["linkedContentJson"]=System.IO.File.ReadAllText(System.IO.Path.Combine(files,"linked-content.json")),["assets"]=assets};
        var expected=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(layout.Replace("\n","\r\n"))));
        var late=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool delay=false,failedRun=false,unlockApproved=false;
        var unlocked=JsonNode.Parse("""{"id":"vault-unlock","name":"The Sealed Vault","minimumRecommendedLevel":17,"maximumRecommendedLevel":20,"targetMinutes":45}""")!;
        int reads=0,combatReads=0;
        var fight=DemoData.CombatHunterSession;
        fight["combatSessionId"]="8aefed61-57aa-4dea-a0de-66663a7ab803";
        var reportGate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int reports=0;
        var hero=fight.Rows("participants").First();
        hero["characterId"]=MyCharacterId;hero["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone();
        var seat=hero.DeepClone();seat["participantId"]="ally";seat["characterId"]="hire";seat["displayName"]="Sage";
        seat["participantKind"]="party_assistant";seat.AsObject().Remove("activeCompanion");
        fight["participants"]!.AsArray().Add(seat);
        string bootstrap="direct";bool failAnswer=false;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            string path=request.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}""");
            JsonNode? body=null;
            if(request.Method==HttpMethod.Post){
                body=JsonNode.Parse(await request.Content!.ReadAsStringAsync())!;
                posts.Add(body);
            }
            if(path=="/admin/combat/raids/8aefed61-57aa-4dea-a0de-66663a7ab803/fight-stats"&&request.Method==HttpMethod.Get){
                if(++reports==1){
                    await reportGate.Task;
                    var forbidden=SelfTest.Json("{}");forbidden.StatusCode=System.Net.HttpStatusCode.Forbidden;return forbidden;
                }
                return SelfTest.Json("""
                {"boss":"Bob","durationSeconds":10,"fighters":[
                  {"team":"players","kind":"character","name":"Hunter","totals":{"damage":215,"damageTaken":18,"interrupts":2}},
                  {"team":"players","kind":"party_assistant","name":"Sage","ownerName":"Hunter","totals":{"healing":152}},
                  {"team":"players","kind":"class_pet","name":"Wolf","ownerName":"Hunter","totals":{"damage":72}},
                  {"team":"enemies","kind":"creature","name":"Bob","totals":{"damage":90}}]}
                """);
            }
            if(path==endpoint&&delay&&body==null){await late.Task;return SelfTest.Json(waiting.ToJsonString());}
            if(path==endpoint+"/catalogue")reads++;
            if(path=="/api/game/objectives/key-to-vault/claim"){
                if(unlockApproved)catalogue["dungeons"]!.AsArray().Add(unlocked.DeepClone());
                return SelfTest.Json(new JsonObject{["success"]=unlockApproved}.ToJsonString());
            }
            if(path==DungeonRun.Path&&failedRun)throw new InvalidOperationException("Connection lost.");
            if(path=="/api/game/combat/sessions/8aefed61-57aa-4dea-a0de-66663a7ab803")combatReads++;
            if(path=="/api/game/combat/sessions/8aefed61-57aa-4dea-a0de-66663a7ab803/loot"){
                if(failAnswer)throw new InvalidOperationException("Lost answer");
                var offer=fight.At("outcome").Rows("groupLootOffers").Single(o=>o.Str("id")==body.Str("offerId"));
                var choice=offer.Rows("choices").Single();
                if(body.Bool("roll"))choice["score"]=77;
                choice["respondedAt"]=DateTimeOffset.UtcNow;
            }
            var reply=path switch{
                "/api/game/combat/sessions/8aefed61-57aa-4dea-a0de-66663a7ab803"=>bootstrap=="direct"?fight:empty,
                "/api/game/encounters/preview-encounter/acknowledge"=>bootstrap=="ack"?fight:empty,
                "/api/game/combat/sessions/active"=>bootstrap=="active"?fight:empty,
                "/api/game/combat/sessions/8aefed61-57aa-4dea-a0de-66663a7ab803/loot"=>new JsonObject{["session"]=fight.DeepClone()},
                "/api/game/combat/definitions"=>DemoData.CombatHunterDefinitions,
                "/api/game/combat/loadout"=>new JsonObject{["loadout"]=hero.At("loadout")!.DeepClone()},
                "/api/game/abilities/active"=>DemoData.HunterAbilities,
                endpoint+"/catalogue"=>catalogue,endpoint=>status,"/api/game/home/leave"=>empty,
                "/api/game/world-bosses/current"=>notice,
                "/api/game/world-bosses/ember" or "/api/game/world-bosses/ember/action"=>Lobby(),
                DungeonRun.Path=>body.Str("action")=="enter"?arrival:runState,
                _=>throw new InvalidOperationException(path)
            };
            return SelfTest.Json(reply.ToJsonString());
        }},"offline-finder");
        await client.LoginAsync("fixture@example.invalid","fixture");
        var session=finder=new(this,client,MyCharacterId,worldLifetime!.Token);
        void Capture(string name)=>render("smoke-finder-"+name+".png",1440,900);
        Button? Find(string key,int index=0){
            LayoutMerc();
            return MercButtons(tradePrompt??root).Where(b=>b.Tag?.ToString()=="ui."+key).Skip(index).FirstOrDefault();
        }
        async Task Press(string key,int index=0){
            var button=Find(key,index);
            Check(button?.IsEnabled==true,"missing "+key);
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await session.Pending;
        }
        async Task Board(){TalkStaff(indoor!,"board");await session.Pending;}
        try{
            indoor!.Local.Location=new Point(0,0);await Board();Check(reads==0,"range");
            indoor.Local.Location=indoor.Local.Server=new Point(-1230,1650);
            interactionNotice=null;indoor.InvalidateVisual();
            await Board();Capture("board");await Press("rituals");Capture("recipes");await Press("positive");
            await Press("roleAlt",1);await Press("dungeon",1);
            status=waiting;await Press("queue");
            Check(posts.Last().Str("role")=="support"&&posts.Last().Str("dungeonId")=="vault","specific selection");
            Capture("queue");
            await Board();Check(Find("queue")==null,"no double join");Capture("queued");await Press("close");
            delay=true;session.Poll();var slow=session.Pending;
            status=empty;await Press("leave");late.SetResult(true);await slow;delay=false;
            Check(posts.Last().Str("action")=="leave"&&Find("leave")==null,"late poll restored queue");
            await Board();await Press("queue");
            Check(posts.Last().Str("role")=="damage"&&posts.Last().AsObject().ContainsKey("dungeonId")&&posts.Last().At("dungeonId")==null,"random selection");
            catalogue["canQueue"]=false;await Board();Capture("member");await Press("role");await Press("preference");
            Check(posts.Last().Str("action")=="role"&&posts.Last().Str("role")=="tank","member preference");
            catalogue["dungeons"]=new JsonArray();await Board();Capture("locked");Check(Find("queue")==null,"locked list");
            notice["canJoin"]=false;await Press("bossBoard");Check(Find("finder")==null,"level gate");Capture("level");
            await Press("dungeonBoard");notice["canJoin"]=true;await Press("bossBoard");Capture("boss");
            await Press("close");
            // The preview world is recreated by TravelRoom, just as on live room exit.
            var outdoorEvent=notice.At("activeEvent")!.DeepClone();
            notice["activeEvent"]!["id"]="room-ember";
            session.Notice();await session.Pending;UpdateSocialNotice();
            Check(displayedNotice?.Id=="summon:room-ember"&&indoor!=null,"summon waits for a tap");
            await Press("primary");
            Check(indoor==null,"Join Fight returns from the Tavern");
            notice["activeEvent"]=outdoorEvent;
            session=finder=new(this,client,MyCharacterId,worldLifetime!.Token);
            api=client;assistantAccess=new(true,true);assistantSession="demo";partyState=new JsonObject{["party"]=null};
            ActivateHudButton("social");Capture("menu");CloseHudMenu();
            session.Notice();await session.Pending;UpdateSocialNotice();Capture("summon");
            notice["state"]="confirm";notice["readyCheckId"]="check-7";notice["readyCheckEndsAt"]=now.AddSeconds(28);
            session.Notice();await session.Pending;UpdateSocialNotice();Capture("review");
            Check(displayedNotice?.Id=="ready:check-7","ready notification priority");
            await Press("primary");Capture("outside");await Press("assistant");Capture("assistants");await Press("negative");
            await Press("roleAlt",1);state="waiting";await Press("join");
            Check(posts.Last().Str("role")=="healer","raid role");Capture("waiting");
            state="grouped";await Press("move");Check(posts.Last().Str("groupId")=="seat","group swap");Capture("grouped");
            replaced=true;state="confirm";await Press("start");Check(posts.Last().Str("action")=="start_ready","start check");
            Capture("confirm");await Press("close");Capture("back");await Press("negative");
            state="ready";await Press("ready");Check(posts.Last().Str("readyCheckId")=="check-7","ready id");Capture("ready");
            state="grouped";await Press("decline");Check(posts.Last().Str("action")=="decline"&&posts.Last().Str("readyCheckId")=="check-7","decline id");
            state="staged";await Press("start");Capture("staged");await Press("leave");Check(tradePrompt==null,"raid leave");
            api=oldApi;assistantSession=oldSession;assistantAccess=access;
            await TravelRoom(true);
            session=finder=new(this,client,MyCharacterId,worldLifetime!.Token);
            // Mimic the actual server catalogue entry for the imported Test Dungeon.
            // The staff shortcut and the ordinary finder have independent access rules.
            var test=JsonNode.Parse(layout)!.At("dungeon")!;
            var listing=new JsonObject();
            foreach(string key in new[]{"id","name","minimumRecommendedLevel","maximumRecommendedLevel","targetMinutes","description"})
                listing[key]=test.At(key)?.DeepClone();
            catalogue["canQueue"]=true;catalogue["dungeons"]=new JsonArray(listing);
            indoor!.Local.Location=indoor.Local.Server=new Point(-1230,1650);
            int beforeUnlock=reads;
            await Board();Check(Find("dungeon")!=null&&Find("dungeon",1)==null,"Test Dungeon only before unlock");await Press("close");
            var journal=new QuestApi(client,MyCharacterId);
            try{await journal.ClaimAsync("key-to-vault",worldLifetime.Token);Check(false,"rejected claim");}
            catch(InvalidOperationException ex)when(ex.Message=="The server did not approve this quest reward."){}
            await Board();Check(Find("dungeon",1)==null,"rejected claim cannot unlock a dungeon");await Press("close");
            unlockApproved=true;await journal.ClaimAsync("key-to-vault",worldLifetime.Token);
            await Board();await Press("dungeon",1);Capture("quest-unlock");
            Check(reads==beforeUnlock+3&&Find("dungeon",1)?.Content is TextBlock unlockedName&&unlockedName.Text.Contains("The Sealed Vault"),"newly unlocked dungeon from fresh catalogue");
            await Press("queue");Check(posts.Last().Str("dungeonId")=="vault-unlock","quest-unlocked id");
            await Board();await Press("dungeon");Capture("test-selection");
            Check(Find("dungeon")?.Content is TextBlock line&&line.Text.Contains("Test Dungeon")&&line.Text.Contains("~50 min"),"Test Dungeon listed for nonstaff");
            status=waiting.DeepClone();status["queue"]!["dungeon"]=test.Str("name");
            await Press("queue");Capture("test-queue");
            Check(posts.Last().Str("dungeonId")==test.Str("id")&&posts.Last().Str("action")=="queue","Test Dungeon catalogue id");
            status=JsonNode.Parse("""{"queue":null,"travel":{"runId":"run-1"}}""")!;
            session.Poll();await session.Pending;
            Check(run!=null&&indoor!=null&&homeHub==null&&world==null&&posts.Last().Str("action")=="enter"&&posts.Last().Str("layoutSha256")=="","assignment");
            // Drive movement explicitly. The real 16 ms timer would consume the elapsed input interval.
            movementTimer.Stop();
            var room=indoor!;
            partyState=new JsonObject{["party"]=new JsonObject{["members"]=arrival["assistants"]!.DeepClone()}};
            RenderPartyHud();Check(PartyHudMembers.Count()==3,"all initial AI cards");
            await room.PrimeAsync();room.InvalidateVisual();Capture("arrival");
            Check(room.OnFloor("hire")&&room.OnFloor("remote")&&room.OnFloor("bot")&&room.OnFloor("Casey"),"starting roster");
            runState["members"]=new JsonArray(Member("River",10700));
            runState["activeHires"]=new JsonArray();
            run!.Command("state");await run.Pending;
            Check(posts.Last().Str("layoutSha256")==expected&&room.OnFloor("River")&&!room.OnFloor("hire")&&!room.OnFloor("remote")&&!room.OnFloor("Casey")&&room.OnFloor("bot"),"human priority and departed summoner");
            runState.AsObject().Remove("activeHires");run.Command("state");await run.Pending;
            Check(!room.OnFloor("hire"),"delta reactivated hire");
            Check(PartyHudMembers.Single().Str("characterId")=="bot","stale party snapshot cannot restore parked cards");
            await room.PrimeAsync();room.InvalidateVisual();Capture("human");
            var npc=run.Map.Objects.Single(n=>n.Int("kind")==1);
            runState["quest"]=JsonNode.Parse("""{"id":"hunt","name":"Find Bob","description":"Defeat Bob in the dungeon.","offerNpcId":"phil_hartman","required":1,"progress":0}""");
            room.SelectDungeon!(npc);await run.Pending;
            LayoutMerc();foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Capture("npc");
            await RequestNpcAsync(null,null,false,"hunt");await run.Pending;Capture("quest");
            runState["questAccepted"]=true;
            await RequestNpcAsync("hunt","dungeon_accept_quest",false,"hunt");await run.Pending;
            Check(posts.Last().Str("action")=="acceptQuest","quest command");
            ClosePanel("NPC");
            void Marker(string name,string expected){
                Check(room.DungeonQuestIndicator(npc.Str("contentId"))==expected&&room.DungeonQuestIndicator("unrelated")=="none","marker "+name);
                room.InvalidateVisual();Capture("marker-"+name);
            }
            Marker("active","quest_active");
            var originalQuests=quests;
            quests=new QuestSnapshot(JsonNode.Parse("""{"objectives":[{"objectiveDefinitionKey":"hunt","title":"A separate quest","status":"active"}]}""")!);
            OpenPanel("Quests");LayoutMerc();
            DungeonCapture("journal");
            var journalRow=MercButtons(panelHosts["Quests"]).Single(b=>b.Tag?.ToString()=="quest.open.1");
            journalRow.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(questInstanceSelected&&questSelectedKey=="hunt"&&run.Journal?.Str("status")=="active","distinct journal selection with matching world key");
            runState["quest"]!["progress"]=1;
            run.Command("state");await run.Pending;
            Check(questInstanceSelected&&run.Journal!.Bool("canTurnIn")&&!QuestSnapshot.Claimable(run.Journal!),"instance ready for NPC only");
            DungeonCapture("objective");ClosePanel("Quests");quests=originalQuests;
            Marker("complete","quest_complete");
            room.SelectDungeon!(npc);await run.Pending;
            runState["questTurnedIn"]=true;
            await RequestNpcAsync("hunt","dungeon_turn_in_quest",false,"hunt");await run.Pending;
            Check(posts.Last().Str("action")=="turnInQuest"&&run.Journal!.Str("status")=="claimed","turn in moves to completed");
            ClosePanel("NPC");
            Marker("turned-in","none");
            var creature=run.Map.Objects.First(n=>n.Int("kind")==0);
            room.SelectDungeon!(creature);Capture("engage");await Press("positive");await run.Pending;
            Check(posts.Last().Str("action")=="engage"&&posts.Last().Str("targetId")==creature.Str("id"),"engage");
            api=client;
            var assignment=new JsonObject{["encounterId"]="preview-encounter",["combatSessionId"]="8aefed61-57aa-4dea-a0de-66663a7ab803",["spawnId"]=creature.Str("id")};
            foreach(var mode in new[]{"ack","active"}){
                bootstrap=mode;
                var resolved=await DungeonRun.Resolve(client,assignment,MyCharacterId,worldLifetime!.Token);
                Check(resolved.Str("combatSessionId")=="8aefed61-57aa-4dea-a0de-66663a7ab803","recover "+mode);
            }
            assistantSession=client.SessionId;
            var permissions=JsonNode.Parse("""{"authenticatorEnabled":true,"currentSessionMfaSatisfied":true,"roles":["Owner"],"currentSessionId":"demo","gameAccess":{"canSummonPartyAssistants":true}}""")!;
            Check(!AssistantAccess.From(permissions,"demo").Reports,"summon and owner alone never grant reports");
            permissions["gameAccess"]!["canViewRaidReports"]=true;
            assistantAccess=AssistantAccess.From(permissions,"demo");
            Check(assistantAccess.Reports&&!AssistantAccess.From(permissions,"expired").Reports,"separate session report grant");
            bootstrap="direct";combatReads=0;
            runState["members"]=new JsonArray();runState["activeHires"]=new JsonArray("hire");
            runState["combat"]=assignment;run.Command("state");await run.Pending;combatTimer?.Stop();
            Check(combatView!=null&&combatReads==1&&room.OnFloor("hire"),"recover assigned session by id");
            int before=posts.Count;run.RefreshGroup();run.Tick(new Vector(1,0));run.Command("state");
            Check(posts.Count==before,"suspend movement and observe during combat");
            void DungeonCapture(string name)=>render("smoke-dungeon-"+name+".png",1440,900);
            Button Control(string tag){LayoutMerc();return MercButtons(combatView!).Single(b=>b.Tag?.ToString()==tag);}
            void Click(string tag)=>Control(tag).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            seat["characterId"]="River";seat["displayName"]="River";seat["participantKind"]="character";
            fight["stateVersion"]=2;AcceptCombat(fight.DeepClone());
            Check(CombatApi.Player(combatSnapshot,"River")!=null&&!combatSnapshot.Rows("participants").Any(p=>p.Str("characterId")=="hire"),"human inherits seat");
            foreach(var face in avatars(combatView!))await face.PrimeAsync();
            DungeonCapture("replacement");
            var instant=combatClock.Now;
            fight["status"]="victory";fight["stateVersion"]=3;fight["resultCode"]="loot_roll_pending";
            fight["outcome"]=CombatLootTests.Pending(MyCharacterId,instant);
            AcceptCombat(fight.DeepClone());DungeonCapture("loot");Check(combatView!.CenteredRollTimer,"centered countdown");
            await FinishCombatAsync();Check(combatView!=null&&combatLoot?.Visible?.Id=="ring","no exit before roll");
            failAnswer=true;Click("roll");await lootRequest;failAnswer=false;
            Check(combatLoot?.Feedback=="Could not submit. Try again."&&Control("roll").IsEnabled,"retry without automatic second roll");
            DungeonCapture("retry-roll");
            Click("roll");await lootRequest;
            Check(posts.Last().Str("offerId")=="ring"&&posts.Last().Bool("roll")&&posts.Last().AsObject().Count==2&&combatLoot?.Visible?.Score==77&&!Control("roll").IsEnabled,"roll receipt");
            DungeonCapture("score");Check(combatView!.CenteredRollTimer,"centered reveal");
            await Task.Delay(2050);CombatTick();
            Check(combatLoot!.Visible?.Id=="gem","next offer after reveal");
            Click("pass");await lootRequest;CombatTick();
            Check(posts.Last().Str("offerId")=="gem"&&!posts.Last().Bool("roll")&&combatLoot.Visible==null&&combatLoot.Blocking,"pass then wait");
            DungeonCapture("waiting");
            fight["resultCode"]="victory";fight["outcome"]=CombatLootTests.Rewards(MyCharacterId);
            await ReadLoot(combatLoot);CombatTick();
            Check(combatReads==2&&combatView!.VictoryOpen,"server settled via same-version poll");
            DungeonCapture("boss");
            void Back(){
                LayoutMerc();
                MercButtons(combatView!).Single(b=>Equals(b.Content,"BACK TO VICTORY")||b.Content is TextBlock t&&t.Text=="BACK TO VICTORY"||Equals(b.Tag,"ui.positive")&&b.IsEnabled)
                    .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            bool ContainsText(string part)=>descendants(combatView!).OfType<TextBlock>().Any(t=>t.Text.Contains(part));
            Click("fight.stats");DungeonCapture("stats-loading");
            Check(ContainsText("Loading fight stats"),"loading report");
            reportGate.SetResult(true);await combatView!.StatsRequest;DungeonCapture("stats-denied");
            Check(ContainsText("does not have access"),"denied stats");
            Back();Click("fight.stats");await combatView.StatsRequest;DungeonCapture("stats-report");
            Check(reports==2&&ContainsText("21.5 DPS")&&ContainsText("15.2 HPS")&&ContainsText("Boss & Minions")&&ContainsText("Shield granted —"),"full encounter totals and teams");
            Back();Check(combatView.VictoryOpen,"stats returns to boss");
            Click("ui.positive");DungeonCapture("rewards");
            Check(!combatView!.VictoryOpen&&!combatLoot.Blocking,"view personal rewards");
            runState["members"]=new JsonArray(Member("River",10700));runState["activeHires"]=new JsonArray();
            runState["defeated"]=new JsonArray(creature.Str("id"));
            await FinishCombatAsync();await run.Pending;
            Check(run.Map.Defeated.Contains(creature.Str("id")),"defeated creature removed by run state");
            Check(combatView==null&&combatReads==2&&posts.Last().Str("action")=="state"&&!posts.Last().Bool("observe"),"authoritative resume suppresses duplicate encounter");
            Check(room.OnFloor("River")&&!room.OnFloor("hire")&&PartyHudMembers.Single().Str("characterId")=="bot","post-fight replacement on floor and HUD");
            runState.AsObject().Remove("combat");api=oldApi;
            failedRun=true;run.Command("state");await run.Pending;Capture("retry");failedRun=false;await Press("positive");await run.Pending;
            Check(posts.Last().Str("action")=="state","state retry");
            var paused=MercenaryBook.Parse(MercReceipt(2),false).Contracts.Single(c=>c.Paused);
            Check(paused.TimeLabel().Contains("Paused")&&!paused.Urgent(5),"no renewal while paused");
            runState["members"]=new JsonArray(Member("Casey",10900));
            runState["activeHires"]=new JsonArray("hire","remote");
            run.Command("state");await run.Pending;
            Check(PartyHudMembers.Count()==3&&room.OnFloor("hire")&&room.OnFloor("remote")&&!room.OnFloor("River"),"automatic restoration");
            runState["assistants"]=new JsonArray();run.Command("state");await run.Pending;
            Check(!PartyHudMembers.Any()&&!room.OnFloor("bot")&&!room.OnFloor("hire"),"ordinary AI removed on server roster update");
            var departing=run;
            await Task.Delay(120);departing.Tick(new Vector(1,1));await departing.Pending;
            var move=posts.Last();
            Check(move.Str("action")=="move"&&move.Int("elapsedMs") is >=100 and <=250&&Math.Abs(move.Num("directionX")-Math.Sqrt(.5))<.001&&move.Long("sequence")>8,"diagonal movement "+move.ToJsonString());
            departing.Command("leave");await departing.Pending;
            Check(indoor==null&&run==null&&posts.Last().Str("action")=="leave","run departure");
            // A matched run can already contain a closed encounter on entry.
            api=client;
            arrival["combat"]=assignment.DeepClone();
            fight["resultCode"]="loot_roll_pending";fight["stateVersion"]=8;
            fight["outcome"]=CombatLootTests.Pending(MyCharacterId,DateTimeOffset.UtcNow.AddSeconds(-1));
            fight["outcome"]!["groupLootOffers"]![1]!["choices"]![0]!["respondedAt"]=DateTimeOffset.UtcNow;
            int answers=posts.Count(p=>p.At("offerId")!=null);
            await EnterRun(client,"run-1",worldLifetime!.Token);movementTimer.Stop();
            var returning=run!;returning.Tick(default);await returning.Pending;combatTimer?.Stop();CombatTick();
            Check(combatLoot?.Visible?.Id=="gem"&&posts.Count(p=>p.At("offerId")!=null)==answers,"closed encounter skips previously passed offer");
            fight["resultCode"]="victory";fight["outcome"]=CombatLootTests.Rewards(MyCharacterId);
            fight["outcome"]!.AsObject().Remove("raidHonors");
            await ReadLoot(combatLoot!);
            Check(combatView!.VictoryOpen,"victory without honors");DungeonCapture("victors");Click("ui.positive");
            runState["completed"]=true;
            await FinishCombatAsync();await returning.Pending;await returning.Pending;
            Check(run==null&&indoor==null&&posts.Last().Str("action")=="leave"&&posts.Count(p=>p.At("offerId")!=null)==answers,"automatic completion leaves once without resubmitting");
        }finally{
            late.TrySetResult(true);api=oldApi;assistantAccess=access;assistantSession=oldSession;CloseTradePrompt();session.ClearQueue();finder=null;
        }
    }
}
