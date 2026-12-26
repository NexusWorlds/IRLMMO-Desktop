using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckFinder(Action<string,int,int> render,Func<DependencyObject,IEnumerable<AnimatedAvatar>> avatars,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Finder / "+why);}
        Check(preview,"offline only");
        var travel=new JsonObject{["mapChanged"]=true,["runId"]="same"};
        Check(DungeonRun.Reload(travel,"same","use")&&DungeonRun.Reload(travel,"same","state")
            &&!DungeonRun.Reload(travel,"old","move")&&!DungeonRun.Reload(travel,"same","leave")
            &&!DungeonRun.Reload(new JsonObject(),"same","use"),"linked travel and stale actions");
        Check(JsonSerializer.SerializeToNode(DungeonRun.Entry("same")).Int("mapLinks")==1,"linked re-entry");
        // Render a real downloaded map with both jambs and the live marker on top.
        using(var data=typeof(DungeonGateArt).Assembly.GetManifestResourceStream("dungeon_details.png")!){
            using var bytes=new System.IO.MemoryStream();
            data.CopyTo(bytes);
            var tiles=from y in Enumerable.Range(0,2) from x in Enumerable.Range(0,3)
                select new {cell=new{x,y},layer=1,assetId="stone",index=151+16*y+x};
            // Pin the lighting for pixel comparisons so the live clock cannot change the fixture.
            DungeonMap GateMap(int brightness)=>new DungeonMap(JsonSerializer.SerializeToNode(new{
                assets=new{sheet=Convert.ToBase64String(bytes.ToArray())},linkedContentJson="{\"definitions\":[]}",
                dungeonJson=JsonSerializer.Serialize(new{
                    assets=new[]{new{id="stone",file="sheet",tileWidth=64,tileHeight=64,columns=16}},
                    dungeon=new{width=3,height=2,metersPerTile=1,lighting=new{mode="Fixed",day=brightness},tiles,objects=Array.Empty<object>()}
                })
            }));
            var test=GateMap(100);
            Check(test.StoneOpening(1,1,0)==0 && test.StoneOpening(1,1,3)<0 && test.StoneOpening(0,0,0)<0,"stone frame and trapdoor exclusion");
            Check(DungeonGateArt.Opening(2,(x,y,i)=>y==0&&i==216+x?"stone":null)==2,"south stone frame");
            byte[] RenderGate(string style,bool open){
                test.ApplySurvey(JsonSerializer.SerializeToNode(new{markers=new[]{new{id="door",kind=4,cell=new{x=1,y=1},style,opening=open,amount=open?1:0,blocked=!open}}}),_=>{});
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen())test.Draw(dc,new IndoorScene.Projection(new Point(150,-100),1.5,450,300));
                var target=new RenderTargetBitmap(450,300,96,96,PixelFormats.Pbgra32);
                target.Render(visual);
                var pixels=new byte[450*300*4];target.CopyPixels(pixels,450*4,0);
                return pixels;
            }
            byte[] RenderRescue(double amount){
                test.ApplySurvey(JsonSerializer.SerializeToNode(new{markers=new[]{
                    new{id="scout",kind=11,cell=new{x=1,y=1},assetId="stone",spriteIndex=168,scale=.85,
                        visual=new{transition=6,hideWhenOpen=true},opening=amount>0,amount,remaining=1000000}}}),_=>{});
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen())test.Draw(dc,new IndoorScene.Projection(new Point(150,-100),1.5,450,300));
                var target=new RenderTargetBitmap(450,300,96,96,PixelFormats.Pbgra32);
                target.Render(visual);
                var pixels=new byte[450*300*4];target.CopyPixels(pixels,450*4,0);
                return pixels;
            }
            var fogMask=new DungeonFog();
            fogMask.Apply(4,[(5,5,5)],[(10,4,12,6)]);
            var fogAlpha=fogMask.Raster(0,0,14,14,9);
            byte Shade(int x,int y)=>fogAlpha[y*126+x];
            Check(Shade(49,49)==0 && Shade(85,49)==255 && Shade(76,76)==255,"fog radius");
            Check(Shade(79,49) is >0 and <255 && Shade(79,49)==Shade(67,73) && Shade(80,49)>Shade(79,49),"circular smooth falloff");
            Check(Shade(116,62)==0 && Shade(117,62)==255 && Shade(116,63)==255,"inclusive clear room");
            fogMask.Apply(10,[(5,5,5)],[],[(2,1,8),(3,1,8),(4,1,8),(5,1,8),(6,1,8),(7,1,8)]);
            var edgeAlpha=fogMask.Raster(0,0,10,10,8);
            byte FogEdge(int y)=>edgeAlpha[y*80+40];
            Check(FogEdge(15)==255 && FogEdge(16)>245 && FogEdge(20) is >0 and <245 && FogEdge(20)>FogEdge(24) && FogEdge(24)>FogEdge(28) && FogEdge(32)==0,"room edge fades across the wall cap and face");
            test.ApplySurvey(JsonNode.Parse("""{"fog":true,"seen":[[1,0,2]],"wallArt":[[0,0,2]]}"""),_=>{});
            Check(test.ShowTile(1,0,true) && !test.ShowTile(1,0,false) && !test.Seen(1,0),"cap art grants no floor, marker or NPC");
            (int,int,int)[] nearFloor=[(3,4,6),(4,3,7),(5,3,7),(6,3,7),(7,3,7),(8,3,7)];
            (int,int,int)[] wallJoin=[(2,4,8),(3,4,8),(4,7,8),(5,7,8)];
            fogMask.Apply(3,[(7,3,3)],[],nearFloor,wallJoin,(6,4));
            var cornerAlpha=fogMask.Raster(0,0,11,10,8);
            byte Corner(int x,int y)=>cornerAlpha[(y*8+4)*88+x*8+4];
            Check(Corner(6,4)==0 && Corner(7,3)==0 && Corner(8,2)==0,"current tile lights both wall layers at an explored corner");
            Check(Corner(8,1)==255 && Corner(9,4)==255 && Corner(5,5) is >0 and <255,"unopened room hidden and open floor still feathered");
            Check(cornerAlpha[16*88+52]>cornerAlpha[17*88+52] && cornerAlpha[17*88+52]>0,"soft outer wall trim");
            fogMask.Apply(3,[(7,3,3)],[],nearFloor,wallJoin);
            cornerAlpha=fogMask.Raster(0,0,11,10,8);
            Check(Corner(6,4)==255 && Corner(8,2)==255,"no stray distant wall outside the visible area");
            fogMask.Apply(3,[(7,3,3)],[(5,4,6,5)],nearFloor,wallJoin);
            cornerAlpha=fogMask.Raster(0,0,11,10,8);
            Check(Corner(8,2)==0 && Corner(8,1)==255,"no-fog room includes authorized trim and excludes next floor");
            var avatarMarker=new JsonObject{["assetId"]="rescue_npc_fixture"};
            foreach(double tile in new[]{16d,80d/3,64d}){
                Check(Math.Abs(DungeonMap.DisplayScale(avatarMarker,tile)*tile*184/192-SpineAvatar.BodyHeight)<.001,"rescue uses the same player frame at each tile size");
                Check(DungeonMap.DisplayScale(new JsonObject{["assetId"]="rescue_item_fixture"},tile)==1,"pickup stays in tile units");
            }
            foreach(double dpi in new[]{1d,1.25,1.5,2d}){
                double pixels=IndoorScene.DungeonZoom*dpi;
                double physicalEdge=DungeonMap.PixelEdge(-1120.17,52,80d/3,pixels)*pixels;
                Check(Math.Abs(physicalEdge-Math.Round(physicalEdge))<.0001,"terrain edge snapped after camera zoom and DPI");
            }
            var visible=RenderRescue(0);
            var half=RenderRescue(.5);
            var gone=RenderRescue(1);
            int changed=0;
            for(int i=0;i<visible.Length;i++){
                if(Math.Abs(visible[i]-gone[i])<50)continue;
                changed++;
                Check(Math.Abs(half[i]-(visible[i]+gone[i])*.5)<5,"half opacity without sliding");
            }
            Check(changed>100&&visible.SequenceEqual(RenderRescue(0)),"rescue sprite restored after cooldown");
            var wood=RenderGate("Wooden",false);
            var light=RenderGate("Wooden",true);
            int edge=(450*160+140)*4;
            Check(wood[edge]<125 && light[edge]>210,"leaf covers sloped light outside its cell only while closed");
            Check(!wood.SequenceEqual(RenderGate("Portcullis",false))&&!wood.SequenceEqual(RenderGate("Rock",false)),"independent gate materials");
            test=GateMap(SceneSun.NightBrightness);
            var nightLight=RenderGate("Wooden",true);
            var nightWood=RenderGate("Wooden",false);
            Check(nightLight[edge]<light[edge] && nightLight[edge]>nightWood[edge],"moonlight dims open doorway and closed leaf still covers light");
        }
        await TravelRoom(true);
        var oldApi=api;var access=assistantAccess;var oldSession=assistantSession;
        var posts=new List<JsonNode>();
        const string endpoint="/api/game/dungeon-finder";
        var catalogue=JsonNode.Parse("""
            {"canQueue":true,"roles":["tank","damage","support"],"preferredRole":"damage",
            "dungeons":[{"id":"halls","dungeonType":"Casual","partySummary":"Casual • 3–5 seats • 1 tank • 1 healer/support","name":"Sunken Halls","minimumRecommendedLevel":45,"maximumRecommendedLevel":50,"targetMinutes":52,"description":"Follow the flooded passages to the keeper."},
            {"id":"vault","dungeonType":"Hard","name":"Vault of Ash","minimumRecommendedLevel":48,"maximumRecommendedLevel":50}],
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
        var layout=ClientData.Text("test_dungeon/dungeon.json").Replace("\r\n","\n");
        var villageLayout=JsonNode.Parse(layout)!;
        villageLayout["dungeon"]!["id"]="frostlight_bellrunner";
        var authored=villageLayout["dungeon"]!;
        authored["stories"]=JsonNode.Parse("""[{"trigger":"area","id":"letter","x":49,"y":37,"width":3,"height":1}]""");
        authored["rules"]=JsonNode.Parse("""[{"trigger":0,"action":0,"targetId":"gate","sourceId":"lever","requiredSwitchId":"second"}]""");
        foreach(var item in JsonNode.Parse("""[{"id":"lever","kind":3,"cell":{"x":50,"y":37}},{"id":"second","kind":3,"cell":{"x":50,"y":36}},{"id":"book","kind":5,"cell":{"x":49,"y":37}}]""")!.AsArray())
            authored["objects"]!.AsArray().Add(item!.DeepClone());
        layout=villageLayout.ToJsonString();
        var assets=new JsonObject();
        foreach(var path in MediaArchive.Keys.Where(key=>key.StartsWith("test_dungeon/assets/")))
            assets[System.IO.Path.GetFileName(path)]=Convert.ToBase64String(MediaArchive.Read(path));
        arrival["package"]=new JsonObject{["dungeonJson"]=layout,["linkedContentJson"]=ClientData.Text("test_dungeon/linked-content.json"),["assets"]=assets};
        var expected=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(layout.Replace("\n","\r\n"))));
        var late=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool delay=false,failedRun=false,unlockApproved=false;
        var unlocked=JsonNode.Parse("""{"id":"vault-unlock","name":"The Sealed Vault","stage":"Pre-Release","minimumRecommendedLevel":17,"maximumRecommendedLevel":20,"targetMinutes":45}""")!;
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
        string harvestBody="";int lostReplies=0;
        bool festivalAvailable=false;
        int festivalLookups=0;
        bool festivalFault=false;
        bool oreRound=false,invalidSession=false;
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
            if(path==endpoint+"/festival"){
                festivalLookups++;
                if(festivalFault){
                    festivalFault=false;
                    var unavailable=SelfTest.Json("{}");
                    unavailable.StatusCode=System.Net.HttpStatusCode.ServiceUnavailable;
                    return unavailable;
                }
                return SelfTest.Json(new JsonObject{["available"]=festivalAvailable}.ToJsonString());
            }
            if(path==endpoint&&body?.Str("action")=="festival")return SelfTest.Json(empty.ToJsonString());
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
            if(path==DungeonRun.Path && body.Str("action") is "beginHarvest" or "finishHarvest"){
                var result=runState.DeepClone();
                if(body.Str("action")=="beginHarvest")
                    result["gather"]=JsonSerializer.SerializeToNode(new{profession=oreRound?"mining":"herbalism",interactionSessionId="session",
                        harvestIndex=2,requiredStrokeCount=invalidSession?4:3,interactionType=oreRound?"mining_pickaxe_strike_v1":"herbalism_sickle_sweep_v1"});
                else{
                    if(oreRound && lostReplies<2){
                        if(lostReplies++==0)harvestBody=body!.ToJsonString();
                        else if(harvestBody!=body!.ToJsonString())throw new System.IO.InvalidDataException("Changed recovery evidence");
                        throw new HttpRequestException("dropped receipt");
                    }
                    result["gather"]=JsonSerializer.SerializeToNode(new{profession=oreRound?"mining":"herbalism",success=true,isReplay=oreRound,
                        reward=new{interactionScore=new{score=87,band="excellent"},yieldItems=new[]{
                            new{itemDefinitionId=oreRound?"iron_ore":"wild_herb",quantityAwarded=4},
                            new{itemDefinitionId=oreRound?"gemstone":"starbloom",quantityAwarded=1}},
                            professionProgression=new{professionName=oreRound?"Mining":"Herbalism",previousLevel=41,newLevel=41,
                            experienceAwarded=60,bonusExperienceAwarded=30}}});
                }
                return SelfTest.Json(result.ToJsonString());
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
            await Board();await Press("type");
            Check(Find("dungeon",1)==null,"filter suppresses Hard");
            status=JsonNode.Parse("""{"queue":{"canStart":true,"maximum":4,"partySize":3,"dungeonType":"Casual","startSummary":"3/4 ready • Keep recruiting"}}""")!;
            await Press("queue");Capture("early");
            VerifyTrackerClear();
            void VerifyTrackerClear(){
                var button=Find("startRun")!;
                if(DesktopHudFrame(catalog,"hud_tracker",root.ActualWidth,root.ActualHeight) is {} tracker)
                    Check(!button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize)).IntersectsWith(tracker),"queue tracker clearance");
            }
            Check(posts.Last().Str("dungeonType")=="Casual"&&posts.Last().At("dungeonId")==null,"filtered random");
            status=empty;await Press("startRun");Check(posts.Last().Str("action")=="start","early start");
            status=JsonNode.Parse("""{"queue":{"offer":{"offerId":"token","dungeon":"Sunken Halls","players":3,"maximum":5,"progress":"2/8 enemies defeated"}}}""")!;
            session.Poll();await session.Pending;Capture("offer");
            status["queue"]!["offer"]!["accepted"]=true;
            await Press("acceptRun");Capture("accepted");
            Check(posts.Last().Str("offerId")=="token"&&posts.Last().Str("action")=="accept"&&Find("acceptRun")==null,"consent once");
            status=empty;await Press("declineRun");Check(posts.Last().Str("action")=="decline","withdraw consent");
            JsonNode Ready(int humans,bool leader=false,bool confirmed=false,string id="ticket")=>
                JsonSerializer.SerializeToNode(new{queue=new{partySize=5,maximum=5,dungeon="[Test] Test Dungeon",queuedAt=now.AddSeconds(-22),
                    readyCheck=new{id,leader,confirmed,ready=confirmed?humans:1,total=humans,role="damage",
                        roles=humans==2?new[]{"damage","healer"}:new[]{"damage"}}}})!;
            async Task Refresh(JsonNode value){status=value;session.Poll();await session.Pending;}
            await Refresh(Ready(1,true,true));
            Check(tradePrompt==null,"solo plus AI");
            for(int humans=2;humans<=5;humans++){
                var previousPosts=posts.Count;
                await Refresh(Ready(humans,true,true));
                Check(tradePrompt==null,"queue confirms leader");
                await Refresh(Ready(humans));
                Check(Find("confirmRole")!=null&&posts.Count==previousPosts,"explicit consent even for a single role");
                if(humans==2){
                    Capture("ready-check");
                    await Press("close");await Refresh(Ready(humans));
                    Check(tradePrompt==null&&posts.Count==previousPosts,"close defers without posting or reopening");
                    await Press("leave");await Press("roleAlt");
                    Capture("ready-healer");
                    await Press("leaveParty");Capture("ready-leave");
                    Check(posts.Count==previousPosts,"leave requires confirmation");
                    await Press("confirmRole");
                }
                status=Ready(humans,false,true);
                await Press("confirmRole");
                Check(posts.Last().Str("action")=="ready"&&posts.Last().Str("readyCheckId")=="ticket"&&
                    posts.Last().Str("role")==(humans==2?"healer":"damage")&&tradePrompt==null,"confirm role "+humans);
                await Press("leave");await Press("role");await Press("confirmRole");
                Check(posts.Last().Str("role")=="damage"&&posts.Last().Str("action")=="ready","edit while queued");
            }
            await Refresh(Ready(5));await Press("leaveParty");
            await Refresh(Ready(5,id:"replacement"));
            Check(Find("role")!=null,"stale leave warning dismissed on requeue");
            await Press("leaveParty");status=empty;await Press("leaveParty");
            Check(posts.Last().Str("action")=="declineReady"&&posts.Last().Str("readyCheckId")=="replacement"&&
                posts.Last().At("role")==null&&tradePrompt==null,"withdraw just the responding player");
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
            ActivateHudButton("social");await session.FestivalLookup;Capture("menu");
            Check(!MercButtons(hudMenu!).Any(b=>Equals(b.Tag,"Frostlight Festival")),"inactive festival hidden");
            Check(!MercButtons(hudMenu!).Any(b=>Equals(b.Tag,"World Bosses")),"boss shortcut removed from Social");
            CloseHudMenu();
            var beforeShortcutDiscord=discord;
            var beforeShortcutParty=partyState;
            discord=new JsonObject{["linked"]=true,["eligible"]=true};
            Check(PartyVoiceShortcut()==null,"linked account without a party");
            partyState=JsonSerializer.SerializeToNode(new {party=new {partyId="voice-party",members=new[]{new {characterId=MyCharacterId,memberKind="character"}}}});
            discord["linked"]=false;
            ActivateHudButton("social");await session.FestivalLookup;
            Check(!MercButtons(hudMenu!).Any(b=>Equals(b.Tag,"Join Voice")),"no shortcut for unlinked party");
            CloseHudMenu();
            discord["linked"]=true;
            partyState!["party"]!["members"]![0]!["memberKind"]="party_assistant";
            Check(PartyVoiceShortcut()==null,"assistant does not count as the player");
            partyState["party"]!["members"]![0]!["memberKind"]="character";
            festivalAvailable=true;
            ActivateHudButton("social");await session.FestivalLookup;Capture("party-voice");
            var fullMenu=MercButtons(hudMenu!).ToArray();
            Check(fullMenu.Select(b=>b.Tag as string).SequenceEqual(new[]{"Friends","Guild","Party","Join Voice","Guild Hall","The Tavern","Frostlight Festival"}),"voice follows Party before travel");
            Check(descendants(fullMenu[3]).OfType<Image>().Any(i=>i.Source!=null),"speaker art is rendered");
            fullMenu[3].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));Capture("party-voice-confirm");
            Check(hudMenu==null&&tradePrompt!=null&&voiceTarget==null,"shortcut requests consent before joining");
            CloseTradePrompt();
            Check(voiceTarget==null,"cancel leaves microphone off");
            discord["provisional"]=true;
            Check(PartyVoiceShortcut()==null,"guest cannot join from Social");
            discord["provisional"]=false;
            var originalParty=partyState;
            var partyCall=new VoiceTarget("fixture","offline-voice",MyCharacterId,"voice-party","already-joined");
            voiceTarget=partyCall;
            var fixtureRoom=JsonSerializer.SerializeToNode(new {state="connected",applicationId=DiscordNative.AppId.ToString(),
                callId=partyCall.Call,characterId=MyCharacterId,partyId=partyCall.GroupId,lobbyId="1",discordId="2",
                members=new[]{new {characterId=MyCharacterId,discordId="2",muted=false}}})!;
            voice=new DiscordVoice(new VoiceRoom(fixtureRoom,partyCall,false));
            ActivateHudButton("social");await session.FestivalLookup;Capture("party-voice-leave");
            var leaveMenu=MercButtons(hudMenu!).ToArray();
            Check(leaveMenu.Select(b=>b.Tag as string).SequenceEqual(new[]{"Friends","Guild","Party","Leave Voice","Guild Hall","The Tavern","Frostlight Festival"}),"Leave replaces Join without shifting travel");
            Check(descendants(leaveMenu[3]).OfType<Image>().Any(i=>i.Source!=null),"leave keeps speaker art");
            voiceTarget=partyCall with {Call="replacement"};
            leaveMenu[3].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(voiceTarget?.Call=="replacement"&&voice.Live,"stale shortcut cannot end a later call");
            ActivateHudButton("social");await session.FestivalLookup;
            UpdateLayout();
            var leaveButton=MercButtons(hudMenu!).Single(b=>Equals(b.Tag,"Leave Voice"));
            var oldCall=voice;
            leaveButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(voiceTarget==null&&voice==null&&!oldCall.Live&&hudMenu==null&&tradePrompt==null,"Leave closes only the active call");
            Check(ReferenceEquals(partyState,originalParty)&&PartyVoiceShortcut()=="voice-party","party retained after voice exit");
            ActivateHudButton("social");await session.FestivalLookup;
            UpdateLayout();
            Check(Equals(MercButtons(hudMenu!).ElementAt(3).Tag,"Join Voice"),"Join returns below Party after leaving voice");
            CloseHudMenu();
            voiceTarget=partyCall with {GroupId="tavern",ZoneRevision=1};
            ActivateHudButton("social");await session.FestivalLookup;
            UpdateLayout();
            Check(Equals(MercButtons(hudMenu!).ElementAt(3).Tag,"Join Voice"),"nearby call retains party join");
            CloseHudMenu();voiceTarget=null;
            partyState=beforeShortcutParty;discord=beforeShortcutDiscord;
            ConfirmPartyVoice("voice-party");
            Check(tradePrompt==null&&voiceTarget==null,"expired shortcut ignored");
            festivalFault=true;
            ActivateHudButton("social");CloseHudMenu();await session.FestivalLookup;
            Check(hudMenu==null,"late festival result does not reopen Social");
            festivalFault=true;
            var beforeLookup=festivalLookups;
            ActivateHudButton("social");await session.FestivalLookup;Capture("festival");
            Check(festivalLookups==beforeLookup+2,"solo Social recovers after a transient 503");
            var shortcuts=MercButtons(hudMenu!).ToArray();
            Check(shortcuts.Select(b=>b.Tag as string).SequenceEqual(new[]{"Friends","Guild","Party","Guild Hall","The Tavern","Frostlight Festival"}),"active festival order");
            shortcuts.Last().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await session.Pending;
            Check(hudMenu==null&&posts.Last().Str("action")=="festival"&&posts.Last().At("dungeonId")==null&&posts.Last().At("role")==null,"festival requests server-selected entry");
            festivalAvailable=false;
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
            // Admission metadata arrives with the server listing, independently of the local map.
            var listing=new JsonObject{["id"]="22b80187df0b45a3be5b26e6b01b8cbf",["name"]="Test Dungeon",["stage"]="Test",
                ["minimumRecommendedLevel"]=10,["maximumRecommendedLevel"]=15,["targetMinutes"]=50,["description"]=null};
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
            Check(reads==beforeUnlock+3&&Find("dungeon",1)?.Content is TextBlock unlockedName&&unlockedName.Text.Contains("[Pre-Release] The Sealed Vault"),"newly unlocked dungeon from fresh catalogue");
            await Press("queue");Check(posts.Last().Str("dungeonId")=="vault-unlock","quest-unlocked id");
            await Board();await Press("dungeon");Capture("test-selection");
            Check(Find("dungeon")?.Content is TextBlock line&&line.Text.Contains("[Test] Test Dungeon")&&line.Text.Contains("~50 min"),"Test Dungeon listing for approved staff");
            status=waiting.DeepClone();status["queue"]!["dungeon"]=listing.Str("name");
            await Press("queue");Capture("test-queue");
            Check(posts.Last().Str("dungeonId")==listing.Str("id")&&posts.Last().Str("action")=="queue","Test Dungeon catalogue id");
            status=JsonNode.Parse("""{"queue":null,"travel":{"runId":"run-1"}}""")!;
            session.Poll();await session.Pending;
            Check(run!=null&&indoor!=null&&homeHub==null&&world==null&&posts.Last().Str("action")=="enter"&&posts.Last().Str("layoutSha256")=="","assignment");
            // Drive movement explicitly. The real 16 ms timer would consume the elapsed input interval.
            movementTimer.Stop();
            var room=indoor!;
            // An existing floor actor should follow its party card, regardless of snapshot order.
            partyState=JsonNode.Parse("""{"party":{"members":[{"characterId":"CASEY","displayName":"Casey","effectiveAppearance":{"helmetStyle":1000,"gearRightStyle":1000}}]}}""");
            RenderPartyHud();
            Check(room.DungeonGuestAppearance("Casey").Int("helmetStyle")==1000,"late equipped party outfit");
            var remoteMember=partyState!.At("party").Rows("members").Single();
            remoteMember["effectiveAppearance"]=new JsonObject{["helmetStyle"]=-1,["gearRightStyle"]=7};
            RenderPartyHud();
            Check(room.DungeonGuestAppearance("Casey").Int("helmetStyle")==-1,"unequip after entry");
            var delta=Member("Casey",10900);
            delta["appearance"]="invalid";
            var rosterUpdate=new JsonObject{["members"]=new JsonArray(delta)};
            room.ApplyDungeon(rosterUpdate);
            Check(room.DungeonGuestAppearance("Casey").Int("gearRightStyle")==7,"legacy movement preserves gear");
            delta["effectiveAppearance"]=new JsonObject{["helmetStyle"]=13};
            room.ApplyDungeon(rosterUpdate);
            Check(room.DungeonGuestAppearance("Casey").Int("helmetStyle")==13,"run equipment wins");
            delta.AsObject().Remove("effectiveAppearance");
            room.ApplyDungeon(rosterUpdate);
            Check(room.DungeonGuestAppearance("Casey").Int("helmetStyle")==13,"movement delta keeps equipped look");
            delta["effectiveAppearance"]=null;
            delta["appearance"]=new JsonObject{["hairStyle"]=6};
            room.ApplyDungeon(rosterUpdate);
            Check(room.DungeonGuestAppearance("Casey").Int("gearRightStyle")==7,"fallback after projection withdrawn");
            partyState=new JsonObject{["party"]=new JsonObject{["members"]=arrival["assistants"]!.DeepClone()}};
            RenderPartyHud();Check(PartyHudMembers.Count()==3,"all initial AI cards");
            Check(room.DungeonGuestAppearance("Casey").Int("hairStyle")==6,"departed party removes cached outfit");
            delta["effectiveAppearance"]=new JsonObject{["helmetStyle"]=1000,["gearRightStyle"]=1000,["gearLeftStyle"]=1000,
                ["bottomStyle"]=1002,["topStyle"]=1000,["glovesStyle"]=1000,["bootsStyle"]=1000};
            room.ApplyDungeon(rosterUpdate);
            Check(room.DungeonGuestAppearance("Casey").Int("glovesStyle")==1000,"custom outfit on existing floor actor");
            var firstPartyCard=(Canvas)partyHud!.Children[0];
            var firstAvatar=firstPartyCard.Children.OfType<AnimatedAvatar>().Single();
            await firstAvatar.PrimeAsync();
            Check(firstAvatar.HasFrame,"party portrait ready before vitals update");
            var members=partyState["party"]!["members"]!.AsArray();
            var savedMembers=members.DeepClone();
            members[0]!["currentHealth"]=JsonNode.Parse("17");
            members[0]!["maximumHealth"]=JsonNode.Parse("100");
            RenderPartyHud();
            Check(ReferenceEquals(partyHud.Children[0],firstPartyCard) && firstPartyCard.Children.Contains(firstAvatar) &&
                descendants(firstPartyCard).OfType<TextBlock>().Any(t=>t.Text=="HP 17/100"),"vitals refresh keeps the loaded party portrait");
            members[0]!["effectiveAppearance"]=new JsonObject{["hairStyle"]=12};
            RenderPartyHud();
            Check(!firstPartyCard.Children.Contains(firstAvatar),"changed appearance replaces the party portrait");
            var changedAvatar=firstPartyCard.Children.OfType<AnimatedAvatar>().Single();
            Check(changedAvatar.HasFrame||changedAvatar.ShowingPreviousPortrait,"no blank portrait during skin changes");
            await changedAvatar.PrimeAsync();
            Check(changedAvatar.HasFrame&&!changedAvatar.ShowingPreviousPortrait,"new portrait replaces temporary image");
            partyState["party"]!["members"]=savedMembers;
            RenderPartyHud();
            await room.PrimeAsync();room.InvalidateVisual();Capture("arrival");
            Check(room.OnFloor("hire")&&room.OnFloor("remote")&&room.OnFloor("bot")&&room.OnFloor("Casey"),"starting roster");
            var visitor=Member("River",10700);
            visitor["effectiveAppearance"]=new JsonObject{["helmetStyle"]=13,["gearRightStyle"]=7,["topStyle"]=16};
            visitor["activeCosmeticCompanion"]=new JsonObject{["characterCompanionId"]="griffin",["displayName"]="Griffin",["visualAssetKey"]="pet.griffin"};
            visitor["activeClassCompanion"]=new JsonObject{["classPetId"]="wolf",["displayName"]="Wolf",["visualAssetKey"]="enemy.wolf.gray"};
            runState["members"]=new JsonArray(visitor);
            runState["activeHires"]=new JsonArray();
            run!.Command("state");await run.Pending;
            Check(posts.Last().Str("layoutSha256")==expected&&room.OnFloor("River")&&!room.OnFloor("hire")&&!room.OnFloor("remote")&&!room.OnFloor("Casey")&&room.OnFloor("bot"),"human priority and departed summoner");
            runState["members"]=new JsonArray(Member("River",10700));
            runState.AsObject().Remove("activeHires");run.Command("state");await run.Pending;
            Check(!room.OnFloor("hire"),"delta reactivated hire");
            Check(PartyHudMembers.Single().Str("characterId")=="bot","stale party snapshot cannot restore parked cards");
            await room.PrimeAsync();room.InvalidateVisual();Capture("human");
            Check(room.DungeonGuestAppearance("River").Int("gearRightStyle")==7&&room.DrawnPets>=2,
                "unrelated adventurer keeps equipment and both pets through position-only updates");
            var dismissed=Member("River",10700);
            dismissed["activeClassCompanion"]=null;
            dismissed["activeCosmeticCompanion"]=null;
            room.ApplyDungeon(new JsonObject{["members"]=new JsonArray(dismissed)});
            var survey=JsonNode.Parse("""{"fog":true,"fogRadius":4,"sight":[[37,49,52]],"clearRooms":[[52,35,56,39]],"here":{"x":51,"y":37},"area":"The Crossing","music":"BONE_RISING","checkpoint":true,"warp":0,"seen":[[33,49,52],[34,47,54],[35,46,56],[36,46,56],[37,45,56],[38,46,56],[39,46,56],[40,47,54],[41,49,52]],"markers":[{"kind":4,"id":"gate","name":"Portcullis","cell":{"x":52,"y":37},"use":true,"blocked":true,"amount":0,"style":"Portcullis"},{"kind":7,"id":"travel","name":"Cavern","use":true,"cell":{"x":51,"y":38}},{"kind":6,"id":"camp","name":"Camp","cell":{"x":50,"y":37}}]}""")!;
            var contacts=survey["markers"]!.AsArray();
            contacts.Add(JsonNode.Parse("""{"kind":10,"cell":{"x":47,"y":35},"id":"ore","radar":{"resourceDefinitionId":"copper_ore_vein","objectiveTarget":true}}"""));
            contacts.Add(JsonNode.Parse("""{"kind":10,"cell":{"x":55,"y":39},"id":"herb","radar":{"resourceDefinitionId":"wild_herb_patch"}}"""));
            contacts.Add(JsonNode.Parse("""{"kind":10,"cell":{"x":54,"y":36},"id":"not-learned"}"""));
            contacts.Add(JsonNode.Parse("""{"kind":10,"cell":{"x":52,"y":31},"id":"fog","radar":{"resourceDefinitionId":"wild_herb_patch"}}"""));
            contacts.Add(JsonNode.Parse("""{"kind":10,"cell":{"x":54,"y":37},"id":"locked","locked":true,"radar":{"resourceDefinitionId":"wild_herb_patch"}}"""));
            contacts.Add(JsonNode.Parse("""{"kind":7,"route":true,"cell":{"x":54,"y":35},"id":"forest","name":"To Frostlight Forest","use":false}"""));
            runState["exploration"]=survey;
            run.Command("state");await run.Pending;
            Check(run.Map.Seen(51,37)&&!run.Map.Seen(51,30)&&!run.Map.Allowed(new Point(10500,-7500))&&run.Map.Track=="music_mausoleum","fog, music and closed door");
            var radarItems=run.Map.HarvestContacts().ToList();
            Check(radarItems.Count==2&&radarItems[0].Focus&&radarItems[0].Icon=="resource_node_ore"&&
                radarItems[1].Icon=="resource_node_herb","radar uses only visible unlocked professions");
            var oreNode=contacts[3]!;
            var oreContact=oreNode["radar"]!.DeepClone();
            oreNode.AsObject().Remove("radar");oreNode["opening"]=true;oreNode["remaining"]=600000;
            run.Command("state");await run.Pending;
            Check(!run.Map.Markers.Any(m=>m.Str("id")=="ore"),"consumed resource removed from drawing and hit testing");
            Check(run.Map.HarvestContacts().Single().Icon=="resource_node_herb","hide depleted node without countdown");
            room.InvalidateVisual();Capture("harvest-wait");
            oreNode["opening"]=false;
            run.Command("state");await run.Pending;
            Check(run.Map.HarvestContacts().Count()==1,"client cannot restore a missing contact");
            oreNode["radar"]=oreContact;oreNode["remaining"]=0;
            run.Command("state");await run.Pending;
            Check(run.Map.HarvestContacts().Count()==2,"server respawn restores the rock");
            ActivateHudButton("location");room.InvalidateVisual();Capture("explore");
            void LocationClick(string name){
                LayoutMerc();
                var button=MercButtons(hudMenu!).Single(b=>b.Tag?.ToString()==name);
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            LocationClick("Map · The Crossing");
            Check(run.Map.Route(run.Map.Markers.Single(m=>m.Str("id")=="forest"))&&
                !run.Map.Route(run.Map.Markers.Single(m=>m.Str("id")=="travel")),"only linked routes get signs");
            Check(run.Map.Expanded,"expanded map");room.InvalidateVisual();Capture("map");
            ActivateHudButton("location");LocationClick("Minimap");
            ActivateHudButton("location");LocationClick("Use · Portcullis");await run.Pending;
            Check(posts.Last().Str("action")=="use"&&posts.Last().Str("targetId")=="gate","use gate");
            var moving=survey["markers"]![0]!;
            moving["amount"]=.45;moving["opening"]=true;moving["remaining"]=550;
            Check(Math.Abs(DungeonMap.Amount(moving,275)-.725)<.001,"interpolate from server time");
            moving["blocked"]=false;survey["warp"]=1;
            ActivateHudButton("location");LocationClick("Travel · Cavern");await run.Pending;
            Check(posts.Last().Str("targetId")=="travel"&&run.Map.Survey.Int("warp")==1,"warp acknowledged");
            ActivateHudButton("location");LocationClick("Return to checkpoint");await run.Pending;
            Check(posts.Last().Str("action")=="checkpoint","checkpoint");
            room.InvalidateVisual();LayoutMerc();room.UpdateLayout();
            var signCamera=room.Scene!.WorldCamera(room.Local.DisplayLocation,room.ActualWidth,room.ActualHeight);
            var forest=run.Map.Markers.Single(m=>m.Str("id")=="forest");
            var routePoint=signCamera.Screen(run.Map.Anchor(forest));
            var routeBox=run.Map.RouteLabel(forest,routePoint,signCamera.Scale*run.Map.Tile);
            var routeClick=room.Scene.ToDisplay(new Point(routePoint.X,routeBox.Y+11));
            var beforeRoute=posts.Count;
            room.RoomClick(routeClick);
            Check(posts.Count==beforeRoute,"out-of-range linked route cannot travel");
            contacts.Last()!["use"]=true;
            run.Command("state");await run.Pending;
            room.InvalidateVisual();LayoutMerc();room.UpdateLayout();
            room.RoomClick(routeClick);await run.Pending;
            Check(posts.Last().Str("targetId")=="forest"&&posts.Last().Str("action")=="use","click visible route label to travel");
            contacts.Last()!["use"]=false;
            survey["markers"]=JsonNode.Parse("""[{"kind":3,"id":"lever","name":"Power lever","cell":{"x":50,"y":37},"use":false},{"kind":4,"id":"gate","name":"Entrance","cell":{"x":52,"y":36},"spriteTiles":[{"offset":{"x":1,"y":0},"index":0}],"blocked":true}]""");
            void TapFactory(int x,int y){
                room.InvalidateVisual();LayoutMerc();room.UpdateLayout();
                var camera=room.Scene!.WorldCamera(room.Local.DisplayLocation,room.ActualWidth,room.ActualHeight);
                room.RoomClick(room.Scene.ToDisplay(camera.Screen(new Point((x+.5)*run.Map.Tile,-(y+.5)*run.Map.Tile))));
            }
            run.Command("state");await run.Pending;
            TapFactory(50,37);
            Check(interactionNotice=="Move closer to interact.","distant switch does not activate");
            survey["markers"]![0]!["use"]=true;
            run.Command("state");await run.Pending;
            TapFactory(50,37);await run.Pending;
            Check(posts.Last().Str("action")=="use"&&posts.Last().Str("targetId")=="lever","click switch sends use");
            survey["markers"]![0]!["opening"]=true;
            run.Command("state");await run.Pending;
            Check(interactionNotice=="Entrance · Switches 1/2","switch feedback after server update");
            interactionNotice=null;
            TapFactory(53,36);
            Check(interactionNotice=="Entrance · Switches 1/2","gate footprint reports progress");
            ActivateHudButton("location");LocationClick("Adventure Journal");
            Check(panels.ContainsKey("Progress")&&readingJournal&&journalPage==null,"journal shortcut inside dungeon");
            ClosePanel("Progress");
            TapFactory(49,37);
            Check(readingJournal&&journalPage=="frostlight_bellrunner:letter:"&&panels.ContainsKey("Progress"),"area prop opens a credited page");
            DrawProgress(JsonNode.Parse("""{"adventureJournal":[{"id":"frostlight_bellrunner:letter:staff","book":"Frozen Toy Factory","order":2,"title":"The undelivered letter","source":"Snowbound envelope","passage":"Dear Buttons, I’ve outgrown my red train. Could you give it to someone who hasn’t got one?"},{"id":"elsewhere:other:live","book":"Elsewhere","passage":"Unrelated story"}]}"""));
            Capture("factory-letter");
            Check(!TutorialParts(panelHosts["Progress"]).OfType<TextBlock>().Any(t=>t.Text=="Unrelated story"),"letter isolates the selected page");
            ClosePanel("Progress");
            var route=JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"workshop-route.json")))!;
            int exits=0;
            Point? goal=null;
            using(var story=DungeonStory.Create(this,route,p=>goal=p,()=>exits++)!){
                var progress=JsonNode.Parse("""{"exploration":{"here":{"x":53,"y":158},"markers":[{"kind":3,"id":"part_44","cell":{"x":45,"y":107}}]},"open":[],"defeated":[]}""")!;
                void PressGuide(string id)=>((Button)story.Screen!.Elements[id]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                story.Update(progress);
                await story.Ready;
                await Task.Delay(480);
                Capture("story");
                Check(story.Animated&&story.Title=="The mountain road"&&story.Screen!.Values["ui.speaker"]=="Buttons","animated guide on entry without storyNotice");
                story.Elapse(4000);
                story.Update(progress);
                Check((string)((Button)story.Screen!.Elements["guide_next"]).Content=="Continue (1s)","countdown survives map snapshots");
                Capture("story-countdown");
                story.Elapse(1000);
                Check(story.Screen.Values["ui.next"]=="Continue (5s)","automatic advance starts a new five seconds");
                string currentLine=story.Screen!.Values["ui.speech"];
                Check(currentLine.Contains("last toy inspector"),"second intro panel");
                progress["encounterInProgress"]=true;
                story.Update(progress);
                story.Elapse(6000);
                Check(!story.Showing,"combat interrupts guide");
                progress["encounterInProgress"]=false;
                story.Update(progress);
                Check(story.Showing&&story.Screen!.Values["ui.speech"]==currentLine,"resume the interrupted line");
                PressGuide("guide_skip");
                story.Update(progress);
                Check(!story.Showing&&goal==new Point(46,154),"skip leaves letter guidance");
                PressGuide("guideTask");
                Check(story.Showing&&story.Title=="The mountain road"&&story.Screen!.Values["ui.next"]=="Continue (5s)","replay latest chapter with fresh timer");
                PressGuide("guide_skip");
                var hiddenIds=new JsonArray();
                foreach(var enemy in route.Rows("objects").Where(o=>o.Str("encounterId")=="scouts"))hiddenIds.Add(enemy.Str("id"));
                progress["defeated"]=hiddenIds;
                foreach(var page in route.Rows("stories").Skip(1)){
                    switch(page.Str("trigger")){
                        case "open":progress["open"]!.AsArray().Add(page.Str("target"));break;
                        case "activated":progress["exploration"]!["markers"]![0]!["opening"]=true;break;
                        case "area":progress["exploration"]!["here"]=page.DeepClone();break;
                        case "complete":progress["completed"]=true;break;
                    }
                    story.Update(progress);
                    Check(story.Showing&&story.Title==page.Str("title")&&exits==0,"chapter "+page.Str("title"));
                    Check(story.Screen!.Values["ui.speech"]==page.Str("cue"),"authored scene cue");
                    PressGuide("guide_next");
                    if(page.Int("order")==5)Check(story.Screen!.Values["ui.speech"].Contains("wish inside"),"inspector passage");
                    while(story.Showing){
                        if(story.Screen!.Values["ui.next"]=="Leave"){
                            story.Elapse(6000);
                            Check(story.Showing&&exits==0,"auto advance cannot exit dungeon");
                        }
                        PressGuide("guide_next");
                    }
                    if(page.Int("order")==4){
                        Check(goal==new Point(45,107)&&story.Screen!.Values["ui.task"].Contains("left lever"),"assembly guidance");
                        await Task.Delay(400);
                        Capture("story-task");
                    }
                    if(page.Int("order")==5){
                        Check(story.Screen!.Values["ui.task"].Contains("wind-up"),"first wave");
                        var id=route.Rows("objects").First(o=>o.Str("encounterId")=="winders").Str("id");
                        progress["npcClocks"]=JsonNode.Parse("""[{"pursuit":[{"x":45.7,"y":104}]}]""");
                        progress["npcClocks"]![0]!["id"]=id;
                        story.Update(progress);
                        Check(goal==new Point(46,104),"guide follows the approaching wave");
                        progress["npcClocks"]![0]!["approaching"]=true;
                        story.Update(progress);
                        Check(story.Screen!.Elements["guideTask"].IsVisible==false,"incoming wave leaves the map clear");
                        progress["npcClocks"]![0]!["approaching"]=false;
                        story.Update(progress);
                    }
                    if(page.Int("order")==11){
                        progress["clearNotice"]="+100 gold · +20 Frostlight tokens · First clear: 1 x Buttons' Present (bag). Open it to welcome your pet.";
                        progress["encounterInProgress"]=true;
                        story.Update(progress);
                        Check(!story.Showing,"receipt waits for combat");
                        progress["encounterInProgress"]=false;
                        story.Update(progress);
                        await Task.Delay(450);
                        Capture("dungeon-rewards");story.Elapse(6000);
                        story.Screen!.Actions["ui.skip"]();
                        Check(story.Showing&&!story.Acknowledged&&story.Screen.Values["ui.next"]=="Got it","clear receipt requires acknowledgement");
                        Check(story.Title=="Clear rewards"&&story.Screen!.Values["ui.speech"].Contains("Buttons"),"payout before exit");
                        PressGuide("reward_next");
                        story.Update(progress);
                        Check(!story.Showing&&exits==0,"receipt once with exit still optional");
                    }
                }
                Check(exits==1,"finish once after epilogue");
                var nodes=catalog.Document(ProgressDoc).At("nodes")!.AsArray();
                var payout=catalog.Node(ProgressDoc,"dungeonRewards")!;
                int slot=nodes.IndexOf(payout);
                nodes.RemoveAt(slot);
                try{
                    using var legacy=DungeonStory.Create(this,route,_=>{},()=>{})!;
                    legacy.Update(JsonNode.Parse("""{"reviewClear":true,"clearNotice":"+10 gold"}""")!);
                    await legacy.Ready;await Task.Delay(430);Capture("clear-receipt");legacy.Elapse(6000);
                    Check(legacy.Showing&&legacy.Screen!.Values["ui.speech"]=="+10 gold","old layout receipt");
                }finally{nodes.Insert(slot,payout);}
                using(var plain=DungeonStory.Create(this,JsonNode.Parse("""{"stories":[{"id":"a","order":1,"trigger":"arrival","book":"Caves","title":"Darkness","source":"Scout","cue":"Follow me"}]}""")!,_=>{},()=>{})!){
                    plain.Update(new JsonObject());await Task.Delay(440);
                    Capture("other-story");
                    Check(plain.Showing&&plain.Follower==null&&plain.Screen!.Values["ui.book"]=="CAVES"&&plain.Screen.Values["ui.speaker"]=="Scout","map narrative without event guide");
                    plain.Screen!.Actions["ui.skip"]();
                    Check(!plain.Showing,"dismiss generic story");
                }
                int returns=0;
                using(var review=DungeonStory.Receipt(this,()=>returns++)){
                    review.Update(JsonNode.Parse("""{"reviewClear":true,"clearNotice":"+100 gold. Present delivered (mail)"}""")!);
                    Check(review.Showing&&review.Screen!.Values["ui.next"]=="Leave","review before travel without a guide");
                    await Task.Delay(440);Capture("other-rewards");review.Elapse(6000);
                    review.Screen!.Actions["ui.next"]();
                    Check(review.Acknowledged&&returns==1,"return after acknowledgement");
                }
                using var fresh=DungeonStory.Create(this,route,_=>{},()=>{})!;
                fresh.Update(JsonNode.Parse("""{"open":["part_1"]}""")!);
                Check(fresh.Showing&&fresh.Title=="The mountain road","repeat visit");
                fresh.Screen!.Actions["ui.skip"]();
                Check(fresh.Title=="The undelivered letter","late party catch-up");
                await fresh.Ready;
            }
            survey["markers"]=JsonNode.Parse("""[{"kind":9,"id":"cache","name":"Chest","cell":{"x":52,"y":37},"use":true},{"kind":10,"id":"fern","name":"Fern","cell":{"x":50,"y":37},"use":true},{"kind":11,"id":"captive","name":"Scout","cell":{"x":51,"y":38},"use":true}]""");
            survey["reward"]=JsonNode.Parse("""{"done":1,"total":3}""");
            run.Command("state");await run.Pending;
            ActivateHudButton("location");room.InvalidateVisual();Capture("treasure");
            LocationClick("Open · Chest");await run.Pending;
            Check(posts.Last().Str("targetId")=="cache"&&posts.Last().Str("action")=="use","open by placement");
            survey["markers"]![0]!["use"]=false;
            survey["markers"]![0]!["opening"]=true;
            survey["reward"]!["offer"]=JsonNode.Parse("""{"id":"offer1","itemName":"Ruby","quantity":2,"seconds":10}""");
            run.Command("state");await run.Pending;
            ActivateHudButton("location");room.InvalidateVisual();Capture("roll");
            LocationClick("Roll · Ruby ×2");await run.Pending;
            Check(posts.Last().Str("action")=="roll"&&posts.Last().Str("targetId")=="offer1","answer current roll");
            survey["reward"]!["offer"]!["id"]="offer2";
            run.Command("state");await run.Pending;
            ActivateHudButton("location");LocationClick("Pass");await run.Pending;
            Check(posts.Last().Str("action")=="pass"&&posts.Last().Str("targetId")=="offer2","pass next offer");
            survey["reward"]!.AsObject().Remove("offer");
            run.Command("state");await run.Pending;
            room.InvalidateVisual();
            LayoutMerc();
            room.UpdateLayout();
            var tapCamera=room.Scene!.WorldCamera(room.Local.DisplayLocation,room.ActualWidth,room.ActualHeight);
            var fernPoint=tapCamera.Screen(run.Map.Anchor(run.Map.Markers.Single(m=>m.Str("id")=="fern")));
            Check(room.Scene.WorldZoom==1.2 && Math.Abs(tapCamera.Width*1.2-room.ActualWidth)<.001,"authored scene zoom preserves HUD width");
            var nameAnchor=new Point(fernPoint.X,fernPoint.Y-42);
            var counter=IndoorScene.LabelTransform(room.Scene.WorldZoom,nameAnchor.X,nameAnchor.Y);
            Check((counter.Transform(nameAnchor)-nameAnchor).Length<.001 &&
                Math.Abs(counter.TransformBounds(new Rect(0,0,176,46)).Width*room.Scene.WorldZoom-176)<.001 &&
                Math.Abs(counter.TransformBounds(new Rect(0,0,176,46)).Height*room.Scene.WorldZoom-46)<.001,
                "regular size for dungeon name and role stack around the head anchor");
            Check((room.ProjectPlayer(28.8)-room.Scene.ToDisplay(tapCamera.Screen(room.Local.DisplayLocation)-new Vector(0,28.8))).Length<.001,
                "arrival effect uses the zoomed player projection");
            var herbHit=new JsonObject{["kind"]=10};
            var rescueHit=new JsonObject{["kind"]=11};
            var personHit=new JsonObject{["kind"]=1};
            var overlap=new (Rect Area,JsonNode Spawn)[]{
                (new Rect(-10,-10,20,20),herbHit),(new Rect(-2,-10,20,20),rescueHit),
                (new Rect(-28,-79,56,115),personHit)};
            Check(IndoorView.DungeonHit(new Point(1,0),overlap)==herbHit&&
                IndoorView.DungeonHit(new Point(7,0),overlap)==rescueHit&&
                IndoorView.DungeonHit(new Point(-9,-9),overlap)==personHit,
                "Nearest circular object wins and its empty corners leave the NPC clickable");
            room.RoomClick(room.Scene.ToDisplay(fernPoint));
            await run.Pending;
            Check(posts.Last().Str("targetId")=="fern"&&posts.Last().Str("action")=="beginHarvest","gather by placement");
            void HarvestClick(string text){
                LayoutMerc();
                var b=MercButtons(tradePrompt!).Single(b=>Equals(b.Content,text));
                b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
            }
            Check(gathering?.Surface!=null,"dungeon sickle opens");
            HarvestClick("×");
            Check(gathering!.Surface==null && posts.Last().Str("action")=="beginHarvest","cancel without claiming");
            invalidSession=true;
            ActivateHudButton("location");LocationClick("Gather · Fern");await run.Pending;
            Check(gathering.Surface==null && tradePrompt==null,"unsupported session is closed");
            invalidSession=false;
            foreach(bool mine in new[]{false,true}){
                oreRound=mine;
                string label=mine?"Vein":"Fern";
                survey["markers"]![1]!["name"]=label;
                survey["markers"]![1]!["id"]=mine?"ore":"fern";
                run.Command("state");await run.Pending;
                ActivateHudButton("location");LocationClick("Gather · "+label);await run.Pending;
                var begin=posts.Last();
                var work=gathering.Surface!;
                Check(work!=null&&begin.Str("action")=="beginHarvest"&&Guid.TryParse(begin.Str("clientActionId"),out _),"signed-in gathering start");
                Capture(mine?"mining":"herbalism");
                work!.TestStroke(mine);work.TestStroke(mine,!mine);work.TestStroke(mine);
                work.TestElapsed(849);
                Check(posts.Last()==begin,"no early finish");
                work.TestElapsed(850);await run.Pending;
                if(mine){
                    Check(lostReplies==2 && gathering.Surface==null && posts.Last().ToJsonString()==harvestBody,"both lost replies retain one completed attempt");
                    ActivateHudButton("location");LocationClick("Gather · "+label);await run.Pending;
                    Check(gathering.Surface==null && tradePrompt!=null && MercButtons(tradePrompt).Any(b=>Equals(b.Content,"Done")) && posts.Last().ToJsonString()==harvestBody,"node tap resumes the original finish without starting a second minigame");
                }
                var end=posts.Last();
                Check(end.Str("action")=="finishHarvest" && end.Str("clientActionId")==begin.Str("clientActionId") &&
                    end.Str("targetId")==begin.Str("targetId")&&end.Str("runId")=="run-1"&&end.Str("interactionSessionId")=="session"&&
                    end.Int("harvestIndex")==2&&end.At("score")==null&&end.At("interactionEvidence").Rows("strokes").Select(n=>n.Str("direction"))
                    .SequenceEqual(mine?Enumerable.Repeat("raise_then_strike",3):new[]{"left_to_right","right_to_left","left_to_right"}),"run-bound outdoor strokes");
                Check(!mine||harvestBody==end.ToJsonString(),"retry same evidence on lost reply");
                Capture(mine?"mining-reward":"herbalism-reward");
                HarvestClick("Done");
            }
            ActivateHudButton("location");LocationClick("Rescue · Scout");await run.Pending;
            Check(posts.Last().Str("targetId")=="captive","rescue by placement");
            var rescued=survey["markers"]![2]!;
            rescued["visual"]=new JsonObject{["transition"]=6,["hideWhenOpen"]=true};
            rescued["opening"]=true;rescued["amount"]=.25;rescued["remaining"]=375;rescued["use"]=false;
            run.Command("state");await run.Pending;
            Check(Math.Abs(DungeonMap.Amount(rescued,125)-.5)<.001,"rescue timing from partial snapshot");
            rescued["amount"]=1;rescued["remaining"]=0;
            run.Command("state");await run.Pending;
            room.InvalidateVisual();Capture("rescue-collected");
            rescued["opening"]=false;rescued["amount"]=0;rescued["use"]=true;
            survey["markers"]![2]!["style"]="Pickup";
            run.Command("state");await run.Pending;
            ActivateHudButton("location");LocationClick("Collect · Scout");await run.Pending;
            Check(posts.Last().Str("targetId")=="captive","pickup reuses scoped use action");
            runState.AsObject().Remove("exploration");run.Command("state");await run.Pending;
            var npc=run.Map.Objects.Single(n=>n.Int("kind")==1);
            var previousName=npc.Str("name");
            npc["name"]="Merry";
            var otherTasks=new JsonArray();
            foreach(var title in new[]{"Forest Forager (Daily)","Trim the Tree (Daily)","Snow Day (Daily)","Overtime (Weekly)","Snow Crew (Weekly)","Winter Trails (Weekly)"})
                otherTasks.Add(new JsonObject{["id"]="festival."+otherTasks.Count, ["name"]=title, ["description"]="Help Merry.",
                    ["offerNpcId"]=npc.Str("contentId"),["required"]=1,["progress"]=0,["accepted"]=false});
            runState["npcQuests"]=otherTasks;
            run.Command("state");await run.Pending;
            Check(room.DungeonQuestIndicator(npc.Str("contentId"))=="quest","adventure NPC receives gold offer marker");
            room.InvalidateVisual();Capture("marker-available");
            runState["market"]=JsonNode.Parse("""{"canTrade":true,"text":"Choose a Frostlight decoration."}""");
            room.SelectDungeon!(npc);await run.Pending;
            LayoutMerc();foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Capture("market-quests");
            runState.AsObject().Remove("npcQuests");
            Button ShopControl(string tag){
                LayoutMerc();
                var buttons=descendants(panelHosts["NPC"]).OfType<Button>().ToList();
                return buttons.FirstOrDefault(b=>Equals(b.Tag,tag))??
                    throw new InvalidOperationException("Missing "+tag+" in "+string.Join(",",buttons.Select(b=>b.Tag)));
            }
            void ShopPress(string tag){
                var control=ShopControl(tag);
                Check(control.IsEnabled,"enabled "+tag);
                control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,control));
            }
            var shop=JsonNode.Parse("""{"tokenBalance":20,"canSell":false,"notice":"","offers":[{"itemDefinitionId":"item.home.furniture.frostlight_gifts","displayName":"Wrapped Gifts","description":"Decorate your home.","currencyType":"Tokens","rarity":"common","unitPrice":10,"offerVersionToken":"winter:order:gifts:17:token","maximumPurchaseQuantity":1,"grantedQuantity":1},{"itemDefinitionId":"item.home.furniture.frostlight_tree","displayName":"Frostlight Tree","currencyType":"Tokens","unitPrice":40,"offerVersionToken":"winter:order:tree:17:token","maximumPurchaseQuantity":1}]}""")!;
            shop["npcDefinitionId"]=npc.Str("contentId");
            shop["characterGold"]=90;
            var goldPack=shop["offers"]![0]!.DeepClone();
            goldPack["displayName"]="Gold pack";goldPack["unitPrice"]=30;goldPack["currencyType"]="Gold";
            goldPack["grantedQuantity"]=2;goldPack["maximumPurchaseQuantity"]=6;
            goldPack["offerVersionToken"]="winter:order:pack:1:gold";
            shop["offers"]!.AsArray().Add(goldPack);
            var large=goldPack.DeepClone();
            large["displayName"]="Large gold order";large["unitPrice"]=100000;large["currencyType"]="gold";
            shop["offers"]!.AsArray().Add(large);
            runState["market"]!["catalogue"]=shop;
            ShopPress("npc.shop");await run.Pending;
            Check(posts.Last().Str("marketChoice")=="winter:shop","normal NPC service opens seasonal catalogue");
            Check(posts.Last().Bool("marketCurrencies"),"market requests row currency support");
            Capture("market");
            string Spoken(DependencyObject control)=>System.Windows.Automation.AutomationProperties.GetName(control);
            var prices=descendants(panelHosts["NPC"]).OfType<TextBlock>().ToList();
            Check(prices.Any(t=>Spoken(t)=="10 Tokens"&&t.Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Any(i=>Spoken(i.Child)=="Frostlight Tokens")),"token row uses snowflake");
            Check(prices.Any(t=>Spoken(t)==$"{100000:N0} gold"&&t.TextTrimming==TextTrimming.None&&
                t.Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Any(i=>i.Child is Image {Source:not null})),"six digit gold price with coin");
            ShopPress("npc.row.0.runtime.2");ShopPress("npc.max");
            Check(ShopControl("npc.confirm").IsEnabled&&descendants(panelHosts["NPC"]).OfType<TextBlock>().Any(t=>Spoken(t).Contains("90 Gold")),"gold packs use Gold wallet and quantity cap");
            Capture("market-gold");ShopPress("npc.back");
            ShopPress("npc.row.0.runtime.1");
            Check(!ShopControl("npc.confirm").IsEnabled,"unaffordable token order blocked");
            ShopPress("npc.back");
            ShopPress("npc.row.0.runtime.0");Capture("market-review");
            shop["tokenBalance"]=10;shop["notice"]="Enjoy your Wrapped Gifts!";
            ShopPress("npc.confirm");await run.Pending;
            Check(posts.Last().Str("marketChoice")=="winter:order:gifts:17:token"&&posts.Last().Str("action")=="talk","seasonal trade uses quoted order in current instance");
            Check(descendants(panelHosts["NPC"]).OfType<TextBlock>().Any(t=>Spoken(t).Contains("10 Frostlight Tokens")),"refreshed token balance");
            ClosePanel("NPC");runState.AsObject().Remove("market");
            var originalNpc=npc.Str("contentId");
            npc["name"]="Nell Snowcap";npc["contentId"]=DungeonRun.MarshalId;
            run.Map.Content[DungeonRun.MarshalId]=JsonNode.Parse("""{"role":"Snowball Marshal","description":"Nell runs the snowball fights at the Frostlight Snowgrounds.","greeting":"Mind your head! Last round, a snowball knocked the star clean off my hat. Fancy a game? I can show you the ropes.","enabled":true,"appearance":{"schemaVersion":2,"hairStyle":18,"beardStyle":-1,"eyesStyle":4,"browStyle":5,"mouthStyle":6,"eyewearStyle":-1,"topStyle":1000,"bottomStyle":1002,"glovesStyle":1000,"bootsStyle":1000,"helmetStyle":-1,"backStyle":-1,"gearRightStyle":-1,"gearLeftStyle":-1,"skinColor":"#E7AC82","hairColor":"#A73D26","beardColor":"#FFFBF4","browColor":"#702C20"},"shop":[],"quests":[],"entryDialogueId":"","dialogue":[],"id":"adventure.frostlight_bellrunner.nell","name":"Nell Snowcap"}""")!;
            runState["arenaAvailable"]=true;
            api=client;
            async Task MarshalChoice(int index){
                LayoutMerc();
                var choices=descendants(panelHosts["NPC"]).OfType<Button>().Where(b=>Equals(b.Tag,"npc.choice.0")).ToList();
                Check(choices.Count>index,"marshal choice "+index);
                choices[index].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,choices[index]));
                await run.Pending;
                Check(posts.Last().Str("action")=="talk"&&posts.Last().At("marketChoice")==null&&posts.Last().At("guideChoice")==null,
                    "marshal uses ordinary talk");
            }
            room.SelectDungeon!(npc);await run.Pending;
            Check(!RoomMenu(room).Any(row=>row.Item1=="Snowball Fight"),"no Dungeon shortcut");
            LayoutMerc();foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Capture("marshal");
            await MarshalChoice(0);Capture("snowball");
            await MarshalChoice(0);Capture("rules");
            await MarshalChoice(0);Capture("points");
            await MarshalChoice(0);Capture("modes");
            await MarshalChoice(1);
            runState["arenaAvailable"]=false;
            await MarshalChoice(1);
            Check(arena==null&&panels.ContainsKey("NPC"),"closure while speaking blocks matchmaking");
            Capture("closed-games");
            ClosePanel("NPC");runState["arenaAvailable"]=true;
            room.SelectDungeon!(npc);await run.Pending;
            await MarshalChoice(0);await MarshalChoice(1);
            Check(arena!=null&&!panels.ContainsKey("NPC"),"marshal opens queue");
            Capture("marshal-queue");arena!.Close();
            npc["contentId"]="fixture.ice";
            var marshalRecord=run.Map.Content[DungeonRun.MarshalId].DeepClone();
            marshalRecord["id"]="fixture.ice";run.Map.Content["fixture.ice"]=marshalRecord;
            runState["arenaCatalogue"]=true;
            runState["arenaService"]=new JsonObject{["id"]="ice",["npc"]="fixture.ice",["title"]="Ice Cup",["spawn"]=npc.Str("id")};
            room.SelectDungeon!(npc);await run.Pending;LayoutMerc();
            foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Capture("custom-marshal");
            Check(descendants(panelHosts["NPC"]).Any(t=>t is TextBlock text&&text.Text.Contains("Ice Cup")||t is Button b&&b.Content?.ToString()=="Ice Cup"),"configured arena name");
            await MarshalChoice(0);
            runState.AsObject().Remove("arenaService");
            await MarshalChoice(1);
            Check(arena==null&&panels.ContainsKey("NPC"),"removed arena service blocks joining");
            ClosePanel("NPC");
            runState["arenaService"]=new JsonObject{["id"]="ice",["npc"]="fixture.ice",["title"]="Ice Cup",["spawn"]=npc.Str("id")};
            runState["arenaTitle"]="Ice Cup";
            room.SelectDungeon!(npc);await run.Pending;await MarshalChoice(0);await MarshalChoice(1);
            Check(arena?.QueueId=="ice"&&arena.Spawn==npc.Str("id"),"routed to configured queue and placement");
            Capture("custom-queue");arena!.Close();
            foreach(var key in new[]{"arenaService","arenaTitle","arenaCatalogue"})runState.AsObject().Remove(key);
            session=finder=new(this,client,MyCharacterId,worldLifetime!.Token);
            npc["name"]="Santa";
            marshalRecord["role"]="Keeper of the Frostlight";
            marshalRecord["appearance"]=JsonNode.Parse("""{"schemaVersion":2,"hairStyle":2,"beardStyle":2,"eyesStyle":4,"browStyle":5,"mouthStyle":6,"eyewearStyle":-1,"topStyle":1000,"bottomStyle":1002,"glovesStyle":1000,"bootsStyle":1000,"helmetStyle":1000,"backStyle":-1,"gearRightStyle":-1,"gearLeftStyle":-1,"skinColor":"#F9C191","hairColor":"#FFF5E6","beardColor":"#FFFBF4","browColor":"#FFFBF4"}""");
            marshalRecord["greeting"]="Ho ho ho! I need your help in my workshop on Frostpeak. I can also make you one Frostlight Idol a day with light from the forest.";
            var serviceOffer=JsonNode.Parse("""{"npc":"fixture.ice","title":"Frozen Toy Factory","introduction":"The dawn bell never rang, but I can still hear the machines running high in the mountains. Follow the tiny tracks from the last mail post on Frostpeak. Take friends. It's a long way up.","roles":["damage","support"],"canQueue":true,"dungeons":[{"id":"factory","name":"Frozen Toy Factory","minimumRecommendedLevel":1,"maximumRecommendedLevel":50,"targetMinutes":30}]}""")!;
            serviceOffer["spawn"]=npc.Str("id");
            runState["finderService"]=serviceOffer;
            room.SelectDungeon!(npc);await run.Pending;LayoutMerc();
            foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Capture("guide");
            await MarshalChoice(0);LayoutMerc();Capture("guide-story");
            await MarshalChoice(0);
            Check(Find("random")==null&&Find("bossBoard")==null&&Find("type")==null&&Find("dungeon")!=null,"guide scoped dungeon");
            Capture("guide-board");
            await Press("roleAlt");await Press("queue");
            Check(posts.Last().Str("action")=="serviceQueue"&&posts.Last().Str("role")=="support"&&posts.Last().Str("dungeonId")=="factory","specific service queue");
            serviceOffer["reason"]="The dungeon is closed.";
            room.SelectDungeon!(npc);await run.Pending;await MarshalChoice(0);LayoutMerc();
            Check(!descendants(panelHosts["NPC"]).OfType<Button>().Any(b=>Equals(b.Tag,"npc.choice.0")),"closed service must not queue");
            ClosePanel("NPC");
            runState.AsObject().Remove("finderService");
            run.Map.Content.Remove("fixture.ice");api=oldApi;
            npc["name"]=previousName;npc["contentId"]=originalNpc;
            run.Map.Content.Remove(DungeonRun.MarshalId);runState.AsObject().Remove("arenaAvailable");
            runState["quest"]=JsonNode.Parse("""{"id":"hunt","name":"Find Bob","description":"Defeat Bob in the dungeon.","offerNpcId":"phil_hartman","required":1,"progress":0}""");
            room.SelectDungeon!(npc);await run.Pending;
            LayoutMerc();foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Capture("npc");
            ClosePanel("NPC");
            var invitation=JsonNode.Parse("""{"id":"bramble.frostlight.invitation","name":"A Call to Frostlight","offerNpcId":"phil_hartman","description":"Report to Santa. Reward 50 Frostlight tokens.","progress":1,"required":1,"accepted":true}""")!;
            runState["npcQuests"]=new JsonArray(invitation);
            room.SelectDungeon!(npc);await run.Pending;LayoutMerc();
            foreach(var face in avatars(panelHosts["NPC"]))await face.PrimeAsync();
            Check(room.DungeonQuestIndicator("phil_hartman")=="quest_complete","ready hand-in takes precedence over available daily");
            Capture("quest-combined");
            runState["selectedQuest"]=invitation.DeepClone();
            await RequestNpcAsync(null,null,false,invitation.Str("id"));await run.Pending;LayoutMerc();
            Check(posts.Last().Str("objectiveKey")==invitation.Str("id")&&npcObjective==invitation.Str("id"),"request selected world quest from adventure NPC");
            Capture("quest-handoff");
            runState["selectedQuest"]!["turnedIn"]=true;
            runState["selectedQuest"]!["receipt"]="Received 50 Frostlight tokens.";
            runState["npcQuests"]=new JsonArray();
            await RequestNpcAsync(null,"dungeon_turn_in_quest",false,invitation.Str("id"));await run.Pending;
            Check(posts.Last().Str("action")=="turnInQuest"&&posts.Last().Str("objectiveKey")==invitation.Str("id")&&room.DungeonQuestIndicator("phil_hartman")=="quest","explicit hand-in leaves daily available");
            runState.AsObject().Remove("selectedQuest");
            runState.AsObject().Remove("npcQuests");
            ClosePanel("NPC");room.SelectDungeon!(npc);await run.Pending;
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
            var savedQuest=runState["quest"]!.DeepClone();
            runState["quest"]=JsonNode.Parse("""{"id":"hunt","name":"Recover the records","description":"Help the archivist.","offerNpcId":"phil_hartman","required":7,"progress":3,"steps":[{"label":"Collect Journal","progress":1,"required":2},{"label":"Rescue Miner","progress":1,"required":1},{"label":"Open Cache","progress":1,"required":1},{"label":"Activate Lever","progress":0,"required":1},{"label":"Reach Camp","progress":0,"required":1},{"label":"Complete Archive","progress":0,"required":1}]}""");
            runState["dungeonQuests"]=JsonNode.Parse("""[{"id":"outside","name":"The Archive","tracked":true,"progress":0,"required":1,"steps":[{"label":"Complete Archive","progress":0,"required":1}]}]""");
            run.Command("state");await run.Pending;
            Check(run.Tracked(quests).Count()==2&&QuestSnapshot.Progress(run.Journal!).Contains("1/2  Collect Journal"),"party quest counters");
            Check(run.Project(new JsonObject{["objectiveDefinitionKey"]="outside"}).Str("progressText").Contains("Complete Archive"),"world quest projection");
            OpenPanel("Quests");LayoutMerc();questSelectedKey="hunt";questInstanceSelected=true;RenderQuestLog();
            DungeonCapture("tasks");ClosePanel("Quests");
            runState["quest"]=savedQuest;runState.AsObject().Remove("dungeonQuests");run.Command("state");await run.Pending;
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
            int fixedLevel=creature.Int("level");
            var wolf=creature.Str("id");
            void ProjectEnemy(int viewer,int locked){
                var snapshot=new JsonObject{["adventureTags"]=locked==0?new JsonObject():new JsonObject{[wolf]=locked}};
                if(viewer>0)snapshot["adventureLevels"]=new JsonObject{[wolf]=viewer};
                room.ApplyDungeon(snapshot);
            }
            ProjectEnemy(48,0);
            Check(creature.Int("level")==48&&!creature.Bool("adventureAssist"),"personal adventure projection");
            ProjectEnemy(0,2);
            Check(creature.Int("level")==2&&creature.Bool("adventureAssist"),"first player locks the fight");
            room.SelectDungeon!(creature);Capture("assist");await Press("positive");await run.Pending;
            Check(posts.Last().Str("action")=="assist"&&posts.Last().Str("targetId")==wolf,"assist an existing fight");
            ProjectEnemy(0,0);
            Check(creature.Int("level")==48&&!creature.Bool("adventureAssist"),"restore after combat");
            ProjectEnemy(fixedLevel,0);
            var waveActor=creature.DeepClone();
            waveActor["id"]="@event/custom";waveActor["contentId"]="@event/custom";
            waveActor["eventRecord"]=run.Map.Content[creature.Str("contentId")].DeepClone();
            waveActor["name"]="Sentinel";
            var zoneWave=new JsonObject{["label"]="Hollow clearing",["detail"]="Hollow clearing · Phase 2 · 1/3 groups",
                ["x"]=0,["y"]=0,["width"]=12,["height"]=12,["actors"]=new JsonArray(waveActor)};
            room.ApplyDungeon(new JsonObject{["zoneEvents"]=new JsonArray(zoneWave),["adventureTags"]=new JsonObject{["@event/custom"]=17}});
            Check(run.Map.Objects.Last()==waveActor&&waveActor.Int("level")==17&&waveActor.Bool("adventureAssist"),"catalogue wave encounter");
            room.InvalidateVisual();LayoutMerc();room.UpdateLayout();
            room.SelectDungeon!(waveActor);Capture("event-wave");await Press("positive");await run.Pending;
            Check(posts.Last().Str("action")=="assist"&&posts.Last().Str("targetId")=="@event/custom","zone wave assist");
            room.ApplyDungeon(new JsonObject{["zoneEvents"]=new JsonArray()});
            Check(!run.Map.Content.ContainsKey("@event/custom")&&!run.Map.Objects.Contains(waveActor),"remove retired wave");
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
            // Exercise public packages through the regular room lifecycle. The old isolated
            // story test never covered the projection that actually arrives from the API.
            using(var bundle=System.IO.Compression.ZipFile.OpenRead(System.IO.Path.Combine(AppContext.BaseDirectory,"workshop-public.zip"))){
                byte[] ReadPart(string name){
                    using var input=bundle.GetEntry(name)!.Open();
                    using var bytes=new System.IO.MemoryStream();
                    input.CopyTo(bytes);return bytes.ToArray();
                }
                string ReadText(string file)=>System.Text.Encoding.UTF8.GetString(ReadPart(file));
                foreach(int build in new[]{782,783,786}){
                    string wire=ReadText("Factory"+Math.Min(build,783)+".json");
                    var projected=JsonNode.Parse(wire)!;
                    Check(projected.At("dungeon").Rows("stories").Count()==(build==782?0:12),"server projection");
                    if(build==786){
                        projected["dungeon"]!["escort"]=JsonNode.Parse("""{"id":"guide_buttons","group":"Frozen Toy Factory","walkPath":[{"x":54,"y":158},{"x":54,"y":157},{"x":54,"y":156}],"walkTimes":[500,500,500]}""");
                        wire=projected.ToJsonString();
                    }
                    var files=new JsonObject();
                    foreach(var atlas in projected.Rows("assets")){
                        var key=atlas.Str("file");
                        files[key]=Convert.ToBase64String(ReadPart("assets/"+key));
                    }
                    var fingerprint=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(wire)));
                    var entry=JsonSerializer.SerializeToNode(new {
                        runId="workshop-"+build,positionXCm=10700,positionYCm=-32100,facingDegrees=90,movementSequence=1,
                        layoutSha256=fingerprint,package=new {dungeonJson=wire,linkedContentJson=ReadText("FactoryLinked.json"),assets=files},
                        open=Array.Empty<string>(),defeated=Array.Empty<string>(),exploration=new{here=new{x=53,y=160},markers=Array.Empty<string>()}
                    })!;
                    if(build==786)entry["npcClocks"]=JsonNode.Parse("""[{"id":"guide_buttons","paused":true,"elapsed":0,"stopAt":0}]""");
                    var visit=new DungeonRun(this,client,entry,MyCharacterId);
                    await EnterWorldAsync(true,dungeon:visit);movementTimer.Stop();
                    var mounted=visit.StoryPlayback!;
                    Check(mounted?.Showing==true&&mounted.Title=="The mountain road"&&visit.Map.Hash==fingerprint,"entry must mount conversation with the public package");
                    var actual=indoor!;
                    map!.ActiveCompanion=new PetVisual("existing","Pug","pet.pug",false,false);
                    await mounted!.Ready;
                    await actual.PrimeAsync();
                    await Task.Delay(500);
                    actual.InvalidateVisual();Capture("public-intro-"+build);
                    Check(mounted.Animated&&actual.GuideDrawn&&actual.DrawnPets>=2,"guide and active pet rendered together");
                    mounted.Screen!.Actions["ui.skip"]();
                    actual.InvalidateVisual();Capture("public-guide-"+build);
                    var taskTop=mounted.Screen!.Elements["guideTask"].Margin.Top;
                    Check(actual.ProjectPlayer(0).Y+60<taskTop,"guide must clear the adventurer");
                    var sceneForGuide=actual.Scene!;
                    var guideCamera=sceneForGuide.WorldCamera(actual.Local.DisplayLocation,actual.ActualWidth,actual.ActualHeight);
                    Check(actual.PetFeet.Count>=2&&actual.PetFeet.All(p=>sceneForGuide.ToDisplay(guideCamera.Screen(p)).Y<taskTop),
                        "both pet feet clear the guide and action bar");
                    Check(actual.StoryGuide?.Name=="Buttons"&&visit.Map.StoryGoal==new Point(46,154),"bear stays after reading");
                    mounted.Screen!.Actions["ui.frame"]();
                    Check(mounted.Showing,"live guide replay");
                    if(build==786){
                        Check(actual.PetFeet.Count(p=>p==new Point(10900,-31700))==1&&actual.DrawnPets==2,"one routed guide plus active pet");
                        mounted.Screen!.Actions["ui.skip"]();
                        var stopState=JsonNode.Parse("""{"npcClocks":[{"id":"guide_buttons","elapsed":1000,"stopAt":1000,"paused":true,"point":2,"escortLine":"Hear that tick? The winders used to put a heartbeat in every toy."}]}""")!;
                        mounted.Update(stopState);
                        Check(mounted.Showing&&mounted.Screen!.Values["ui.speaker"]=="Buttons"&&mounted.Screen.Values["ui.speech"].StartsWith("Hear that"),"arrival dialogue");
                        await Task.Delay(460);actual.InvalidateVisual();Capture("escort-stop");
                        Check(actual.PetFeet.Contains(new Point(10900,-31300))&&actual.StoryEscort?.Moving(Environment.TickCount64)==false,"stop at route destination");
                        mounted.Screen!.Actions["ui.next"]();mounted.Update(stopState);
                        Check(!mounted.Showing,"no duplicate stop line");
                        mounted.Screen!.Actions["ui.frame"]();
                        Check(mounted.Showing&&mounted.Screen.Values["ui.speech"].StartsWith("Hear that"),"replay stop without retrigger");
                        Check(mounted.Screen.Values["ui.next"]=="Onward (5s)","escort countdown");
                        mounted.Elapse(5000);mounted.Update(stopState);
                        Check(!mounted.Showing,"escort onward automatically returns to map once");
                    }
                    await EnterWorldAsync(true);movementTimer.Stop();
                    Check(indoor==null&&run==null,"guide leaves with run");
                }
            }
        }finally{
            late.TrySetResult(true);api=oldApi;assistantAccess=access;assistantSession=oldSession;CloseTradePrompt();session.ClearQueue();finder=null;
        }
    }
}
