using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;
public sealed partial class MainWindow
{
    async Task CheckProcedural(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool value,string what){
            if(!value)throw new InvalidOperationException("Procedural dungeon / "+what);
        }
        Check(preview,"offline only");
        var view=map!;var origin=view.Position;
        const string rootPath="/api/game/world/dungeons/";
        string id="9c27e59f-0ed7-47e3-8912-f94a6a5610a4";
        var oldParty=partyState;var oldNotice=interactionNotice;
        string owner=MyCharacterId,group=Guid.NewGuid().ToString();
        var here=origin.Offset(7,-9);
        var dungeon=new{dungeonSiteId="site",dungeonThemedLayoutPublicationId="layout-v3",publicationVersion=3,
            dungeonLayoutId="vault",dungeonLayoutPlacementPlanId="placement",themeId="cavern",displayName="The Deep Vault"};
        var marker=new{dungeonSiteId="site",dungeon.displayName,dungeon.themeId,entranceLatitude=here.Latitude,entranceLongitude=here.Longitude};
        object Corner(int n,int e){
            var pt=origin.Offset(n,e);return new{latitude=pt.Latitude,longitude=pt.Longitude};
        }
        var outline=new[]{Corner(9,-10),Corner(9,10),Corner(-5,10),Corner(-5,-10),Corner(9,-10)};
        var region=new{isEntrance=true,stableOrdinal=1,regionArea=new{rings=new[]{new{coordinates=outline}}}};
        bool stale=false,leader=true,locked=true,fatigue=false,replace=false,delay=true,wrong=false,reject=true,fail=true;
        int reads=0,version=1,recoveries=0;string status="active";
        JsonObject? settlement=null;
        bool dropRecovery=false,delayProgress=false;
        var progressGate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var actions=new List<string>();var posts=new List<string>();
        var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        object Seat(string name,bool local,bool ai,bool ready,string role)=>new{
            displayName=name,memberKind=ai?"party_assistant":"character",isActivator=local,partyRole=role,
            isReadyForAdmission=ready,readinessCode=ready?"ready":fatigue?"dungeon_fatigue_exhausted":"not_at_entrance",
            message=ready?"At the entrance with available Dungeon Fatigue.":fatigue?"Daily capacity reached.":"Move closer to the entrance.",
            successfulCompletions=fatigue?3:1,maximumSuccessfulCompletions=3,distanceMeters=ready?4.2:38.0
        };
        object Admission(string key,bool mine)=>new{dungeonAdmissionId=id,dungeon,partyId=group,clientActionId=key,
            members=new[]{new{characterId=mine?owner:"other"}}};
        bool unlocked=false,assistable=false;int cycle=0;string lastFight="";bool retreatSent=false,badEngage=false;
        object Socket(bool boss){
            int i=boss?2:1;string socketType=boss?"final_boss":"elite_encounter";
            return new{dungeonLayoutPlacementSocketId="slot-"+i,dungeonLayoutRegionId="room",socketKey="socket-"+i,
                stableOrdinal=i,socketType,progressionOrder=i,pathClassification="main",isRequiredForFinalBoss=!boss,
                anchor=Corner(2,boss?7:-7),
                binding=new{dungeonThemedLayoutSocketBindingId="binding-"+i,stableOrdinal=i,socketType,pathClassification="main",
                    isRequiredForFinalBoss=!boss,contentDisplayName=boss?"Vault Guardian":"Vault Bear",visualAssetKey=boss?"enemy.turtle.volcano":"enemy.bear.grizzly"}};
        }
        object Enemy(bool boss){
            var point=origin.Offset(2,boss?7:-7);int i=boss?2:1;
            return new{dungeonLayoutPlacementSocketId="slot-"+i,dungeonLayoutRegionId="room",socketKey="socket-"+i,stableOrdinal=i,
                socketType=boss?"final_boss":"elite_encounter",progressionOrder=i,pathClassification="main",isRequiredForFinalBoss=!boss,
                dungeonThemedLayoutSocketBindingId="binding-"+i,contentDisplayName=boss?"Vault Guardian":"Vault Bear",
                visualAssetKey=boss?"enemy.turtle.volcano":"enemy.bear.grizzly",sharedStatus="active",sharedCycleNumber=cycle,
                admissionPrerequisiteSatisfied=true,creature=new{creatureSpawnId="spawn-"+i,creatureDefinitionId="enemy-"+i,
                    visualAssetKey=boss?"enemy.turtle.volcano":"enemy.bear.grizzly",latitude=point.Latitude,longitude=point.Longitude,
                    isSelectable=true,currentHealth=250,healthPercent=100,lifeState="alive",level=48,rank="elite",interactionRadiusMeters=12,
                    canAssist=assistable,activeEncounterId=assistable&&!boss?"current":"",serverDistanceMeters=7}};
        }
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            var path=request.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}""");
            if(path.StartsWith("/api/game/creatures/")){
                Check(request.Method==HttpMethod.Post&&await request.Content!.ReadAsStringAsync()=="{}","engagement body");
                lastFight=path;
                return SelfTest.Json(JsonSerializer.Serialize(new{characterId=badEngage?"other":owner,creatureSpawnId=path.Split('/')[4],activeEncounter=new{encounterId="current",creatureSpawnId=path.Split('/')[4]}}));
            }
            if(path=="/api/game/encounters/current/acknowledge"){
                var combat=DemoData.CombatHunterSession;
                combat.Rows("participants").First()["characterId"]=owner;
                var target=combat.Rows("participants").Single(p=>p.Str("team")=="enemies");
                bool finalBoss=lastFight.EndsWith("/spawn-2/engage");
                target["creatureSpawnId"]=finalBoss?"spawn-2":"spawn-1";target["effectiveLevel"]=48;
                target["visualAssetKey"]=finalBoss?"enemy.turtle.volcano":"enemy.bear.grizzly";
                target["displayName"]=finalBoss?"Vault Guardian":"Vault Bear";
                if(finalBoss)target["creatureRank"]="boss";
                return SelfTest.Json(combat.ToJsonString());
            }
            if(combatSnapshot!=null&&path==CombatApi.Path(combatSnapshot.Str("combatSessionId"))+"/retreat"){
                var body=JsonNode.Parse(await request.Content!.ReadAsStringAsync())!;
                retreatSent=request.Method==HttpMethod.Post&&body.Long("knownStateVersion")==CombatApi.Version(combatSnapshot);
                var left=combatSnapshot.DeepClone();left["stateVersion"]=CombatApi.Version(left)+1;
                CombatApi.Player(left,owner)!["state"]="retreated";
                return SelfTest.Json(new JsonObject{["accepted"]=true,["session"]=left}.ToJsonString());
            }
            if(path=="/api/game/combat/definitions")return SelfTest.Json(DemoData.CombatHunterDefinitions.ToJsonString());
            if(path=="/api/game/combat/loadout")return SelfTest.Json("{}");
            if(path=="/api/game/abilities/active")return SelfTest.Json(DemoData.HunterAbilities.ToJsonString());
            if(!path.StartsWith(rootPath))throw new InvalidOperationException(path);
            path=path[rootPath.Length..];
            object response;
            if(path=="nearby")response=new{characterId=owner,presenceStatus=stale?"stale":"current",dungeons=new[]{marker}};
            else if(path=="site/readiness"){
                reads++;if(delay)await gate.Task;
                response=new{dungeon,partyId=group,partyMemberCount=3,readyPartyMemberCount=locked||fatigue?2:3,minimumPartyMembers=2,
                    supportsLevelScaling=!locked,canActivate=leader&&!locked&&!fatigue,message=locked?"One member is outside the entrance.":"Party location check complete.",
                    members=new[]{Seat("Rowan",true,false,!fatigue,leader?"leader":"member"),Seat("Morgan",false,false,!locked,leader?"member":"leader"),
                        Seat(replace?"Casey":"AI Priest 1",false,!replace,true,"member")}};
            }else if(path=="layout-v3/activate"){
                var body=JsonNode.Parse(await request.Content!.ReadAsStringAsync())!;
                if(actions.Count is 1 or 2)
                    Check(body.AsObject().Count==2&&body.Bool("scaleToLeader"),"scaled activation and retry send only intent with the action key");
                else Check(body.AsObject().Count==1,"activation only sends the action key");
                actions.Add(body.Str("clientActionId"));
                if(reject){
                    reject=false;var staleReply=SelfTest.Json("""{"message":"Party changed."}""");
                    staleReply.StatusCode=HttpStatusCode.Conflict;return staleReply;
                }
                if(fail){fail=false;throw new HttpRequestException("Connection interrupted");}
                response=new{admission=Admission(actions.Last(),true)};
            }else{
                if(!path.StartsWith("admissions/"+id+"/"))throw new InvalidOperationException(path);
                var op=path[("admissions/"+id+"/").Length..];
                if(op=="presentation-definition")response=new{dungeon,dungeonAdmissionId=id,regions=new[]{region},sockets=new[]{Socket(false),Socket(true)}};
                else if(op=="progression")response=new{dungeon,dungeonAdmissionId=id,partyId=group,callerCharacterId=owner,
                    requiredBeforeFinalBossCount=1,requiredBeforeFinalBossCreditedCount=unlocked?1:0,canChallengeFinalBoss=unlocked,content=new[]{Enemy(true),Enemy(false)}};
                else{
                    if(request.Method==HttpMethod.Post){
                        posts.Add(op);version++;status=op switch{"leave"=>"abandoned","departure-warning"=>"departure_warning",
                            "recovery/entrance" or "late-join"=>"active",_=>throw new InvalidOperationException(op)};
                    }else{Check(op=="recovery"&&request.RequestUri.Query=="","no GPS simulation");recoveries++;}
                    if(dropRecovery){dropRecovery=false;throw new HttpRequestException("Interrupted recovery");}
                    var result=JsonSerializer.SerializeToNode(new{dungeon,dungeonAdmissionId=id,partyId=group,characterId=wrong?"other":owner,
                        recoveryPoint=new{kind="entrance",dungeonSiteId="site",latitude=here.Latitude,longitude=here.Longitude,radiusMeters=24.0},
                        status,canParticipate=status=="active",completionEligible=status!="abandoned",stateVersion=version,
                        serverTimeUtc=DateTimeOffset.UtcNow,departureWarningExpiresAtUtc=DateTimeOffset.UtcNow.AddMinutes(15)})!;
                    if(settlement!=null)foreach(var (key,value) in settlement)result[key]=value?.DeepClone();
                    response=new{recovery=result};
                }
            }
            if(delayProgress&&path.EndsWith("/progression"))await progressGate.Task;
            return SelfTest.Json(JsonSerializer.Serialize(response));
        }},"offline-procedural");
        await client.LoginAsync("fixture@example.invalid","fixture");
        string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"irlmmo-ready-"+Guid.NewGuid().ToString("N"));
        var hint=new DungeonHint(client.BaseUri,owner,folder);
        ProceduralSession Session(){
            var s=procedural=new(this,client,owner,worldLifetime!.Token,hint);
            view.SelectEntrance=s.Select;return s;
        }
        var session=Session();
        void Capture(string state)=>render("smoke-procedural-"+state+".png",1440,900);
        Button? Find(string key){
            LayoutMerc();
            return MercButtons(tradePrompt??hudMenu??root).FirstOrDefault(b=>Equals(b.Tag,key));
        }
        async Task Click(string key){
            var button=Find(key);Check(button?.IsEnabled==true,"missing "+key);
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await session.Pending;await session.Pending;
        }
        void SystemMenu(){ActivateHudButton("system");LayoutMerc();}
        void Open(){
            var bounds=view.EntranceBounds(view.Entrances.Single());
            var point=new Point(bounds.Center.X,bounds.Label.Top+5);
            Check(view.PressAt(point),"marker hit");
            view.ReleaseAt(point);
        }
        try{
            partyState=JsonSerializer.SerializeToNode(new{party=new{partyId=group}});
            await CheckMapEvents(Capture);
            await session.Discover();Capture("entrance");Open();Capture("loading");
            Check(Find("ui.start")==null&&Find("ui.refresh")?.IsEnabled==false,"loading controls");
            delay=false;gate.SetResult(true);await session.Pending;
            Capture("locked");Check(Find("ui.scaleToLeader")==null,"legacy server");Check(Find("ui.start")?.IsEnabled==false,"server lock");
            stale=true;await session.Discover();Check(view.Entrances.Length==0&&tradePrompt==null,"stale clears readiness");
            stale=false;await session.Discover();Open();await session.Pending;
            locked=false;leader=false;await Click("ui.refresh");Capture("member");
            Check(Find("ui.start")==null&&Find("ui.dungeonLevel")==null,"leader only");
            leader=true;fatigue=true;await Click("ui.refresh");Capture("fatigue");Check(Find("ui.start")==null,"fatigue");
            fatigue=false;replace=true;
            int before=reads;
            session.Signal("DungeonEntranceReadinessChanged",JsonSerializer.SerializeToNode(new{partyId="other"})!);
            session.Tick(Environment.TickCount64+2000);Check(before==reads,"ignore unrelated party");
            session.Signal("PartyStateChanged",new JsonObject());session.Tick(Environment.TickCount64+2000);await session.Pending;
            Check(reads==before+1&&Find("ui.start")?.IsEnabled==true,"server replacement enables start");
            Capture("ready");await Click("ui.scaleToLeader");await Click("ui.dungeonLevel");int prior=reads;await Click("ui.start");
            Check(reads==prior+1&&!session.Active&&actions.Count==1,"recheck party on rejection");
            await Click("ui.scaleToLeader");await Click("ui.refresh");Capture("scaled");
            await Click("ui.start");Capture("retry");
            Check(Find("ui.dungeonLevel")?.IsEnabled==false&&Find("ui.scaleToLeader")?.IsEnabled==false,"retry freezes level choice");
            Check(actions.Count==2&&actions[0]!=actions[1]&&Find("ui.start")?.IsEnabled==true,"interrupted");
            await Click("ui.start");view.ChangeZoom(-1);
            Check(actions.Count==3&&actions[1]==actions[2]&&Guid.TryParse(actions[0],out _),"idempotent retry");
            Check(session.Inside&&view.Zoom==20&&view.DungeonProgress!=null&&hint.Read()==id&&tradePrompt==null,"admission, layout and close zoom");
            var outdoorTarget=view.Actors.Single(a=>a.Id=="preview-target");
            Check(!view.RadarActors.Contains(outdoorTarget)&&!view.SelectActor(outdoorTarget)&&
                view.FindActor("npc","preview-npc")!=null,"dungeon hides outdoor creatures only");
            Capture("admitted");view.CheckDoorways(Capture);
            async Task Resync(){
                session.RefreshEnemies();session.Tick(Environment.TickCount64);await session.Pending;
            }
            var definition=view.DungeonDefinition!;var progress=view.DungeonProgress!;
            var population=new DungeonPopulation();
            foreach(string fault in new[]{"duplicate","binding","cardinality"}){
                var bad=progress.DeepClone();var rows=bad.At("content")!.AsArray();
                if(fault=="cardinality")rows.RemoveAt(1);
                else if(fault=="binding")rows[0]!["dungeonThemedLayoutSocketBindingId"]="wrong";
                else rows[0]!["dungeonLayoutPlacementSocketId"]=rows[1]!.Str("dungeonLayoutPlacementSocketId");
                bool refused=false;
                try{population.Update(definition,bad);}catch(System.IO.InvalidDataException){refused=true;}
                Check(refused,"reject "+fault);
            }
            foreach(string fault in new[]{"latitude","visualAssetKey","isWorldEventCreature","lifeState","creatureSpawnId"}){
                var bad=progress.DeepClone();var creature=bad.Rows("content").Last().At("creature")!;
                creature[fault]=fault switch{"latitude"=>JsonValue.Create(0),"isWorldEventCreature"=>JsonValue.Create(true),
                    "creatureSpawnId"=>JsonValue.Create("spawn-2"),_=>JsonValue.Create("wrong")};
                population.Update(definition,bad);
                Check(population.Actors.All(a=>a.Id!="spawn-1")&&(fault!="creatureSpawnId"||population.Actors.Length==0),"filter "+fault);
            }
            WorldActor Target(string id)=>view.FindActor("creature",id)??throw new InvalidOperationException("missing "+id);
            Check(await view.PrimeBoss("enemy.bear.grizzly")&&await view.PrimeBoss("enemy.turtle.volcano"),"enemy art");
            var boss=Target("spawn-2");var bear=Target("spawn-1");
            Check(boss.Name.StartsWith("Locked")&&!view.SelectActor(boss)&&view.RadarActors.Contains(boss),"boss prerequisite");
            Capture("enemies");
            Check(bear.Creature!.Reach==10&&!bear.Creature.CanFight(bear,bear.Point.Offset(11,0)),"Android manual reach cap");
            Check(view.SelectActor(bear)&&ActorRadialMenu.Actions(bear,origin).Any(a=>a.Enabled&&a.Id=="engage"),"elite interaction");
            Capture("engage");view.ClearSelection();
            badEngage=true;
            try{await session.Engage(bear,false);Check(false,"wrong character engagement accepted");}
            catch(System.IO.InvalidDataException){}finally{badEngage=false;}
            await session.Engage(bear,false);Check(lastFight.EndsWith("/spawn-1/engage"),"engage route");
            assistable=true;await Resync();bear=Target("spawn-1");
            Check(bear.Creature!.Reach==10&&!bear.Creature.CanFight(bear,bear.Point.Offset(11,0)),"Android manual reach cap");
            Check(view.SelectActor(bear)&&ActorRadialMenu.Actions(bear,origin).Any(a=>a.Enabled&&a.Id=="assist"),"assist action");
            Capture("assist");view.ClearSelection();
            var previousApi=api;
            try{
                api=client;
                await BeginCreatureCombatAsync(bear,true);
                Check(lastFight.EndsWith("/spawn-1/assist")&&combatView?.InDungeon==true&&combatSpawn=="spawn-1","assist and acknowledge");
                LayoutMerc();Check(await combatView!.PrimeTestActorsAsync(),"elite combat art");Capture("fight");
                combatSnapshot!["status"]="victory";
                await ReturnFromCombatAsync();
            }finally{if(combatOverlay!=null)await StopCombatAsync();api=previousApi;}
            await Resync();Check(view.FindActor("creature","spawn-1")==null,"late victory response");
            int previousReads=recoveries;
            session.Signal("DungeonProgressionChanged",JsonSerializer.SerializeToNode(new{dungeon.dungeonThemedLayoutPublicationId,dungeonAdmissionId="other"})!);
            session.Tick(Environment.TickCount64);await session.Pending;
            Check(recoveries==previousReads,"foreign admission signal ignored");
            unlocked=true;assistable=false;
            session.Signal("DungeonProgressionChanged",JsonSerializer.SerializeToNode(new{dungeon.dungeonThemedLayoutPublicationId,canChallengeFinalBoss=false})!);
            session.Tick(Environment.TickCount64);await session.Pending;
            Check(recoveries==previousReads+1,"publication-only signal checks recovery");
            Check(Target("spawn-2").Creature is {Selectable:true,DungeonBoss:true}&&view.SelectActor(Target("spawn-2")),"eligible boss");
            Capture("boss");view.ClearSelection();
            try{
                api=client;
                await BeginCreatureCombatAsync(Target("spawn-2"),false);
                Check(lastFight.EndsWith("/spawn-2/engage")&&combatView?.InDungeon==true&&encounterSource?.DungeonBoss==true,"engage final boss");
                LayoutMerc();Check(await combatView!.PrimeTestActorsAsync(),"boss combat art");
                void ClickCombat(string key){
                    LayoutMerc();
                    MercButtons(combatView!).Single(b=>Equals(b.Tag,key)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                Capture("boss-fight");
                combatTimer?.Stop();
                var bloom=combatSnapshot!.DeepClone();
                var flower=bloom.Rows("participants").Single(p=>p.Str("team")=="enemies");
                string bossId=flower.Str("participantId");
                flower["displayName"]="Mantis Flower";flower["visualAssetKey"]="enemy.mantis.flower";flower["effectiveLevel"]=50;
                bloom["battlefield"]=JsonSerializer.SerializeToNode(new{layoutKey="enemy_three_fixed",slots=new object[]{
                    new{slotKey="enemy_top",team="enemies",order=1},
                    new{slotKey="enemy_middle",team="enemies",order=2,participantId=bossId},
                    new{slotKey="enemy_bottom",team="enemies",order=3}
                }});
                var wave=JsonNode.Parse("""
                {"waveKey":"false_bloom_80","telegraphDelayMilliseconds":6000,
                 "telegraphText":"FALSE BLOOM - HOLD YOUR ATTACKS",
                 "presentation":{"presentationProfileKey":"false_bloom","activeLabel":"FALSE BLOOM",
                   "instructionText":"HOLD YOUR ATTACKS - DO NOT STRIKE MANTIS FLOWER","showCountdown":true},
                 "forbiddenTargetWindow":{"targetSlotKey":"enemy_middle","suppressAutonomousAttacks":true}}
                """)!;
                wave["triggerParticipantId"]=bossId;
                bloom["encounterMechanic"]=new JsonObject{["reinforcementWaves"]=new JsonArray(wave)};
                void ShowBloom(){combatView.Update(bloom,bossId,combatAlly,"",true,false);LayoutMerc();}
                ShowBloom();Check(await combatView.PrimeTestActorsAsync(),"Mantis Flower art");
                var stamp=combatClock.Now;wave["telegraphStartedAt"]=stamp.ToString("O");
                Check(CombatClassPolicy.Forbidden(bloom,flower,stamp.AddMilliseconds(5999))&&
                    !CombatClassPolicy.Forbidden(bloom,flower,stamp.AddMilliseconds(6000)),"six second deadline");
                ShowBloom();
                Check(combatView.VisibleMechanic.Contains("HOLD YOUR ATTACKS")&&combatView.HoldTargetId==bossId,"warning and correct battlefield target");
                Capture("bloom");
                wave["cancelled"]=true;ShowBloom();
                Check(combatView.VisibleMechanic==""&&combatView.HoldTime()=="","cancel clears cues");
                wave["cancelled"]=false;wave["telegraphStartedAt"]=combatClock.Now.AddSeconds(-2).ToString("O");
                ShowBloom();Check(combatView.VisibleMechanic==""&&combatView.HoldTime()!="","same wave cannot repeat banner");
                // The offscreen fixture window itself is hidden. Check visibility up to the combat root.
                bool InFrame(DependencyObject? node){
                    while(node!=null&&node!=combatView){
                        if(node is UIElement element&&(element.Visibility!=Visibility.Visible||element.Opacity==0))return false;
                        node=System.Windows.Media.VisualTreeHelper.GetParent(node);
                    }
                    return node==combatView;
                }
                var lines=descendants(combatView).OfType<TextBlock>().Where(InFrame).Select(t=>t.Text).ToList();
                Check(lines.Contains("HOLD YOUR ATTACKS - DO NOT STRIKE MANTIS FLOWER")&&
                    !lines.Contains(wave.Str("telegraphText")),"persistent hint without overlay");
                Capture("hold");
                wave["triggered"]=true;
                var sequence=bloom.Rows("recentEvents").Select(CombatApi.EventSequence).DefaultIfEmpty(0).Max()+1;
                bloom["recentEvents"]=JsonSerializer.SerializeToNode(new[]{new{sequence,eventType="encounter_forbidden_target_resisted",
                    actorParticipantId=bossId,payload=new{waveKey="false_bloom_80",presentationText="FALSE BLOOM WITHERS - ATTACK!"}}});
                ShowBloom();Check(combatView.HoldTargetId==""&&combatView.VisibleMechanic.EndsWith("ATTACK!"),"resolution");
                Capture("resume");
                combatView.Update(combatSnapshot,combatEnemy,combatAlly,"",true,false);
                combatTimer?.Start();
                ClickCombat("action.7");Capture("boss-retreat");ClickCombat("ui.negative");
                Check(!retreatSent&&!combatView.PromptOpen,"cancel retreat");
                ClickCombat("action.7");ClickCombat("ui.positive");await retreatRequest;
                Check(retreatSent&&combatView==null&&session.Inside,"server confirms individual retreat");
                await Resync();Check(Target("spawn-2").Creature?.Selectable==true,"retreat preserves boss");
            }finally{if(combatOverlay!=null)await StopCombatAsync();api=previousApi;}
            cycle++;await Resync();
            Check(Target("spawn-1").Creature?.DungeonCycle==1,"later cycle respawns");
            bool rejected=false;
            try{await session.Engage(bear,true);}catch(InvalidOperationException){rejected=true;}
            Check(rejected,"stale assist");
            SystemMenu();Capture("system");await Click("Leaving Dungeon Area");
            Check(!session.Inside&&session.Active&&view.Zoom==18&&view.DungeonRecovery!=null,"departure releases zoom");
            Check(view.RadarActors.Contains(outdoorTarget)&&view.DungeonTitle=="","away hides overlay and restores outdoor creature roster");
            Capture("away");view.ChangeZoom(1);Check(view.Zoom==19,"unlocked while away");
            Check(new DungeonHint(client.BaseUri,"other",folder).Read()=="","character isolation");
            session=Session();session.Connect();await session.Pending;
            Check(session.Active&&!session.Inside&&view.DungeonRecovery!=null,"reconnect away");
            SystemMenu();Capture("recover");await Click("Recover at Entrance");
            Check(session.Inside&&!view.DungeonPaused&&view.Zoom==20&&posts.Contains("recovery/entrance"),"return and refresh");
            status="recovering";version++;await session.Command("recovery");
            Check(session.Inside&&view.DungeonPaused&&view.DungeonRecovery?.Num("radiusMeters")==24&&view.FindActor("creature","spawn-2")==null,
                "physical recovery pauses creatures at the server entrance");
            Capture("paused");
            await session.Command("recovery/entrance");
            Check(!view.DungeonPaused&&view.DungeonRecovery==null&&Target("spawn-2").Creature!=null,"recovery clears guidance and reloads roster");
            status="departure_warning";version--;await session.Command("recovery");Check(session.Inside,"reject stale version");
            version+=2;wrong=true;await session.Command("recovery");Check(session.Inside,"reject wrong owner");
            wrong=false;SystemMenu();await Click("Leave Dungeon");Capture("confirm");await Click("Keep Dungeon Attempt");
            Check(session.Inside&&!posts.Contains("leave"),"cancel leaves attempt intact");
            SystemMenu();await Click("Leave Dungeon");await Click("Lose Completion Eligibility \u00b7 Leave");
            Check(!session.Active&&hint.Read()==""&&view.Zoom==18&&view.DungeonDefinition==null,"clear state after canonical abandonment");
            var closedRun=JsonSerializer.SerializeToNode(new{admission=Admission("stale",true)})!;
            session.Signal("DungeonAdmissionStarted",closedRun);
            Check(!session.Active&&hint.Read()=="","old admission ignored after abandonment");
            id=Guid.NewGuid().ToString();
            var broadcast=JsonSerializer.SerializeToNode(new{admission=Admission("another",false)})!;
            session.Signal("DungeonAdmissionStarted",broadcast);
            Check(!session.Active,"no fabricated membership");
            SystemMenu();Capture("late");await Click("Join Active Dungeon at Entrance");
            Check(session.Inside&&posts.Last()=="late-join"&&recoveries>0,"server late join");
            await session.Command("leave");
            id=Guid.NewGuid().ToString();
            hint.Save(id);wrong=true;session=Session();session.Connect();await session.Pending;
            Check(!session.Active&&hint.Read()==""&&view.Zoom==18,"reject mismatched reconnect hint");
            wrong=false;status="active";version++;
            hint.Save(id);session=Session();session.Connect();await session.Pending;
            Check(session.Inside&&view.Zoom==20&&view.DungeonDefinition!=null,"restore active admission and definition");
            await session.Command("departure-warning");
            view.ChangeZoom(1);long expiry=Environment.TickCount64+901000;
            int beforeExpiry=recoveries;
            dropRecovery=true;session.Tick(expiry);await session.Pending;
            Check(session.Active&&recoveries==beforeExpiry+1&&hint.Read()==id,"deadline failure retains attempt");
            session.Tick(expiry+14900);await session.Pending;
            Check(recoveries==beforeExpiry+1,"no deadline retry loop");
            status="abandoned";version++;
            session.Tick(expiry+15000);await session.Pending;
            Check(!session.Active&&hint.Read()==""&&view.DungeonRecovery==null&&view.Zoom==18&&tradePrompt==null,"server expires attempt without rewards");

            // Complete a fresh run through the real admission, combat and recovery paths.
            async Task StartRun(){
                id=Guid.NewGuid().ToString();version=1;cycle=0;status="active";unlocked=false;
                settlement=null;fatigue=false;assistable=false;
                await session.Discover();Open();await session.Pending;await Click("ui.start");
                Check(session.Inside&&hint.Read()==id&&view.Zoom==20&&Target("spawn-1").Creature?.DungeonCycle==0&&
                    Target("spawn-2").Creature?.Selectable==false,"clean admission with fresh credit and cycles");
            }
            async Task Win(string spawn){
                api=client;
                try{
                    await BeginCreatureCombatAsync(Target(spawn),false);
                    Check(combatView?.InDungeon==true&&combatSpawn==spawn,"enter "+spawn);
                    var victory=combatSnapshot!.DeepClone();victory["status"]="victory";
                    victory["stateVersion"]=CombatApi.Version(victory)+1;
                    AcceptCombat(victory);
                    Check(combatSnapshot.Str("status")=="victory","accepted victory");
                    await ReturnFromCombatAsync();
                    Check(session.Active&&tradePrompt==null&&view.FindActor("creature",spawn)==null,"victory alone cannot settle");
                }finally{if(combatOverlay!=null)await StopCombatAsync();api=previousApi;}
            }
            JsonObject Receipt(long xp,long bonus,long gold,int used)=>new(){
                ["completedAtUtc"]="2026-12-17T19:00:00Z",["completionEligible"]=false,["canParticipate"]=false,
                ["completionClassExperienceAwarded"]=xp,["completionBonusExperienceAwarded"]=bonus,["completionGoldAwarded"]=gold,
                ["dungeonFatigueSuccessfulCompletions"]=used,["dungeonFatigueMaximumSuccessfulCompletions"]=3
            };
            void VerifySummary(params string[] labels){
                LayoutMerc();
                Check(tradePrompt!=null&&Find("ui.primary")!=null&&Find("ui.close")!=null,"completion actions");
                var text=descendants(tradePrompt!).OfType<TextBlock>().Select(b=>b.Text).ToArray();
                foreach(string label in labels)Check(text.Contains(label),"missing settlement value "+label);
                Check(!session.Active&&hint.Read()==id&&view.DungeonTitle==""&&view.DungeonDefinition==null&&
                    view.DungeonProgress==null&&view.DungeonRecovery==null&&view.Zoom==18&&view.RadarActors.Contains(outdoorTarget),
                    "terminal clears map and keeps reconnect key");
            }
            await StartRun();
            await Win("spawn-1");unlocked=true;await Resync();
            await Win("spawn-2");
            var lastAdmission=JsonSerializer.SerializeToNode(new{admission=Admission(actions.Last(),true)})!;
            long end=Environment.TickCount64;
            int readsBeforeWin=recoveries,postsBeforeWin=posts.Count;
            session.Tick(end+60);await session.Pending;
            Check(session.Inside&&tradePrompt==null&&recoveries==readsBeforeWin+1,"initial credit pending");
            settlement=Receipt(12500,2500,2640,3);version++;
            session.Tick(end+1800);await session.Pending;
            Check(recoveries==readsBeforeWin+2,"delayed completion read");
            VerifySummary("DUNGEON COMPLETE","Congratulations!",dungeon.displayName,$"+{12500:N0} (+{2500:N0} bonus XP)",$"+{2640:N0}","3 / 3");
            Capture("complete");
            var first=tradePrompt;session.Connect();session.Presence();session.Tick(end+40000);
            await session.Command("recovery");session.Signal("DungeonAdmissionStarted",lastAdmission);
            Check(tradePrompt==first&&posts.Count==postsBeforeWin&&recoveries==readsBeforeWin+2,"one read-only result");
            // Simulate switching out before acknowledging. A fresh session must revalidate the hint.
            CloseTradePrompt();Check(hint.Read()==id,"interruption keeps hint");
            session=Session();session.Connect();await session.Pending;
            VerifySummary($"+{2640:N0}","3 / 3");Capture("restored-result");
            var oldReturn=Find("ui.primary")!;
            await Click("ui.primary");session.Signal("DungeonAdmissionStarted",lastAdmission);
            Check(!session.Active&&hint.Read()==""&&tradePrompt==null&&posts.Count==postsBeforeWin,"return without reward replay");
            view.ChangeZoom(1);Check(view.Zoom==19,"completion unlocks zoom");view.ChangeZoom(-1);
            fatigue=true;await session.Discover();Open();await session.Pending;
            Check(Find("ui.start")==null,"fatigue remains server-owned");CloseTradePrompt();
            await StartRun();Capture("reset");
            oldReturn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(session.Active&&hint.Read()==id,"stale return cannot clear new attempt");
            settlement=Receipt(500,0,640,1);
            foreach(var field in settlement.Select(p=>p.Key).Where(k=>k!="completionBonusExperienceAwarded").ToArray()){
                var saved=settlement[field];settlement.Remove(field);
                await session.Command("recovery");
                Check(session.Inside&&tradePrompt==null&&hint.Read()==id,"missing field "+field);
                settlement[field]=saved;
            }
            settlement["completedAtUtc"]="invalid";await session.Command("recovery");
            Check(session.Active&&tradePrompt==null,"invalid completion timestamp");
            settlement=Receipt(500,0,640,1);settlement["completionEligible"]=true;
            await session.Command("recovery");Check(session.Active&&tradePrompt==null,"eligibility remains open");
            settlement["completionEligible"]=false;settlement["canParticipate"]=true;
            await session.Command("recovery");Check(session.Active&&tradePrompt==null,"participation remains open");
            settlement["canParticipate"]=false;settlement.Remove("completionBonusExperienceAwarded");
            wrong=true;await session.Command("recovery");wrong=false;
            Check(session.Active&&tradePrompt==null,"foreign completion rejected");
            version--;await session.Command("recovery");version+=2;
            Check(session.Active&&tradePrompt==null,"stale completion rejected");
            delayProgress=true;
            var oldProgress=Resync();
            Check(!oldProgress.IsCompleted,"delayed progression in flight");
            delayProgress=false;
            await session.Command("recovery");VerifySummary("+500","+640","1 / 3");Capture("standard-result");
            await Click("ui.close");Check(tradePrompt==null&&hint.Read()=="","close returns to world");
            await StartRun();
            var freshProgress=view.DungeonProgress;progressGate.SetResult(true);await oldProgress;
            Check(view.DungeonProgress==freshProgress&&freshProgress.Str("dungeonAdmissionId")==id,"old progression cannot block or replace the new admission");
            settlement=Receipt(0,20,0,2);
            await session.Command("recovery");VerifySummary("+0","2 / 3");
            Check(session.ReturnToWorld()&&!session.ReturnToWorld()&&hint.Read()=="","back exactly once");
        }finally{
            gate.TrySetResult(true);progressGate.TrySetResult(true);CloseTradePrompt();CloseHudMenu();procedural=null;
            view.SelectEntrance=null;view.Entrances=[];view.SetDungeonZoom(false);view.DungeonTitle="";
            view.DungeonProgress=view.DungeonDefinition=view.DungeonRecovery=null;
            partyState=oldParty;interactionNotice=oldNotice;RefreshStatus();hint.Forget(id);
            if(System.IO.Directory.Exists(folder))System.IO.Directory.Delete(folder,false);
        }
    }
}
