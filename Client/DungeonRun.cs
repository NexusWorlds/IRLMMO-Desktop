using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    DungeonRun? run;
    bool CanEnterRun=>!InProcedural&&!AtBoss&&run==null&&!changingRoom&&!changingFloor&&!CombatOwnsInput&&!housingBusy&&bank?.Busy!=true&&
        indoor?.Editing!=true&&!tetherBusy&&!villageBusy&&!gameplayBusy&&!tradeWriting&&!npcBusy&&lanternDialog==null;
    // StaffConsolePolicy.hasVerifiedStaffAccess plus the current desktop session.
    // An invitation, remembered login or assistant permission alone grants no access.
    string dungeonStaffSession="";
    Task testEntry=Task.CompletedTask;
    static bool VerifiedDungeonStaff(JsonNode account,string session)=>
        !string.IsNullOrWhiteSpace(session)&&account.Str("currentSessionId")==session&&account.Bool("isPrivileged")&&
        account.Bool("authenticatorEnabled")&&account.Bool("currentSessionMfaSatisfied")&&
        account.At("roles") is JsonArray roles&&roles.OfType<JsonValue>().Any(role=>{
            string name=role.ToString().ToLowerInvariant();
            return name is "support" or "moderator" or "administrator" or "owner"||
                name.Length==38&&name.StartsWith("staff_")&&name.AsSpan(6).IndexOfAnyExcept("0123456789abcdef")<0;
        });
    bool ShowTestDungeon=>!InProcedural&&indoor==null&&run==null&&dungeonStaffSession!=""&&api?.SessionId==dungeonStaffSession&&
        (!preview||api.IsOfflineFixture);
    async Task OpenTestDungeon(){
        if(!ShowTestDungeon||!CanEnterRun||api==null||worldLifetime==null)return;
        var client=api;var token=worldLifetime.Token;var session=client.SessionId;var owner=MyCharacterId;
        changingRoom=true;held.Clear();
        try{
            var account=await client.GetAsync("/api/auth/me",token);
            if(token.IsCancellationRequested||session!=client.SessionId||owner!=MyCharacterId||client!=api)return;
            if(!VerifiedDungeonStaff(account,session)||account.Str("selectedCharacterId")!=owner){
                dungeonStaffSession="";
                ShowInteractionNotice("Verify your staff session and selected character before entering the Test Dungeon.");
                return;
            }
            if(voice!=null)await LeaveVoice();
            token.ThrowIfCancellationRequested();
            var data=await client.PostAsync(DungeonRun.TestPath,new{action="enter",downloadTestDungeon=true,layoutSha256=DungeonMap.BundledHash()},token);
            if(string.IsNullOrWhiteSpace(data.Str("runId")))throw new InvalidOperationException("Install the Test Dungeon server patch before entering.");
            JsonNode? party=null;
            try{party=SocialApi.Snapshot(await client.GetAsync("/api/game/party",token));}
            catch(Exception)when(!token.IsCancellationRequested){ /* Normal social refresh retries independently. */ }
            var dungeon=await Task.Run(()=>new DungeonRun(this,client,data,owner,true),token);
            if(token.IsCancellationRequested||!ShowTestDungeon||owner!=MyCharacterId||client!=api||session!=client.SessionId)return;
            await EnterWorldAsync(preview,dungeon:dungeon);
            if(run==dungeon&&party!=null&&(partyState==null||preview)){partyState=party;RenderPartyHud();}
        }catch(Exception ex){
            if(!token.IsCancellationRequested)ShowInteractionNotice(ex.Message);
        }finally{if(!token.IsCancellationRequested)changingRoom=false;}
    }
    async Task EnterRun(GameApi client,string id,CancellationToken token){
        if(!CanEnterRun||token.IsCancellationRequested)return;
        changingRoom=true;held.Clear();SetVoice("release");
        bool left=false;
        try{
            if(voice!=null)await LeaveVoice();
            if(indoor!=null){await client.PostAsync("/api/game/home/leave",new{},token);left=true;}
            var data=await client.PostAsync(DungeonRun.Path,new{action="enter",runId=id,layoutSha256=""},token);
            token.ThrowIfCancellationRequested();
            if(data.Str("runId")!=id)throw new InvalidOperationException("The assigned dungeon has changed.");
            string owner=MyCharacterId;
            var dungeon=await Task.Run(()=>new DungeonRun(this,client,data,owner),token);
            token.ThrowIfCancellationRequested();
            await EnterWorldAsync(preview,dungeon:dungeon);
        }catch(Exception ex){
            if(token.IsCancellationRequested)return;
            if(left)await EnterWorldAsync(preview);
            ShowInteractionNotice(ex.Message);
        }finally{if(!token.IsCancellationRequested)changingRoom=false;}
    }

    sealed partial class DungeonRun
    {
        internal const string Path="/api/game/dungeon-finder/run";
        internal const string TestPath="/api/game/staff/test-dungeon";
        readonly bool test;
        bool dialogueOpen;
        bool harvesting;
        bool InHarvest=>harvesting||host.gathering?.Surface!=null;
        void GatherResponse(JsonObject body,JsonNode response){
            if(host.gathering is not {} gather || response.At("gather") is not {} data)
                throw new InvalidOperationException("Gathering is unavailable. Refresh the dungeon.");
            bool mine=data.Str("profession")=="mining";
            if(body.Str("action")=="finishHarvest"){
                if(data.At("reward") is not {} reward || reward.At("interactionScore")==null)
                    throw new InvalidOperationException("Missing gathering receipt.");
                gather.DungeonReward(mine,reward,data.Bool("isReplay"));
                return;
            }
            if(host.tradePrompt!=null || host.panels.Count>0)return;
            string profile=mine?"mining_pickaxe_strike_v1":"herbalism_sickle_sweep_v1";
            if(data.Str("interactionType")!=profile || data.Str("interactionSessionId")=="" ||
                data.Int("requiredStrokeCount")!=3 || data.Int("harvestIndex",-1)<0)
                throw new InvalidOperationException("Unsupported gathering interaction.");
            gather.Work(mine,evidence=>{
                if(!Current||waiting||fighting||leaving||host.CombatOwnsInput)return;
                moves.Clear();
                var finish=body.DeepClone().AsObject();
                finish["action"]="finishHarvest";
                finish["interactionEvidence"]=evidence.DeepClone();
                finish["interactionSessionId"]=data.Str("interactionSessionId");
                finish["harvestIndex"]=data.Int("harvestIndex");
                priority=finish;harvesting=true;Dispatch();
            });
        }
        readonly MainWindow host;
        readonly GameApi client;
        readonly JsonNode initial;
        internal readonly DungeonMap Map;
        internal readonly JsonNode Instance;
        IndoorView view=null!;
        readonly Queue<JsonObject> moves=new();
        JsonObject? priority;
        bool busy,waiting,failed,leaving,fighting,firstTick=true;
        string returnedSession="";
        long observeAt,stepAt;
        internal Task Pending {get;private set;}=Task.CompletedTask;
        internal DungeonRun(MainWindow host,GameApi client,JsonNode data,string character,bool test=false){
            this.test=test;
            this.host=host;this.client=client;initial=data;
            Map=new(data.At("package")??throw new InvalidOperationException("This server did not supply a dungeon. Update the server and re-enter."));
            if((test||data.Str("layoutSha256")!="")&&!string.Equals(Map.Hash,data.Str("layoutSha256"),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Test Dungeon layout mismatch. Please re-enter.");
            Instance=new JsonObject{["instanceId"]=data.Str("runId"),["characterId"]=character,["role"]="tester",
                ["activeFloorPlanDefinitionKey"]=DungeonMap.Plan,["zoneKey"]="interior",["floorId"]="test_dungeon",
                ["zoneRevision"]=1,["stateVersion"]=1};
            CopyPosition(data);
            _=new IndoorMovement(Instance,true);
        }
        void CopyPosition(JsonNode state){
            foreach(var key in new[]{"positionXCm","positionYCm","facingDegrees","movementSequence"})
                Instance[key]=state.At(key)?.DeepClone();
        }
        internal void Attach(IndoorView room){
            view=room;
            view.SelectDungeon=Select;
            if(!host.preview)host.Dispatcher.BeginInvoke(new Action(()=>{
                if(!Current)return;
                var foot=view.Scene!.CameraAt(view.Local.Location,view.ActualWidth,view.ActualHeight).Screen(view.Local.Location);
                var center=foot-new Vector(0,144*.2);
                host.audio.Play("TELEPORT");host.worldFeedback?.Show("ASTRAL",center,false);host.worldFeedback?.Show("HEALING",center,false,delay:180);
            }),System.Windows.Threading.DispatcherPriority.Loaded);
            ApplyMap(initial);ApplyRoster(initial);waiting=initial.Bool("encounterInProgress");
            stepAt=Environment.TickCount64;
            observeAt=stepAt+(initial.At("combat")!=null||initial.Bool("completed")?0:650);
        }
        bool Current=>host.run==this&&host.indoor==view&&host.worldLifetime!=null;
        JsonObject Body(string action)=>new(){["action"]=action,["runId"]=view.Local.Id,["layoutSha256"]=Map.Hash};
        HashSet<string> visibleAssistants=new(StringComparer.OrdinalIgnoreCase);
        internal bool ShowPartyMember(JsonNode member)=>test||!member.Str("memberKind").Equals("party_assistant",StringComparison.OrdinalIgnoreCase)||
            visibleAssistants.Contains(member.Str("characterId"));
        internal JsonNode? Journal {get;private set;}
        internal JsonNode? WorldTasks {get;private set;}
        internal static string Steps(JsonNode? quest)=>string.Join("\n",quest.Rows("steps").Select(s=>
            $"{s.Int("progress")}/{s.Int("required")}  {s.Str("label")}"));
        internal JsonNode Project(JsonNode q){
            if(q==Journal||q.Str("status")=="claimed"||WorldTasks is not JsonArray rows)return q;
            var detail=rows.FirstOrDefault(t=>t.Str("id")==QuestSnapshot.Key(q));
            if(detail==null||detail.Int("progress")<q.Int("progressCurrent"))return q;
            var copy=q.DeepClone();
            copy["progressCurrent"]=detail.Int("progress");
            copy["progressRequired"]=detail.Int("required");
            copy["progressText"]=Steps(detail);
            copy["target"]=new JsonObject{["kind"]="dungeon_tasks"};
            copy["status"]=detail.Bool("ready")?"completed":"active";
            copy["canTurnIn"]=detail.Bool("ready");
            return copy;
        }
        internal IEnumerable<JsonNode> Tracked(QuestSnapshot? world){
            if(Journal is {} page && QuestSnapshot.IsOpen(page))yield return page;
            if(WorldTasks is JsonArray rows)
            foreach(var task in rows.OfType<JsonNode>()){
                var current=world?.All.FirstOrDefault(q=>QuestSnapshot.Key(q)==task.Str("id"));
                if(!(current?.Bool("isTracked")??task.Bool("tracked",true)))continue;
                yield return Project(current??new JsonObject{["objectiveDefinitionKey"]=task.Str("id"),["title"]=task.Str("name")});
            }
        }
        JsonNode? Objective(JsonNode state){
            var q=state.At("quest");
            if(!state.Bool("questAccepted")||q==null||string.IsNullOrWhiteSpace(q.Str("id")))return null;
            var npc=Map.Objects.FirstOrDefault(o=>o.Str("contentId")==q.Str("offerNpcId"));
            bool done=state.Bool("questTurnedIn"),ready=!done&&q.Int("progress")>=q.Int("required");
            return new JsonObject{
                ["objectiveDefinitionKey"]=q.Str("id"),["title"]=q.Str("name"),["description"]=q.Str("description"),["category"]="dungeon_quest",
                ["status"]=done?"claimed":ready?"completed":"active",["canTurnIn"]=ready,["canClaim"]=false,["isTracked"]=false,
                ["progressCurrent"]=q.Int("progress"),["progressRequired"]=q.Int("required"),
                ["progressText"]=Steps(q) is {Length:>0} lines?lines:$"{q.Int("progress")} / {q.Int("required")}",
                ["target"]=new JsonObject{["kind"]="dungeon_tasks"},
                ["npcTurnIn"]=new JsonObject{["grantDisplayName"]=npc.Str("name"),["turnInDisplayName"]=npc.Str("name")}
            };
        }
        // Android's staff run draws the selected player's own summoned assistants
        // from party updates. Finder groups instead receive run-specific rosters.
        internal void SyncTestParty(JsonNode? state){
            if(!test||view==null||!Current||state==null)return;
            var roster=state.At("party").Rows("members").Where(m=>
                m.Str("memberKind")=="party_assistant"&&m.Str("assistantSummonerCharacterId").Equals(view.Local.Character,StringComparison.OrdinalIgnoreCase));
            view.ApplyDungeon(new JsonObject{["assistants"]=new JsonArray(roster.Select(m=>m.DeepClone()).ToArray())});
        }
        bool ApplyMap(JsonNode data){
            UpdateRelease(data.At("release"));
            var prior=Map.Survey.At("reward");
            var reward=data.At("exploration").At("reward");
            if(reward.At("notice") is JsonObject notice && notice.Str("id")!=prior.At("notice").Str("id"))
                host.ShowInteractionNotice(notice.Str("text"));
            if(reward.At("offer") is JsonObject offer && offer.Str("id")!=prior.At("offer").Str("id"))
                host.ShowInteractionNotice($"Location · Roll or pass on {offer.Str("itemName")} ({offer.Int("seconds")}s)");
            var warped=Map.ApplySurvey(data.At("exploration"),s=>host.audio.Play(s));
            if(warped){moves.Clear();view.ResetTrails();host.audio.Play("TELEPORT");}
            if(!host.CombatOwnsInput)host.audio.Music(Map.Track);
            return warped;
        }
        void ApplyRoster(JsonNode data){
            var quest=Objective(data);
            var missions=data.At("dungeonQuests");
            if(!JsonNode.DeepEquals(Journal,quest)||!JsonNode.DeepEquals(WorldTasks,missions)){
                Journal=quest;WorldTasks=missions?.DeepClone();
                host.RenderTracker();host.RenderQuestLog();
            }
            if(test){
                view.ApplyDungeon(data,partyFromRun:false);
                SyncTestParty(host.partyState);
                return;
            }
            view.ApplyDungeon(data);
            if(visibleAssistants.SetEquals(view.AssistantIds))return;
            visibleAssistants=new(view.AssistantIds,StringComparer.OrdinalIgnoreCase);
            host.RenderPartyHud();
            if(!host.preview){
                host.nextSocialRefresh=DateTime.MinValue;
                host.mercs?.Sync();
            }
        }
        internal void RefreshGroup()=>observeAt=0;
        internal void Tick(Vector direction){
            if(!Current||InHarvest||host.CombatOwnsInput||fighting||failed||host.panels.ContainsKey("NPC")||leaving||host.changingRoom)return;
            if(dialogueOpen){
                dialogueOpen=false;waiting=true;Command("state");return;
            }
            if(firstTick){
                firstTick=false;
                if(initial.Bool("completed")){Command("leave");return;}
                if(initial.At("combat") is {} combat){Pending=LaunchInitial(combat,host.worldLifetime!.Token);return;}
            }
            long now=Environment.TickCount64;
            host.RefreshStatus();
            if(now-stepAt>=100&&moves.Count<5&&!waiting&&priority==null){
                int elapsed=(int)Math.Min(250,now-stepAt);stepAt=now;
                if(direction.LengthSquared>0)direction.Normalize();
                if(view.Local.Move(view.Scene!,direction,elapsed)!=null){
                    var move=Body("move");
                    move["directionX"]=direction.X;move["directionY"]=direction.Y;
                    move["elapsedMs"]=view.Local.Walking?elapsed:0;move["sequence"]=view.Local.Sequence;
                    moves.Enqueue(move);
                }
            }
            if((!test||initial.At("exploration")!=null||initial.At("release")!=null||waiting)&&!busy&&moves.Count==0&&priority==null&&now>=observeAt){
                priority=Body("state");if(!test||initial.At("exploration")!=null||initial.At("release")!=null)priority["observe"]=true;observeAt=now+650;
            }
            Dispatch();view.InvalidateVisual();
        }
        internal void Command(string action,string? id=null){
            if(!Current||InHarvest||host.CombatOwnsInput||fighting||leaving)return;
            if(!host.panels.ContainsKey("NPC"))dialogueOpen=false;
            leaving=action=="leave";
            moves.Clear();priority=Body(action);
            if(action=="beginHarvest"){
                harvesting=true;
                priority["clientActionId"]=Guid.NewGuid().ToString();
            }
            if(id!=null)priority["targetId"]=id;
            view.Local.Walking=false;
            Dispatch();
        }
        void Dispatch(){
            if(!Current||busy||fighting||host.CombatOwnsInput||priority==null&&moves.Count==0)return;
            var body=priority??moves.Dequeue();priority=null;
            Pending=Send(body,host.worldLifetime!.Token);
        }
        async Task Send(JsonObject body,CancellationToken ct){
            busy=true;
            string action=body.Str("action");
            try{
                JsonNode data;
                try { data=await client.PostAsync(test?TestPath:Path,body,ct); }
                catch(System.Net.Http.HttpRequestException) when(action=="finishHarvest"&&Current&&!ct.IsCancellationRequested){
                    data=await client.PostAsync(test?TestPath:Path,body,ct);
                }
                if(action is "beginHarvest" or "finishHarvest")harvesting=false;
                if(!Current)return;
                if(action=="leave"){await host.EnterWorldAsync(host.preview);return;}
                if(leaving)return;
                if(data.Str("runId",view.Local.Id)!=view.Local.Id)throw new InvalidOperationException("Dungeon run changed.");
                failed=false;waiting=data.Bool("encounterInProgress");
                bool warped=ApplyMap(data);ApplyRoster(data);
                if(warped||!body.Bool("observe")||data.At("combat")!=null){
                    CopyPosition(data);
                    Instance["stateVersion"]=view.Local.Version+1;
                    if(!view.Local.Accept(Instance,warped||action!="move"||body.Int("elapsedMs")==0||data.At("combat")!=null))
                        throw new InvalidOperationException("Dungeon position is out of date. Refresh the run.");
                }
                if(waiting){moves.Clear();view.Local.Walking=false;}
                if(data.Bool("completed"))Command("leave");
                else if(data.At("combat") is {} combat)await Launch(combat,ct);
                else if(!waiting && action is ("beginHarvest" or "finishHarvest"))GatherResponse(body,data);
                else if(action is "talk" or "acceptQuest" or "turnInQuest")Dialogue(data,body.Str("targetId"),landing);
            }catch(Exception ex){
                if(!Current)return;
                if(action is "beginHarvest" or "finishHarvest")harvesting=false;
                if(leaving&&action!="leave")return;
                leaving=false;moves.Clear();
                if(action is "state" or "move"||failed){
                    failed=true;view.Local.Walking=false;
                    host.TradeQuestion("ui1332",()=>Command("state"),Map.Name,ex.Message,doc:"AdventurePrompts.editor.json",cancel:()=>Command("leave"));
                    host.promptDismissed=()=>{if(failed&&Current&&!busy&&!leaving)failed=false;};

                }else host.ShowInteractionNotice(ex.Message);
            }finally{
                busy=false;
                if(Current)Dispatch();
            }
        }
        internal void Resume(string sessionId){
            if(!Current)return;
            returnedSession=sessionId;fighting=false;waiting=true;
            host.nextSocialRefresh=DateTime.MinValue;
            if(!host.preview)_=host.RefreshSocialStateAsync(true);
            stepAt=Environment.TickCount64;observeAt=stepAt+650;
            Command("state");
        }
        async Task LaunchInitial(JsonNode combat,CancellationToken ct){
            try{await Launch(combat,ct);}
            catch(Exception){if(Current&&!ct.IsCancellationRequested)Command("state");}
        }
        internal static async Task<JsonNode> Resolve(GameApi client,JsonNode combat,string character,CancellationToken ct){
            var id=combat.Str("combatSessionId");var encounter=combat.Str("encounterId");
            if(id==""||encounter=="")throw new InvalidOperationException("Missing dungeon encounter.");
            JsonNode? Match(JsonNode reply){
                var s=CombatApi.Snapshot(reply);
                return s.Str("combatSessionId")==id&&s.Str("encounterId").Equals(encounter,StringComparison.OrdinalIgnoreCase)&&
                    CombatApi.CanAccept(null,s,character)?s:null;
            }
            try{if(Match(await client.GetAsync(CombatApi.Path(id),ct)) is {} direct)return direct;}
            catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
            catch(Exception){ /* Android falls back to acknowledging the encounter. */ }
            try{
                var ack=await client.PostAsync("/api/game/encounters/"+Uri.EscapeDataString(encounter)+"/acknowledge",new{},ct);
                if(Match(ack) is {} accepted)return accepted;
            }catch(ApiException ex)when(CombatApi.TerminalError(ex.Code)){}
            return Match(await client.GetAsync("/api/game/combat/sessions/active",ct))??
                throw new InvalidOperationException("Waiting for dungeon combat.");
        }
        async Task Launch(JsonNode combat,CancellationToken ct){
            waiting=true;moves.Clear();priority=null;view.Local.Walking=false;host.held.Clear();
            if(returnedSession!=""&&combat.Str("combatSessionId")==returnedSession){
                waiting=combat.Parent.Bool("encounterInProgress");return;
            }
            fighting=true;host.combatStarting=true;
            try{
                var session=await Resolve(client,combat,host.MyCharacterId,ct);
                if(!Current||ct.IsCancellationRequested)return;
                host.combatSpawn=combat.Str("spawnId");
                await host.OpenCombatAsync(session,host.worldGeneration,ct);
            }finally{
                if(Current){host.combatStarting=false;fighting=host.combatOverlay!=null;}
            }
        }
        void Select(JsonNode spawn){
            if(!Current||waiting||leaving||failed||host.tradePrompt!=null||host.CombatOwnsInput||host.panels.ContainsKey("NPC"))return;
            var id=spawn.Str("id");
            if(spawn.Int("kind")==1){Converse(id,null,true,null);return;}
            host.TradeQuestion("ui1313",()=>Command("engage",id),$"{spawn.Str("name")} · Level {spawn.Int("level")}","",doc:"AdventurePrompts.editor.json");
        }
        bool landing;
        internal void Converse(string id,string? choice,bool first,string? objective){
            if(priority!=null||leaving||!Current)return;
            if(!Map.Objects.Any(o=>o.Str("id")==id&&o.Int("kind")==1))return;
            string action=choice switch{null=>"talk","dungeon_accept_quest"=>"acceptQuest","dungeon_turn_in_quest"=>"turnInQuest",_=>""};
            if(action=="")return;
            landing=first;Command(action,id);
        }
        void Dialogue(JsonNode state,string id,bool first){
            var npc=Map.Objects.Single(n=>n.Str("id")==id);
            var record=Map.Content[npc.Str("contentId")];
            var q=state.At("quest");
            bool accepted=state.Bool("questAccepted"),done=state.Bool("questTurnedIn"),ready=accepted&&!done&&q.Int("progress")>=q.Int("required");
            if(!host.panels.ContainsKey("NPC"))host.OpenPanel("NPC");
            host.held.Clear();
            host.npcTarget=new(npc.Str("name"),default,"npc",id,record.At("appearance"),Npc:new(record.Str("role"),record.Str("description"),Map.Tile*.015,true,false,""));
            string greeting=record.Str("greeting");
            var response=new JsonObject{["isLanding"]=first,["speakerText"]=first?(string.IsNullOrWhiteSpace(greeting)?"Greetings, traveller.":greeting):done?"Quest complete.":q.Str("description")};
            if(q!=null&&q.Str("offerNpcId")==record.Str("id")){
                if(!first&&!done&&Steps(q) is {Length:>0} lines)response["speakerText"]=q.Str("description")+"\n"+lines;
                host.npcObjective=first?null:q.Str("id");
                var summary=new JsonObject{["objectiveKey"]=q.Str("id"),["title"]=q.Str("name"),["progressCurrent"]=q.Int("progress"),["progressRequired"]=q.Int("required"),
                    ["ready"]=ready,["status"]=done?"claimed":ready?"completed":accepted?"active":"available"};
                if(first&&!done)response[accepted?"activeQuests":"availableQuests"]=new JsonArray(summary);
                if(!first){
                    if(accepted)response["objective"]=summary;
                    if(!accepted||ready)response["choices"]=new JsonArray(new JsonObject{["id"]=ready?"dungeon_turn_in_quest":"dungeon_accept_quest",["label"]=ready?"Turn In Quest":"Accept Quest"});
                }
            }
            dialogueOpen=true;moves.Clear();view.Local.Walking=false;
            host.RenderNpcTalk(response);
        }
    }
}
