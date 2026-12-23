using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    internal async Task<bool> PrimeTestActorsAsync(){
        foreach(var actor in snapshot.Rows("participants").Where(p=>!UsesHumanoid(p)))
            if(!await sprites.PrimeIdleAsync(actor.Str("visualAssetKey")))return false;
        foreach(var sprite in actors.OfType<CreatureBattleSprite>())sprite.InvalidateVisual();
        return true;
    }
}

public sealed partial class MainWindow
{
    // Retain the offline package, combat and recovery scenarios without a live menu route.
    string dungeonStaffSession="";
    bool CanEnterDungeonFixture=>!InProcedural&&indoor==null&&run==null&&dungeonStaffSession!=""&&api?.SessionId==dungeonStaffSession&&
        preview&&api.IsOfflineFixture;
    async Task EnterDungeonFixtureAsync(){
        if(DungeonEntryBlock is {} reason){ShowInteractionNotice(reason);return;}
        if(!CanEnterDungeonFixture||api==null||worldLifetime==null){
            ShowInteractionNotice("Enter the Test Dungeon from the overworld with a verified staff session.");return;
        }
        var client=api;var token=worldLifetime.Token;var session=client.SessionId;var owner=MyCharacterId;
        bool SamePlayer()=>client==api&&session==client.SessionId&&owner==MyCharacterId;
        bool switching=false;
        changingRoom=true;held.Clear();
        try{
            ShowInteractionNotice("Checking Test Dungeon access…");
            var account=await client.GetAsync("/api/auth/me",token);
            if(token.IsCancellationRequested||!SamePlayer())return;
            if(!AssistantAccess.VerifiedStaff(account,session)||!account.Str("selectedCharacterId").Equals(owner,StringComparison.OrdinalIgnoreCase)){
                dungeonStaffSession="";
                ShowInteractionNotice("Verify your staff session and selected character before entering the Test Dungeon.");
                return;
            }
            ShowInteractionNotice("Requesting the Test Dungeon…");
            if(voice!=null)await LeaveVoice();
            token.ThrowIfCancellationRequested();
            var data=await client.PostAsync(DungeonRun.TestPath,new{action="enter",downloadTestDungeon=true,layoutSha256=DungeonMap.BundledHash()},token);
            if(string.IsNullOrWhiteSpace(data.Str("runId")))throw new InvalidOperationException(data.Str("message","The server did not return a Test Dungeon run."));
            ShowInteractionNotice("Loading the Test Dungeon…");
            var dungeon=await Task.Run(()=>new DungeonRun(this,client,data,owner,true),token);
            if(token.IsCancellationRequested||!SamePlayer())return;
            if(!CanEnterDungeonFixture){ShowInteractionNotice("Test Dungeon access changed. Reopen the System menu.");return;}
            // BuildWorld starts a fresh roster read. Carry only this character's confirmed party
            // across the old world's cancellation, without a second blocking request here.
            var party=partyState!=null&&CanApplyParty(partyState,owner)?partyState:null;
            switching=true;
            await EnterWorldAsync(preview,dungeon:dungeon,initialParty:party);
        }catch(Exception ex){
            // EnterWorldAsync cancels the old lifetime as part of a normal handoff.
            if((switching||!token.IsCancellationRequested)&&SamePlayer())
                ShowInteractionNotice("Test Dungeon entry failed. "+(ex is OperationCanceledException?"The request timed out. Please retry.":ex.Message));
        }finally{if(!token.IsCancellationRequested)changingRoom=false;}
    }
    async Task CheckTestDungeon(Action<string,int,int> render,Func<DependencyObject,IEnumerable<AnimatedAvatar>> avatars,
        Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Test Dungeon / "+why);}
        Check(preview,"fixtures only");
        void Capture(string name)=>render("smoke-test-run-"+name+".png",1440,900);
        void CheckDestination(string caption){
            var children=descendants(ButtonFor(hudBar!,"hud.location")).OfType<FrameworkElement>().ToArray();
            Check(children.OfType<TextBlock>().Any(t=>t.Text==caption),"expected "+caption+" on HUD");
            Check(children.OfType<Image>().Any(image=>image.Source!=null),"missing map pin for "+caption);
        }
        Button ButtonFor(DependencyObject parent,string tag){
            LayoutMerc();
            return MercButtons(parent).Single(b=>Equals(b.Tag,tag));
        }
        void Click(DependencyObject parent,string tag)=>ButtonFor(parent,tag).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var original=api;var saved=dungeonStaffSession;var savedAccess=assistantAccess;var savedSession=assistantSession;
        var account=JsonNode.Parse("""{"currentSessionId":"fixture","isPrivileged":true,"roles":["Player","Owner"],"authenticatorEnabled":true,"currentSessionMfaSatisfied":true}""")!;
        account["selectedCharacterId"]=MyCharacterId;
        Check(AssistantAccess.VerifiedStaff(account,"fixture")&&!AssistantAccess.VerifiedStaff(account,"other"),"session binding");
        var other=account.DeepClone();other["roles"]=new JsonArray("Player");
        Check(!AssistantAccess.VerifiedStaff(other,"fixture"),"role required");
        other["roles"]=new JsonArray("staff_0123456789abcdef0123456789abcdef");
        Check(AssistantAccess.VerifiedStaff(other,"fixture"),"custom staff role");
        other["authenticatorEnabled"]=false;
        Check(!AssistantAccess.VerifiedStaff(other,"fixture"),"authenticator required");
        var ally=new JsonObject{["memberKind"]="party_assistant",["displayName"]="[ai] Sage",["characterId"]="sage",
            ["assistantSummonerCharacterId"]=MyCharacterId,["assistantRoleKey"]="healer",["assistantFormationIndex"]=1,
            ["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone()};
        var remote=ally.DeepClone();remote["characterId"]="other";remote["assistantSummonerCharacterId"]="River";
        var self=new JsonObject{["memberKind"]="character",["characterId"]=MyCharacterId};
        var party=new JsonObject{["serverTimeUtc"]="2026-01-01T00:00:02Z",["party"]=new JsonObject{["partyId"]="staff-party",["revision"]=2,["leaderCharacterId"]=MyCharacterId,
            ["members"]=new JsonArray(self,ally,remote)}};
        var earlier=party.DeepClone();earlier["party"]!["revision"]=1;
        earlier["party"]!["members"]=new JsonArray(self.DeepClone(),remote.DeepClone());
        int summons=0,partyReads=0;
        bool delayRoster=false,denyEntry=false;
        var delayed=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var state=JsonNode.Parse("""{"runId":"staff-run","positionXCm":10300,"positionYCm":-7500,"movementSequence":1,"facingDegrees":90,"open":[],"defeated":[],"quest":{"id":"kill_bob","offerNpcId":"phil_hartman","name":"Kill Bob","description":"Defeat Bob.","required":1,"progress":0}}""")!;
        var fight=DemoData.CombatHunterSession;
        var player=fight.Rows("participants").First();player["characterId"]=MyCharacterId;player["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone();
        var enemy=fight.Rows("participants").First(p=>p.Str("team")=="enemies");
        var oldLayout=ClientData.Text("test_dungeon/dungeon.json").Replace("\r\n","\n");
        var oldSheets=new JsonObject();
        foreach(var path in MediaArchive.Keys.Where(key=>key.StartsWith("test_dungeon/assets/")))
            oldSheets[System.IO.Path.GetFileName(path)]=Convert.ToBase64String(MediaArchive.Read(path));
        state["package"]=new JsonObject{["dungeonJson"]=oldLayout,["linkedContentJson"]=ClientData.Text("test_dungeon/linked-content.json"),["assets"]=oldSheets};
        state["layoutSha256"]=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(oldLayout.Replace("\n","\r\n"))));
        var calls=new List<JsonNode>();var mutations=new List<(string Path,JsonNode Body)>();
        bool rejectRelease=false;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            var path=request.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"fixture"}""");
            var body=request.Method==HttpMethod.Post?JsonNode.Parse(await request.Content!.ReadAsStringAsync())!:null;
            if(path=="/admin/testing/party-assistants/summon"){
                Check(body.Str("roleKey")=="healer"&&Guid.TryParse(body.Str("clientActionId"),out _),"summon request");
                summons++;
                var snapshot=earlier.DeepClone();
                snapshot["message"]="Authoritative selected-character party state. Party chat is text-only.";
                return SelfTest.Json(new JsonObject{["result"]="party_assistant_summoned",["snapshot"]=snapshot}.ToJsonString());
            }
            if(path=="/api/game/party"){
                partyReads++;
                if(delayRoster)await delayed.Task;
            }
            if(path==DungeonRun.TestPath){
                if(denyEntry){
                    var denied=SelfTest.Json("""{"error":"test_denied","message":"Dungeon testing permission required."}""");
                    denied.StatusCode=System.Net.HttpStatusCode.Forbidden;
                    return denied;
                }
                calls.Add(body!);
                if(body!.Str("action")=="release"){
                    var parts=body.Str("targetId").Split('|');
                    Check(state.At("release").Bool("canManage")&&parts[0]=="d206ef38"&&parts[1]==state.At("release").Str("stage"),"permission and release identity");
                    state["release"]!["stage"]=parts[2];
                }
                var response=state.DeepClone().AsObject();
                if(body!.Str("action")!="enter")response.Remove("package");
                return SelfTest.Json(response.ToJsonString());
            }
            if(body!=null&&(path.EndsWith("/retreat")||path.EndsWith("/release"))){
                mutations.Add((path,body!));
                var reply=SelfTest.Json(new JsonObject{["accepted"]=!rejectRelease,["session"]=fight.DeepClone(),
                    ["message"]=rejectRelease?"Not available yet.":"Accepted"}.ToJsonString());
                if(rejectRelease)reply.StatusCode=System.Net.HttpStatusCode.Conflict;
                return reply;
            }
            var result=path switch{
                "/api/auth/me"=>account,
                "/api/game/party"=>party,
                "/api/game/combat/definitions"=>DemoData.CombatHunterDefinitions,
                "/api/game/combat/loadout"=>new JsonObject{["loadout"]=player.At("loadout")!.DeepClone()},
                "/api/game/abilities/active"=>DemoData.HunterAbilities,
                _ when path==CombatApi.Path(fight.Str("combatSessionId"))=>fight,
                _=>throw new InvalidOperationException(path)
            };
            return SelfTest.Json(result.ToJsonString());
        }},"offline-dungeon");
        async Task Enter(){
            await EnterDungeonFixtureAsync();movementTimer.Stop();
        }
        try{
            api=client;await client.LoginAsync("fixture@example.invalid","fixture");
            dungeonStaffSession="";ActivateHudButton("system");LayoutMerc();
            Check(!MercButtons(hudMenu!).Any(b=>Equals(b.Tag,"Enter Test Dungeon")),"hidden from ordinary player");CloseHudMenu();
            dungeonStaffSession=client.SessionId;account["currentSessionMfaSatisfied"]=false;
            await Enter();
            Check(run==null&&calls.Count==0&&dungeonStaffSession=="","revoked access on recheck");
            account["currentSessionMfaSatisfied"]=true;dungeonStaffSession=client.SessionId;
            npcBusy=true;
            try{await Enter();Check(calls.Count==0&&interactionNotice?.Contains("Finish the current action")==true,"busy entry explains block");}
            finally{npcBusy=false;}
            denyEntry=true;await Enter();denyEntry=false;
            Check(run==null&&!changingRoom&&mapStatus!.Text.Contains("Dungeon testing permission required"),"server rejection visible and entry unlocked");
            assistantSession=client.SessionId;assistantAccess=new(true,true);
            partyState=new JsonObject{["party"]=null};RenderPartyHud();
            await map!.PrimeTerrainAsync(1440,900);
            await AssistantRequest("healer");
            CloseTradePrompt();LayoutMerc();
            Check(summons==1&&partyReads==1&&interactionNotice?.Contains("joined")==true,"confirm summon once · "+interactionNotice);
            Check(!CanApplyParty(earlier,MyCharacterId)&&!CanApplyParty(party,"someone-else"),"ignore older and unrelated party");
            var solo=new JsonObject{["party"]=null,["serverTimeUtc"]="2026-01-01T00:00:01Z"};
            Check(!CanApplyParty(solo,MyCharacterId),"late solo response cannot remove the new party");
            solo["serverTimeUtc"]="2026-01-01T00:00:03Z";
            Check(CanApplyParty(solo,MyCharacterId),"a newer disband is authoritative");
            var frame=hudElements.Single(p=>p.Value=="hud_party").Key;
            foreach(var portrait in avatars(partyHud!))await portrait.PrimeAsync();
            Capture("summon");
            // The fixture renders an off-screen tree. Inspect the arranged card and its bounds in the HUD.
            var card=partyHud!.Children.OfType<Canvas>().Single(p=>p.Tag is PartyCardState saved&&saved.Id=="sage");
            var box=card.TransformToAncestor(hud!).TransformBounds(new Rect(card.RenderSize));
            Check(frame.Visibility==Visibility.Visible&&card.Visibility==Visibility.Visible&&partyHud.Children.Count==2&&
                box.Width>0&&box.Height>0&&new Rect(hud!.RenderSize).Contains(box)&&avatars(card).Single().HasFrame,
                $"party cards visible after summon · {box} · {frame.Visibility}");

            interactionNotice=null;RefreshStatus();delayRoster=true;
            var stale=RefreshRosterAsync(worldGeneration,socialRevision,true,worldLifetime!.Token);
            Check(!stale.IsCompleted&&partyReads==2,"prior world roster request outstanding");
            ActivateHudButton("system");Capture("system");
            CheckDestination("Location");
            Check(MercButtons(hudMenu!).Select(b=>b.Tag?.ToString()).SequenceEqual(["Home","Settings"]),
                "verified staff System menu has no direct test entry");
            CloseHudMenu();
            try{await EnterDungeonFixtureAsync().WaitAsync(TimeSpan.FromSeconds(8));}
            finally{delayRoster=false;delayed.TrySetResult(true);}
            try{await stale;}catch(OperationCanceledException){} // Expected on world transfer.
            Check(partyReads==2,"no blocking party read during transfer");
            movementTimer.Stop();
            Check(run!=null&&indoor!=null&&world==null&&homeHub==null&&!CanEnterDungeonFixture,"staff entry "+interactionNotice);
            var current=run!;var room=indoor!;var mapData=current.Map;
            Check(calls.Count==1&&calls[0].Str("action")=="enter"&&calls[0].At("runId")==null&&calls[0].Str("layoutSha256")==DungeonMap.BundledHash()&&state.Str("layoutSha256")==mapData.Hash,"bundled SHA and no finder run id");
            Check(mapData.Name=="Test Dungeon"&&room.OnFloor("sage")&&!room.OnFloor("other"),"own assistants only");
            await room.PrimeAsync();room.InvalidateVisual();Capture("arrival");
            CheckDestination("Dungeon");
            Check(room.DungeonQuestIndicator("phil_hartman")=="quest","initial quest marker");
            await CheckRoomFormation(room,"test-run-party",render);
            // Formation restores a different party. Await its own cards and followers before capture.
            foreach(var portrait in avatars(partyHud!))await portrait.PrimeAsync();
            await room.PrimeAsync();
            Check(avatars(partyHud!).Count()==2&&avatars(partyHud!).All(a=>a.HasFrame),"restored test party has both portraits");
            current.RefreshGroup();current.Tick(default);Check(calls.Count==1,"no finder observe");
            var exit=mapData.Objects.Single(n=>n.Str("name")=="Exit Gate");
            var exitCell=exit.At("cell");
            int ex=exitCell.Int("x"),ey=exitCell.Int("y");
            Check(mapData.StoneFit(ex,ey,0)==(2,1)&&mapData.StoneFit(ex,ey,3)==(-1,0)&&
                mapData.StoneFit(ex,ey,0,false)==(-1,0),"threshold art fits south frame for presets only");
            var beforeSurvey=mapData.Survey;
            var leaf=exit.DeepClone().AsObject();
            leaf["amount"]=0;leaf["style"]="Wooden";
            var sample=new JsonObject{["fog"]=false,["markers"]=new JsonArray(leaf)};
            mapData.ApplySurvey(sample,_=>{});room.InvalidateVisual();Capture("south-door");
            leaf["amount"]=1;leaf["opening"]=true;mapData.ApplySurvey(sample,_=>{});room.InvalidateVisual();Capture("south-open");
            mapData.ApplySurvey(beforeSurvey,_=>{});room.InvalidateVisual();
            var gate=mapData.Objects.Single(n=>n.Str("name")=="Gate");
            var boss=mapData.Objects.Single(n=>n.Str("name")=="Bob");
            Check(boss.Int("startsAs")==2 && boss.Int("level")==16,"packed boss hostility and level retained");
            enemy["displayName"]=boss.Str("name");
            enemy["effectiveLevel"]=boss.Int("level");
            enemy["visualAssetKey"]=mapData.Content[boss.Str("contentId")].Str("visualAssetKey");
            var npc=mapData.Objects.Single(n=>n.Str("name")=="Phil Hartman");
            Check(!mapData.Allowed(mapData.Anchor(gate)),"closed gate collision");
            room.SelectDungeon!(npc);await current.Pending;Check(calls.Last().Str("action")=="talk","staff NPC");
            ClosePanel("NPC");current.Tick(default);await current.Pending;
            Check(calls.Last().Str("action")=="state","dialogue resynchronizes");
            async Task Engage(string id){
                fight["combatSessionId"]=id;fight["status"]="active";fight["stateVersion"]=1;
                player["state"]="ready";player["currentHealth"]=1400;fight.AsObject().Remove("defeatRelease");
                state["combat"]=new JsonObject{["combatSessionId"]=id,["encounterId"]=fight.Str("encounterId"),["spawnId"]=boss.Str("id")};
                room.SelectDungeon!(boss);Click(tradePrompt!,"ui.positive");await current.Pending;
                combatTimer?.Stop();state.AsObject().Remove("combat");
                Check(combatView!=null&&calls.Last().Str("action")=="engage"&&calls.Last().Str("targetId")==boss.Str("id"),"engage "+id);
                LayoutMerc();
                foreach(var avatar in avatars(combatView!))await avatar.PrimeAsync();
                Check(await combatView!.PrimeTestActorsAsync(),"combat art ready for "+id);
                Check(avatars(combatView!).Any(a=>a.HasFrame),"combat avatar ready for "+id);
            }
            void Update(int version){fight["stateVersion"]=version;AcceptCombat(fight.DeepClone());}
            await Engage("first-fight");
            Click(combatView!,"action.7");Capture("retreat");Click(combatView!,"ui.negative");
            Check(mutations.Count==0&&!combatView!.PromptOpen,"Stay");
            Click(combatView!,"action.7");Click(combatView!,"ui.positive");await retreatRequest;
            Check(mutations.Single().Path==CombatApi.Path("first-fight")+"/retreat"&&mutations[0].Body.Long("knownStateVersion")==1&&combatView!=null,"wait for authoritative retreat");
            player["state"]="downed";player["currentHealth"]=0;Update(2);
            await FinishCombatAsync();
            Check(combatView!=null&&!combatView.TryUseHotkey(1)&&mutations.Count==1,"individual down cannot release or act");
            Capture("downed");
            player["state"]="ready";player["currentHealth"]=350;Update(3);
            Check(CombatTiming.CanAct(combatSnapshot!,CombatApi.Player(combatSnapshot,MyCharacterId),combatClock.Now),"revival resumes combat");
            state["open"]=new JsonArray(gate.Str("id"));state["positionXCm"]=11100;state["positionYCm"]=-6500;state["movementSequence"]=2;
            player["state"]="retreated";Update(4);await current.Pending;
            Check(combatView==null&&room.Local.Location==new Point(11100,-6500)&&mapData.Allowed(mapData.Anchor(gate)),"retreat into updated run");
            partyState=JsonNode.Parse("""{"party":{"members":[{"memberKind":"character","characterId":"River","displayName":"River"}]}}""");
            RenderPartyHud();Check(!room.OnFloor("sage")&&PartyHudMembers.Single().Str("characterId")=="River","human replaces AI");
            await Engage("wipe");
            var clock=combatClock.Now;
            player["state"]="incapacitated";player["currentHealth"]=0;
            fight["defeatRelease"]=new JsonObject{["isPending"]=true,["releaseAvailableAt"]=clock.AddSeconds(5).ToString("O"),["autoReleaseAt"]=clock.AddSeconds(30).ToString("O")};
            Update(2);await FinishCombatAsync();
            Button Release()=>MercButtons(combatView!).Single(b=>Equals(b.Content,"RELEASE TO THE VEIL"));
            Capture("wipe");Check(!Release().IsEnabled&&mutations.Count==1,$"early release blocked, enabled={Release().IsEnabled}, mutations={mutations.Count}, available={combatSnapshot.At("defeatRelease").Str("releaseAvailableAt")}, now={combatClock.Now:O}");
            fight["defeatRelease"]!["releaseAvailableAt"]=clock.AddSeconds(-1).ToString("O");Update(3);LayoutMerc();
            Check(Release().IsEnabled,"release becomes available");Capture("release");
            rejectRelease=true;await FinishCombatAsync();
            Check(combatView!=null&&Release().IsEnabled&&mutations.Last().Path==CombatApi.Path("wipe")+"/release","409 keeps run and retry");
            rejectRelease=false;fight["status"]="defeat";fight["stateVersion"]=4;
            await FinishCombatAsync();Capture("defeat");
            Check(combatSnapshot.Str("status")=="defeat"&&mutations.Count==3&&mutations[2].Body.Long("knownStateVersion")==3&&
                mutations.Select(x=>x.Body.Str("clientActionId")).Distinct().Count()==3,"release receipt");
            state["positionXCm"]=10300;state["positionYCm"]=-7500;state["movementSequence"]=3;
            partyState=party;RenderPartyHud();
            await FinishCombatAsync();await current.Pending;
            Check(room.OnFloor("sage")&&room.Local.Location==new Point(10300,-7500)&&mapData.Allowed(mapData.Anchor(gate))&&
                !mapData.Defeated.Contains(boss.Str("id")),"restored hire, location, gate and living boss");
            await Engage("automatic");
            fight["defeatRelease"]=new JsonObject{["isPending"]=true,["autoReleaseAt"]=clock.AddSeconds(-1).ToString("O")};
            player["state"]="downed";player["currentHealth"]=0;Update(2);CombatTick();
            Check(combatView!=null&&mutations.Count==3,"no client-side automatic release");
            fight["status"]="defeat";Update(3);await FinishCombatAsync();await current.Pending;
            Click(hudBar!,"hud.location");Capture("leave");Click(hudMenu!,"Leave Dungeon");await current.Pending;
            CheckDestination("Location");
            Check(run==null&&indoor==null&&calls.Last().Str("action")=="leave"&&calls.Skip(1).All(b=>b.Str("runId")=="staff-run"&&
                b.Str("layoutSha256")==mapData.Hash&&b.At("observe")==null),"staff route and hash throughout");
            await client.LoginAsync("fixture@example.invalid","fixture");state["runId"]="second-run";state["open"]=new JsonArray();
            await Enter();
            Check(run!=null&&run!=current&&indoor!.Local.Id=="second-run"&&!run.Map.Allowed(run.Map.Anchor(gate)),"re-entry honors reset gate and new run");
            var next=run!;next.Command("leave");await next.Pending;

            // Exercise the package path even when the private editor export is unavailable.
            var fixture=Environment.GetEnvironmentVariable("IRLMMO_TEST_DUNGEON");
            if(!string.IsNullOrEmpty(fixture)){
                var revision=JsonNode.Parse(System.IO.File.ReadAllText(fixture))!;
                foreach(var field in new[]{"package","layoutSha256","exploration"})state[field]=revision.At(field)!.DeepClone();
            }else{
                var assets=new JsonObject();
                foreach(var path in MediaArchive.Keys.Where(key=>key.StartsWith("test_dungeon/assets/")))
                    assets[System.IO.Path.GetFileName(path)]=Convert.ToBase64String(MediaArchive.Read(path));
                var document=JsonNode.Parse(ClientData.Text("test_dungeon/dungeon.json"))!;
                var sheet=document.Rows("assets").First().DeepClone();
                sheet["id"]="marker-only";
                document.At("assets")!.AsArray().Add(sheet);
                var layout=document.ToJsonString();
                state["package"]=new JsonObject{["dungeonJson"]=layout,["linkedContentJson"]=ClientData.Text("test_dungeon/linked-content.json"),["assets"]=assets};
                state["layoutSha256"]=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(layout.Replace("\n","\r\n"))));
                var marker=JsonNode.Parse("""{"id":"first-crop","cell":{"x":55,"y":36},"kind":11,"assetId":"marker-only","spriteIndex":0}""");
                state["exploration"]=new JsonObject{["fog"]=false,["markers"]=new JsonArray(marker)};
            }
            state["runId"]="revision";
            state["release"]=new JsonObject{["stage"]="Test",["revision"]="d206ef38",["canManage"]=false};
            await client.LoginAsync("fixture@example.invalid","fixture");await Enter();
            Check(run!=null&&calls.Last().Bool("downloadTestDungeon")&&run.Map.Hash!=mapData.Hash&&
                run.Map.Hash==state.Str("layoutSha256"),"staff revision "+interactionNotice);
            var revised=run!;
            await indoor!.PrimeAsync();indoor.InvalidateVisual();
            if(!string.IsNullOrEmpty(fixture))Check(revised.Map.Survey.Bool("fog")&&revised.Map.Survey.Rows("markers").Any(),"revision fog and markers");
            revised.RefreshGroup();revised.Tick(default);await revised.Pending;
            Check(calls.Last().Bool("observe")&&calls.Last().Str("runId")=="revision"&&calls.Last().Str("layoutSha256")==revised.Map.Hash,"observe revision");
            Capture("revision");
            Check(revised.ReleasePanel!=null&&!MercButtons(revised.ReleasePanel).Any(),"tester sees read-only status");
            state["release"]!["canManage"]=true;
            revised.Command("state");await revised.Pending;
            Capture("manager");
            Click(revised.ReleasePanel!,"ui.stage");await revised.Pending;
            Check(calls.Last().Str("targetId")=="d206ef38|Test|Pre-Release","pre-release");
            Capture("prerelease");
            int before=calls.Count;
            Click(revised.ReleasePanel!,"ui.publish");Capture("confirm");
            Click(revised.ReleasePanel!,"ui.stage");Check(before==calls.Count,"cancel publish");
            Click(revised.ReleasePanel!,"ui.stage");await revised.Pending;
            Check(calls.Last().Str("targetId")=="d206ef38|Pre-Release|Test","return to test");
            Click(revised.ReleasePanel!,"ui.publish");Click(revised.ReleasePanel!,"ui.publish");await revised.Pending;
            Check(calls.Last().Str("targetId")=="d206ef38|Test|Published"&&revised.ReleasePanel==null,"publication removes panel");
            Capture("published");
            revised.Command("leave");await revised.Pending;
            Check(run==null&&calls.Last().Str("action")=="leave","leave revision");
        }finally{api=original;dungeonStaffSession=saved;assistantAccess=savedAccess;assistantSession=savedSession;}
    }
}
