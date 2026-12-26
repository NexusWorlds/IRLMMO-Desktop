using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckBosses(Action<string,int,int> render){
        static void Check(bool ok,string message){
            if(!ok)throw new InvalidOperationException("World Boss / "+message);
        }
        Check(preview,"offline only");
        var oldApi=api;var oldFinder=finder;
        var oldTools=(assistantSession,assistantAccess);
        var staffAccount=JsonNode.Parse("""{"currentSessionId":"demo","authenticatorEnabled":true,"currentSessionMfaSatisfied":true,"isPrivileged":true,"roles":["Administrator"],"gameAccess":{"canSummonPartyAssistants":true,"canDismissPartyAssistants":true,"canManageWorldBuffs":true}}""")!;
        staffAccount["selectedCharacterId"]=MyCharacterId;
        var origin=movement!.Position;
        var now=DateTimeOffset.UtcNow;
        var site=origin.Offset(180,180);
        const string path="/api/game/world-bosses",id="angel-test",raid="8aefed61-57aa-4dea-a0de-66663a7ab818";
        var boss=new {key="angel",name="Angel",visualAssetKey="enemy.boss.angel"};
        var location=new {latitude=site.Latitude,longitude=site.Longitude};
        var evt=new {id,boss,closesAt=now.AddMinutes(5),endsAt=now.AddHours(1)};
        var publicSite=origin.Offset(17,-30);
        object? publicMarker=null;
        var battle=DemoData.CombatHunterSession;
        var hero=battle.Rows("participants").First();
        hero["characterId"]=MyCharacterId;hero["raidGroupId"]="blue";
        hero["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone();
        battle["combatSessionId"]=raid;battle["raidEnrageAt"]=now.AddMinutes(7);
        var enemy=battle.Rows("participants").Last();
        enemy["displayName"]=boss.name;enemy["visualAssetKey"]=boss.visualAssetKey;enemy["effectiveLevel"]=50;
        enemy["creatureRank"]="world_boss";
        battle["battlefield"]=JsonNode.Parse("""
            {"layoutKey":"enemy_three_fixed","slots":[{"team":"enemies","order":1},{"team":"enemies","order":2,"participantId":"bird"},{"team":"enemies","order":3}]}
            """);
        enemy["currentHealth"]=14550;enemy["maximumHealth"]=30000;
        var empty=new JsonObject();
        JsonNode? ritual=null,test=null,position=null;
        object? fight=null;
        bool active=false,staff=true,gone=false,wrong=false,failLeave=false;
        int atSite=10,starts=0,leaves=0,inventoryReads=0;
        int rituals=0;
        string outcome="success";
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var winter=new{id="frostlight-test",boss=new{key="kragthorn",name="Kragthorn, the Bellbreaker"},closesAt=now.AddMinutes(5)};
        bool summoned=false;
        string state="outside";
        var previousSky=WorldSky.Current;
        int transitions=0;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            string url=request.RequestUri!.AbsolutePath;
            if(url=="/api/auth/me")return SelfTest.Json(staffAccount.ToJsonString());
            if(url=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}""");
            var body=request.Content==null?null:JsonNode.Parse(await request.Content.ReadAsStringAsync());
            if(url=="/api/game/staff/sky"){
                Check(request.Method==HttpMethod.Post&&body.Long("expectedStart")==0&&body.Bool("toNight"),"sky command follows displayed phase");
                transitions++;
                return SelfTest.Json("""{"changed":true,"startedMs":2521000,"serverMs":2521000,"from":0,"night":true}""");
            }
            object reply=empty;
            switch(url){
                case path+"/ritual-summon":
                    Check(request.Method==HttpMethod.Post,"ritual verb");
                    rituals++;ritual=body;
                    if(outcome=="reject"){
                        var blocked=SelfTest.Json("""{"error":"ritual_site_blocked","message":"Move farther away from the village."}""");
                        blocked.StatusCode=System.Net.HttpStatusCode.Conflict;
                        return blocked;
                    }
                    if(outcome=="lost")throw new HttpRequestException("Connection lost.");
                    if(outcome=="wait"){await release.Task;summoned=true;}
                    reply=new{activeEvent=summoned?(object)winter:evt};break;
                case BagApi:inventoryReads++;reply=DemoData.For("Inventory");break;
                case path+"/testing":
                    if(request.Method==HttpMethod.Get)reply=new{bosses=new[]{new{key="cinderback",name="Cinderback",visualAssetKey="enemy.turtle.volcano"},boss}};
                    else{test=body;active=true;}
                    break;
                case path+"/current":reply=new{serverTimeUtc=now,activeEvent=summoned?(object)winter:active?evt:null,canJoin=true,canStartNow=staff,state,atSite};break;
                case path+"/map":reply=new{serverTimeUtc=now,marker=publicMarker};break;
                case path+"/"+id:reply=new{lobby=new{site=location,isSummoner=false}};break;
                case path+"/"+id+"/start-now":starts++;break;
                case path+"/"+id+"/stage":
                    if(request.Method==HttpMethod.Delete){
                        if(failLeave)throw new InvalidOperationException("Lost leave response.");
                        leaves++;break;
                    }
                    if(gone){var missing=SelfTest.Json("{}");missing.StatusCode=System.Net.HttpStatusCode.NotFound;return missing;}
                    position=body.At("position")??JsonNode.Parse("""{"east":-9,"north":-8}""");
                    reply=new{activeEvent=evt,serverTimeUtc=fight==null?now:now.AddMinutes(6),site=location,radiusMeters=24,
                        position,inFinder=2,atSite,fight};
                    break;
                case "/api/game/combat/sessions/"+raid:reply=wrong?new{combatSessionId="other"}:battle;break;
                case "/api/game/combat/definitions":reply=DemoData.CombatHunterDefinitions;break;
                case "/api/game/combat/loadout":reply=new{loadout=hero.At("loadout")};break;
                case "/api/game/abilities/active":reply=DemoData.HunterAbilities;break;
                default:throw new InvalidOperationException(url);
            }
            return SelfTest.Json(System.Text.Json.JsonSerializer.Serialize(reply));
        }},"offline-boss");
        await client.LoginAsync("fixture@example.invalid","fixture");
        api=client;
        var session=finder=new(this,client,MyCharacterId,worldLifetime!.Token);
        void Capture(string name)=>render("smoke-boss-"+name+".png",1440,900);
        frostlightBalance=35;ApplyGold(37337);Capture("wallet");
        var wide=walletCard!.Width;
        var right=Canvas.GetLeft(walletCard)+wide;
        Check(wide>120&&walletSnow!.Visibility==Visibility.Visible&&goldBalanceText!.FontSize==14&&
            walletCard.Child is StackPanel row && row.DesiredSize.Width<=wide-18,"dual wallet fits without scaling");
        frostlightBalance=null;ApplyGold(1240);Capture("wallet-gold");
        Check(walletCard.Width<wide && Math.Abs(Canvas.GetLeft(walletCard)+walletCard.Width-right)<1 &&
            walletSnow!.Visibility==Visibility.Collapsed,"gold-only wallet shrinks at the same anchor");
        Button? Find(string binding,int index=0){
            LayoutMerc();
            return MercButtons(tradePrompt??root).Where(b=>Equals(b.Tag,binding)).Skip(index).FirstOrDefault();
        }
        async Task Press(string binding,int index=0){
            var button=Find(binding,index);
            Check(button?.IsEnabled==true,"missing "+binding+" "+interactionNotice);
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await session.Pending;
        }
        async Task Current(bool manual=false){session.Notice(manual);await session.Pending;}
        Button Target(string binding){
            var button=Find(binding)!;
            Check(button?.IsEnabled==true,"enabled "+binding);
            foreach(double x in new[]{.15,.5,.85}){
                var point=button!.TranslatePoint(new Point(button.ActualWidth*x,button.ActualHeight/2),root);
                // Like the training fixture, this offscreen window has no PresentationSource.
                DependencyObject? hit=null;
                VisualTreeHelper.HitTest(root,
                    o=>o is UIElement e&&(!e.IsHitTestVisible||e.Visibility!=Visibility.Visible)?
                        HitTestFilterBehavior.ContinueSkipSelfAndChildren:HitTestFilterBehavior.Continue,
                    r=>{hit=r.VisualHit;return HitTestResultBehavior.Stop;},new PointHitTestParameters(point));
                Check(hit!=null&&(hit==button||button.IsAncestorOf(hit)),"pointer target "+binding+" at "+point+" hit "+hit?.GetType().Name);
            }
            return button!;
        }
        try{
            OpenPanel("Inventory");var bag=panelData["Inventory"];
            var item=JsonNode.Parse("""
                {"itemDefinitionId":"world_boss.ritual.cinder_lure","inventoryItemId":"unique-lure","rowVersion":5467890123,
                 "iconKey":"inventory.world_boss.ritual.cinder_lure","name":"Cinder Lure","category":"consumables",
                 "description":"Call Cinderback to a World Boss gathering.","rarity":"epic","quantity":1,"containerSlot":3}
                """)!;
            var standard=item.DeepClone();standard["itemDefinitionId"]="world_boss.ritual.hollow_standard";
            Check(FinderSession.Ritual(standard)&&!FinderSession.Ritual(empty)&&catalog.Art("inventory.world_boss.ritual.hollow_standard")!=null&&
                catalog.Art(item.Str("iconKey"))!=null,"Android ritual keys and artwork");
            RenderItemDetail(bag,item);Capture("item");await Press("item.use");Capture("summon");
            await Press("ui.negative");Check(ritual==null&&panels.ContainsKey("Inventory"),"cancel preserves item");
            await Press("item.use");await Press("ui.positive");
            Check(ritual.Str("itemId")=="unique-lure"&&ritual.Long("itemRevision")==5467890123&&inventoryReads==1&&!panels.ContainsKey("Inventory"),"authoritative summon");
            foreach(var (key,name) in new[]{("hollow_standard","Hollow Standard"),("skyward_seal","Skyward Seal")}){
                OpenPanel("Inventory");bag=panelData["Inventory"];
                item["itemDefinitionId"]="world_boss.ritual."+key;item["inventoryItemId"]="unique-"+key;
                item["name"]=name;item["iconKey"]="inventory.world_boss.ritual."+key;
                item["description"]=key=="skyward_seal"?"Break Bramble's Skyward Seal on open ground to summon Angel, Keeper of the Shattered Sky.":
                    "Raise Bramble's restored battle standard on open ground to call the Hollow Marshal.";
                Check(catalog.Art(item.Str("iconKey"))!=null,key+" missing art");
                RenderItemDetail(bag,item);await Press("item.use");Capture(key);await Press("ui.positive");
                Check(ritual.Str("itemId")=="unique-"+key&&!panels.ContainsKey("Inventory"),key+" ritual request");
            }
            Check(inventoryReads==3&&!FinderSession.Ritual(new JsonObject{["itemDefinitionId"]="world_boss.ritual.dawn_plume"}),"no reagent summon");
            var idol=JsonNode.Parse("""
                {"itemDefinitionId":"frostlight.idol","inventoryItemId":"75a71282-baca-424c-b6e1-ba7a745290cc",
                 "rowVersion":8800000001,"iconKey":"inventory.world_boss.ritual.frozen_starlight","name":"Frostlight Idol",
                 "category":"materials","description":"Santa sealed a Solstice Ember in rimeglass and crowned it with winterberries. Keep it for the Frostlight ritual in the overworld.",
                 "rarity":"rare","quantity":1,"maxStackSize":50,"containerSlot":3,"reservedQuantity":0}
                """)!;
            void ShowIdol(){
                OpenPanel("Inventory");
                RenderItemDetail(panelData["Inventory"],idol);
            }
            ShowIdol();await Press("item.use");Capture("idol");
            Target("ui.positive");Target("ui.negative");await Press("ui.negative");
            Check(rituals==3&&tradePrompt==null,"idol cancelled");
            await Press("item.use");gameplayBusy=true;await Press("ui.positive");
            Check(rituals==3&&tradePrompt!=null&&gameplayBusy,"busy stops before submit");
            gameplayBusy=false;await Press("ui.positive");
            outcome="reject";await Press("item.use");await Press("ui.positive");Capture("idol-error");
            Check(rituals==4&&inventoryReads==3&&panels.ContainsKey("Inventory")&&!gameplayBusy&&
                tradePrompt!=null&&MercButtons(tradePrompt).Count()==1,"rejected idol stays in bag");
            await Press("ui.positive");
            outcome="lost";await Press("item.use");await Press("ui.positive");Capture("idol-unknown");
            Check(rituals==5&&!panels.ContainsKey("Inventory")&&!gameplayBusy&&tradePrompt!=null,"unknown result has no retry");
            await Press("ui.positive");
            ShowIdol();outcome="wait";await Press("item.use");
            var submit=Target("ui.positive");
            submit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            submit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Capture("idol-wait");
            Check(rituals==6&&gameplayBusy&&tradePrompt!=null&&MercButtons(tradePrompt).Count()==1,"one pending summon");
            release.SetResult();await session.Pending;
            Check(rituals==6&&ritual.Str("itemId")==idol.Str("inventoryItemId")&&ritual.Long("itemRevision")==8800000001&&
                !gameplayBusy&&inventoryReads==4&&tradePrompt==null&&!panels.ContainsKey("Inventory")&&
                session.Invitation?.Id=="summon:"+winter.id,"idol response and Kragthorn invitation");
            summoned=false;await Current();interactionNotice=null;RefreshStatus();
            foreach(var (key,name,visual) in new[]{("cinderback","Cinderback","enemy.turtle.volcano"),("marshal","Hollow Marshal","enemy.skeleton.warlord")}){
                Check(await map!.PrimeBoss(visual),key+" map art");
                publicMarker=new{@event=new{id=key,boss=new{key,name,visualAssetKey=visual},ritualStartedAt=now.AddSeconds(-3),
                    closesAt=now.AddMinutes(5),endsAt=now.AddHours(1)},site=new{latitude=publicSite.Latitude,longitude=publicSite.Longitude}};
                await session.ReadMarker();await session.Pending;
                Check(!session.Positioned&&map.Position==origin,key+" public marker cannot move player");
                Capture(key);
            }
            publicMarker=null;await session.ReadMarker();
            assistantSession=client.SessionId;
            assistantAccess=AssistantAccess.From(staffAccount,assistantSession);
            Check(assistantAccess.WorldBosses&&!AssistantAccess.From(staffAccount,"other").WorldBosses,"boss access bound to staff session");
            var player=staffAccount.DeepClone();player["isPrivileged"]=false;player["roles"]=new JsonArray("Player");
            Check(!AssistantAccess.From(player,assistantSession).WorldBosses,"ordinary account has no staff boss shortcut");
            Check(!AssistantAccess.From(player,assistantSession).Sky&&!AssistantAccess.From(staffAccount,"old").Sky,"sky restricted to current staff session");
            staffAccount["currentSessionMfaSatisfied"]=false;
            await AssistantRequest(null);
            Check(!assistantAccess.WorldBosses&&!assistantAccess.Sky&&tradePrompt==null,"revoked MFA cannot open boss tools");
            staffAccount["currentSessionMfaSatisfied"]=true;
            assistantAccess=AssistantAccess.From(staffAccount,assistantSession);
            await AssistantRequest(null);
            CloseTradePrompt();
            WorldSky.Current=new(new(0,0,false),2520000,Environment.TickCount64);
            ShowAssistantActions();
            Capture("admin");
            var staffActions=SelfAccess.Actions(null,MyCharacterId,false);
            var skySlot=staffActions.FindIndex(a=>a.Id=="day_night");
            Check(staffActions.Single(a=>a.Id=="day_night") is {Label:"Start Night",Enabled:true}&&
                !SelfAccess.Actions(null,MyCharacterId,true).Single(a=>a.Id=="day_night").Enabled,"single sky slot and busy guard");
            ((ContractRing)tradePrompt!).Activate(skySlot);await permissionRequest;
            Check(transitions==1&&WorldSky.Moving&&!SelfAccess.Actions(null,MyCharacterId,false).Single(a=>a.Id=="day_night").Enabled,"sky request locks during transition");
            WorldSky.Accept(JsonNode.Parse("""{"startedMs":0,"serverMs":2520001,"from":0,"night":false}""")!);
            Check(WorldSky.Current?.Phase.StartedMs==2521000,"ignore stale sky reply");
            WorldSky.Accept(JsonNode.Parse("""{"startedMs":2521000,"serverMs":2552000,"from":0,"night":true}""")!);
            Check(SelfAccess.Actions(null,MyCharacterId,false).Single(a=>a.Id=="day_night") is {Label:"Start Day",Enabled:true},"night offers sunrise");
            WorldSky.Current=previousSky;
            ShowAssistantActions();
            var ring=tradePrompt as ContractRing;
            var actions=SelfAccess.Actions(partyState.At("party"),MyCharacterId,false);
            var slot=actions.FindIndex(a=>a.Id=="world_bosses");
            Check(ring!=null&&slot>=0&&actions[slot].Enabled&&actions.Count(a=>a.Id=="world_bosses")==1,"verified admin radial boss slot");
            Check(!SelfAccess.Actions(null,MyCharacterId,true).Single(a=>a.Id=="world_bosses").Enabled,"busy radial");
            ring!.Activate(slot);await session.Pending;
            Capture("testing");await Press("ui.option",1);
            Check(test.Str("bossKey")=="angel"&&test.At("origin").Num("latitude")==origin.Latitude,"server test choices and joystick origin");
            Capture("staff");await Press("ui.positive");Check(starts==1,"staff start");
            await Current(true);await Press("ui.neutral");
            Check(session.Positioned&&map!.Position!=origin&&movement.Position==origin,"lobby site handoff");
            Check(await map!.PrimeBoss(boss.visualAssetKey),"boss art");
            interactionNotice=null;RefreshStatus();Capture("stage");
            var tracker=hudElements.Single(pair=>pair.Value=="hud_tracker").Key;
            Check(double.IsFinite(tracker.Height)&&Canvas.GetTop(tracker)>=session.StageBottom&&tracker.ActualHeight>0,"initial quest tracker placement");
            PositionRecovery(1440,900);
            Check(Canvas.GetTop(tracker)>=session.StageBottom,"quest tracker overlaps staging");
            atSite=0;await session.SyncStage();Check(Find("ui.bossStart")?.IsEnabled==false,"empty start disabled");
            atSite=10;await session.SyncStage();await Press("ui.bossStart");Check(starts==2,"stage start");
            staff=false;await Current();Check(Find("ui.bossStart")==null,"staff access removed");Capture("member");
            session.MoveBoss(new Vector(1,-1),12);await session.SyncStage();
            Check(Math.Abs(new Vector(position.Num("east"),position.Num("north")).Length-24)<.001&&movement.Position==origin,"bounded staging motion");
            await Press("ui.bossLeave");Capture("leave");await Press("ui.negative");
            Check(session.AtBoss&&leaves==0,"stay");
            failLeave=true;await Press("ui.bossLeave");await Press("ui.positive");Check(session.AtBoss,"retry failed leave");
            failLeave=false;await Press("ui.bossLeave");await Press("ui.positive");
            Check(!session.AtBoss&&map.Position==origin&&leaves==1,"restore outdoor position");
            state="staged";await Current();Check(!session.AtBoss,"ignore stale stage after departure");
            session=finder=new(this,client,MyCharacterId,worldLifetime.Token);
            await Current();Check(session.Positioned,"resume on login");
            fight=new{revision=5,state="active",health=14550,maximumHealth=30000,combatEntryMessage="Entering combat."};
            await session.SyncStage();interactionNotice=null;RefreshStatus();Capture("entry");
            fight=new{revision=4,state="active",combatSessionId=raid};await session.SyncStage();Check(!CombatOwnsInput,"older fight ignored");
            fight=new{revision=6,state="active",combatSessionId=raid};wrong=true;await session.SyncStage();
            Check(!CombatOwnsInput,"mismatched combat rejected");
            wrong=false;await session.SyncStage();
            Check(combatSnapshot.Str("combatSessionId")==raid&&combatOverlay!=null,"raid handoff "+interactionNotice);
            LayoutMerc();await Task.Delay(550);Capture("combat");
            var live=combatSnapshot!;
            var slots=live.At("battlefield").Rows("slots").ToArray();
            foreach(string color in new[]{"teal","purple"}){
                slots[color=="teal"?2:0]["participantId"]=color;
                live["participants"]!.AsArray().Add(new JsonObject{
                    ["team"]="enemies",["participantKind"]="creature",["participantId"]=color,["displayName"]=color=="teal"?"Teal Orb":"Purple Orb",
                    ["visualAssetKey"]="enemy.angel."+color+"_orb",["currentHealth"]=1350,["maximumHealth"]=1350});
            }
            live["statusEffects"]!.AsArray().Add(new JsonObject{["effectDefinitionId"]="angel_teal_lock",
                ["expiresAt"]=DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"),["targetParticipantId"]="local"});
            var cast=live.Rows("actions").First();cast["abilityId"]="enemy_angel_shatter";
            cast["committedAt"]=DateTimeOffset.UtcNow.ToString("O");cast["resolvesAt"]=DateTimeOffset.UtcNow.AddSeconds(9).ToString("O");
            live["stateVersion"]=2;CombatTick();LayoutMerc();await Task.Delay(650);Capture("orbs");
            Check(!CombatTiming.CanAct(live,CombatApi.Player(live,MyCharacterId),DateTimeOffset.UtcNow),"Teal Lock");
            Check(FinderSession.Ritual(new JsonObject{["itemDefinitionId"]="frostlight.idol"}),"Frostlight idol");
            Check(BalanceText("100",null)=="100"&&BalanceText("100",0).Contains("0  ")&&BalanceText("100",25).Contains("25"),"Seasonal wallet");
            var krag=live.Rows("participants").First(p=>p.Str("team")=="enemies"&&p.Str("participantId")!="teal"&&p.Str("participantId")!="purple");
            krag["visualAssetKey"]="enemy.boss.demon_goat";krag["creatureRank"]="world_boss";krag["displayName"]="Kragthorn";
            foreach(var actor in live.Rows("participants").Where(p=>p.Str("participantId") is "teal" or "purple")){
                bool bell=actor.Str("participantId")=="teal";
                actor["visualAssetKey"]=bell?"enemy.frostlight.bell":"enemy.frostlight.hollyhorn";
                actor["displayName"]=bell?"Dawn Bell":"Hollyhorn";
            }
            live["statusEffects"]!.AsArray().Clear();
            frostlightBalance=25;ApplyGold(1240);
            cast["abilityId"]="enemy_frostlight_chime";live["stateVersion"]=3;
            CombatTick();LayoutMerc();await Task.Delay(600);Capture("frostlight");frostlightBalance=null;ApplyGold(1240);
            CombatApi.Player(live,MyCharacterId)!["state"]="retreated";await ReturnFromCombatAsync();
            Check(!session.AtBoss&&leaves==2&&map.Position==origin,"retreat releases stage");
            session=finder=new(this,client,MyCharacterId,worldLifetime.Token);
            fight=new{revision=8,state="victory",credited=true};await session.OpenLobby(id);Capture("result");
            await Press("ui.bossDismiss");Check(leaves==3&&!session.AtBoss,"credited result");
            session=finder=new(this,client,MyCharacterId,worldLifetime.Token);
            fight=new{revision=9,state="withdrawn",credited=false};await session.OpenLobby(id);Capture("withdrawn");
            await Press("ui.bossDismiss");Check(leaves==4,"withdrawal");
            session=finder=new(this,client,MyCharacterId,worldLifetime.Token);
            gone=true;await session.OpenLobby(id);Check(!session.AtBoss&&map.Position==origin,"expired encounter");
        }finally{
            if(CombatOwnsInput)await StopCombatAsync();
            CloseTradePrompt();ClearSocialNotice();finder=oldFinder;api=oldApi;interactionNotice=null;
            WorldSky.Current=previousSky;
            (assistantSession,assistantAccess)=oldTools;
            map!.BossMarker(null);map.Position=origin;map.CenterCamera();RefreshStatus();
        }
    }
}
