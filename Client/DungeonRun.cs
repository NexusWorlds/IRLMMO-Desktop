using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    DungeonRun? run;
    string? DungeonEntryBlock =>
        InProcedural||run!=null ? "Leave your current dungeon first." :
        AtBoss ? "Leave the world boss staging area first." :
        changingRoom||changingFloor ? "A room change is already in progress." :
        CombatOwnsInput ? "Finish combat before entering a dungeon." :
        housingBusy||bank?.Busy==true||indoor?.Editing==true ? "Finish your housing or bank action first." :
        tetherBusy||villageBusy ? "Finish the current travel action first." :
        gameplayBusy||tradeWriting||npcBusy||lanternDialog!=null ? "Finish the current action before entering a dungeon." :
        assistantBusy ? "Wait for the AI party update before entering a dungeon." : null;
    bool CanEnterRun=>DungeonEntryBlock==null;
    async Task EnterRun(GameApi client,string id,CancellationToken token){
        if(!CanEnterRun||token.IsCancellationRequested)return;
        changingRoom=true;held.Clear();SetVoice("release");
        bool left=false;
        try{
            if(voice!=null)await LeaveVoice();
            if(indoor!=null){await client.PostAsync("/api/game/home/leave",new{},token);left=true;}
            var data=await client.PostAsync(DungeonRun.Path,DungeonRun.Entry(id),token);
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
        readonly DungeonGatherRecovery recovery;
        bool InHarvest=>harvesting||host.gathering?.Surface!=null;
        void GatherResponse(JsonObject body,JsonNode response){
            if(host.gathering is not {} gather || response.At("gather") is not {} data)
                throw new InvalidOperationException("Gathering is unavailable. Refresh the dungeon.");
            bool mine=data.Str("profession")=="mining";
            if(body.Str("action")=="finishHarvest"){
                if(!data.Bool("success") || data.At("reward") is not {} reward || reward.At("interactionScore")==null || data.Str("profession") is not ("mining" or "herbalism"))
                    throw new InvalidOperationException("Missing gathering receipt.");
                recovery.Complete(body);
                gather.DungeonReward(mine,reward,data.Bool("isReplay")||recovery.Recovering);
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
                if(!recovery.Save(finish)){
                    host.ShowInteractionNotice("Unable to save the harvest. Nothing was submitted. Re-enter the dungeon to check recovery.");
                    return;
                }
                priority=finish;harvesting=true;Dispatch();
            });
        }
        readonly MainWindow host;
        readonly GameApi client;
        internal static object Entry(string id)=>new{action="enter",runId=id,layoutSha256="",mapLinks=1};
        internal static bool Reload(JsonNode state,string id,string action)=>
            action!="leave"&&id!=""&&state.Bool("mapChanged")&&state.Str("runId")==id;
        readonly JsonNode initial;
        internal DungeonStory? StoryPlayback=>story;
        DungeonStory? story;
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
            recovery=new(client.BaseUri,client.UserId,character,data.Str("runId"),Map.Hash,test,host.preview);
            CopyPosition(data);
            _=new IndoorMovement(Instance,true);
        }
        void CopyPosition(JsonNode state){
            foreach(var key in new[]{"positionXCm","positionYCm","facingDegrees","movementSequence"})
                Instance[key]=state.At(key)?.DeepClone();
        }
        internal void Attach(IndoorView room){
            view=room;
            view.SyncDungeonLooks(host.partyState);
            view.SelectDungeon=Select;
            if(!host.preview)host.Dispatcher.BeginInvoke(new Action(()=>{
                if(!Current)return;
                var center=view.ProjectPlayer(144*.2);
                host.audio.Play("TELEPORT");host.worldFeedback?.Show("ASTRAL",center,false);host.worldFeedback?.Show("HEALING",center,false,delay:180);
            }),System.Windows.Threading.DispatcherPriority.Loaded);
            Map.RestoreStoryPresentation(host.catalog);
            story=DungeonStory.Create(host,Map.StoryMap,point=>Map.StoryGoal=point,()=>Command("leave"));
            view.StoryGuide=story?.Follower;
            view.StoryEscort=story?.Escort;
            ApplyMap(initial);ApplyRoster(initial);waiting=initial.Bool("encounterInProgress");
            stepAt=Environment.TickCount64;
            observeAt=stepAt+(initial.At("combat")!=null||initial.Bool("completed")?0:650);
        }
        internal bool FinderActive {get; private set;}
        bool Current=>host.run==this&&host.indoor==view&&host.worldLifetime!=null;
        JsonObject Body(string action)=>new(){["action"]=action,["runId"]=view.Local.Id,["layoutSha256"]=Map.Hash,
            ["mapLinks"]=1,["mapToken"]=initial.Str("mapToken")};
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
        internal void SyncParty(JsonNode? state){
            if(view==null||!Current||state==null)return;
            view.SyncDungeonLooks(state);
            if(!test)return;
            var roster=state.At("party").Rows("members").Where(m=>
                m.Str("memberKind")=="party_assistant"&&m.Str("assistantSummonerCharacterId").Equals(view.Local.Character,StringComparison.OrdinalIgnoreCase));
            view.ApplyDungeon(new JsonObject{["assistants"]=new JsonArray(roster.Select(m=>m.DeepClone()).ToArray())});
        }
        internal const string MarshalId="adventure.frostlight_bellrunner.nell";
        static readonly Lazy<JsonNode> Guide=new(()=>JsonNode.Parse(ClientData.Text("SnowgroundsGuide.json"))!);
        bool clearSeen;
        void UpdateStory(JsonNode data){
            if(!clearSeen&&data.Str("clearNotice") is {Length:>0}){
                clearSeen=true;
                host.nextGoldRefresh=DateTime.MinValue;
                story??=DungeonStory.Receipt(host,()=>Command("leave"));
            }
            story?.Update(data);
        }
        bool ApplyMap(JsonNode data){
            Map.Project.Update(data.At("project"));
            UpdateRelease(data.At("release"));
            if(story==null&&!string.IsNullOrWhiteSpace(data.Str("storyNotice")))host.ShowInteractionNotice(data.Str("storyNotice"));
            var prior=Map.Survey.At("reward");
            var reward=data.At("exploration").At("reward");
            if(reward.At("notice") is JsonObject notice && notice.Str("text")!=data.Str("clearNotice") && notice.Str("id")!=prior.At("notice").Str("id"))
                host.ShowInteractionNotice(notice.Str("text"));
            if(reward.At("offer") is JsonObject offer && offer.Str("id")!=prior.At("offer").Str("id"))
                host.ShowInteractionNotice($"Dungeon · Roll or pass on {offer.Str("itemName")} ({offer.Int("seconds")}s)");
            var oldMarkers=Map.Markers;
            UpdateStory(data);
            if(story?.Showing==true){moves.Clear();view.Local.Walking=false;}
            var warped=Map.ApplySurvey(data.At("exploration"),s=>host.audio.Play(s),DungeonMap.OffDuty(data));
            if(string.IsNullOrWhiteSpace(data.Str("storyNotice")) &&
                Map.Markers.FirstOrDefault(m=>m.Int("kind")==3 && m.Bool("opening") &&
                    oldMarkers.Any(old=>old.Str("id")==m.Str("id")&&!old.Bool("opening"))) is {} pulled)
                host.ShowInteractionNotice(Map.Interactions.Hint(pulled,Map.Markers));
            if(warped){stepAt=Environment.TickCount64;moves.Clear();view.ResetTrails();host.audio.Play("TELEPORT");}
            if(!host.CombatOwnsInput)host.audio.Music(Map.Track);
            return warped;
        }
        void ApplyRoster(JsonNode data){
            SyncPatrols(data);
            var quest=Objective(data);
            var missions=data.At("dungeonQuests");
            if(!JsonNode.DeepEquals(Journal,quest)||!JsonNode.DeepEquals(WorldTasks,missions)){
                Journal=quest;WorldTasks=missions?.DeepClone();
                host.RenderTracker();host.RenderQuestLog();
            }
            if(test){
                view.ApplyDungeon(data,partyFromRun:false);
                SyncParty(host.partyState);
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
            KeepConversation();
            if(story?.Showing==true){direction=default;if(story.Finished)return;}
            if(Current&&Map.Project.Focus!=null){view.InvalidateVisual();direction=default;}
            if(Current&&Map.Project.Watching!=null){
                Map.Project.Tick(host.IsActive&&view.IsVisible&&!fighting&&host.arena==null&&host.tradePrompt==null,()=>host.audio.Play("TELEPORT"),id=>{
                    if(waiting||leaving||priority!=null||busy||InHarvest||host.CombatOwnsInput||fighting||failed)return false;
                    Command("projectSeen",id);return true;
                });
                view.InvalidateVisual();
                if(Map.Project.Watching!=null)direction=default;
            }
            if(host.arena!=null||!Current||InHarvest||host.CombatOwnsInput||fighting||failed||host.panels.ContainsKey("NPC")||leaving||host.changingRoom){
                stepAt=Environment.TickCount64;return;
            }
            if(dialogueOpen){
                dialogueOpen=false;waiting=true;Command("state");return;
            }
            if(firstTick){
                firstTick=false;
                if(initial.Bool("completed")){if(story?.Showing!=true)Command("leave");return;}
                if(initial.At("combat") is {} combat){Pending=LaunchInitial(combat,host.worldLifetime!.Token);return;}
            }
            long now=Environment.TickCount64;
            host.RefreshStatus();
            if(!busy&&!waiting&&priority==null&&moves.Count==0&&host.panels.Count==0&&host.tradePrompt==null&&
               recovery.Take(now) is {} retry){
                ResumeHarvest(retry);return;
            }
            int elapsed=IndoorMovement.Sample(ref stepAt,now,moves.Count>=IndoorMovement.QueueLimit||waiting||priority!=null);
            if(elapsed>0){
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
        void ResumeHarvest(JsonObject retry){
            moves.Clear();view.Local.Walking=false;
            harvesting=true;priority=retry;Dispatch();
        }
        internal void Command(string action,string? id=null,string? marketChoice=null,string? objectiveKey=null){
            if(!Current||InHarvest||host.CombatOwnsInput||fighting||leaving)return;
            if(!host.panels.ContainsKey("NPC"))dialogueOpen=false;
            if(action=="beginHarvest"){
                if(recovery.Blocked){host.ShowInteractionNotice("Harvest storage unavailable. Re-enter this run before gathering.");return;}
                if(recovery.Take(Environment.TickCount64,true) is {} retry){
                    host.ShowInteractionNotice("Checking your previous harvest…");
                    ResumeHarvest(retry);return;
                }
            }
            leaving=action=="leave";
            moves.Clear();priority=Body(action);
            if(leaving&&story?.Acknowledged!=true)priority["reviewClear"]=true;
            if(action=="project")priority["clientActionId"]=Guid.NewGuid().ToString();
            if(!string.IsNullOrEmpty(objectiveKey))priority["objectiveKey"]=objectiveKey;
            if(marketChoice?.StartsWith("winter:",StringComparison.Ordinal)==true)priority["marketCurrencies"]=true;
            if(marketChoice!=null)
                priority[marketChoice.StartsWith("snow:",StringComparison.Ordinal)||marketChoice.StartsWith("finder:",StringComparison.Ordinal)?"guideChoice":"marketChoice"]=marketChoice;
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
            string guideChoice=body.Str("guideChoice");
            body.Remove("guideChoice"); // All marshal pages use an ordinary, range-checked talk.
            try{
                JsonNode data;
                try { data=await client.PostAsync(test?TestPath:Path,body,ct); }
                catch(System.Net.Http.HttpRequestException) when((action=="project"||action=="finishHarvest")&&!recovery.Recovering&&Current&&!ct.IsCancellationRequested){
                    data=await client.PostAsync(test?TestPath:Path,body,ct);
                }
                if(action is "beginHarvest" or "finishHarvest")harvesting=false;
                if(!Current)return;
                if(!test&&data.Bool("finderPending"))FinderActive=true;
                string transfer=data.At("travel").Str("runId");
                if(!test&&transfer!=""&&transfer!=view.Local.Id){
                    moves.Clear();priority=null;host.held.Clear();view.Local.Walking=false;
                    failed=true;
                    var destination=await client.PostAsync(Path,Entry(transfer),ct);
                    if(!Current||ct.IsCancellationRequested)return;
                    if(destination.Str("runId")!=transfer)throw new InvalidOperationException("Dungeon assignment changed.");
                    var owner=host.MyCharacterId;
                    var next=await Task.Run(()=>new DungeonRun(host,client,destination,owner),ct);
                    if(Current&&!ct.IsCancellationRequested)await host.EnterWorldAsync(host.preview,dungeon:next);
                    return;
                }
                if(action=="leave"&&data.Bool("reviewClear")){
                    leaving=false;UpdateStory(data);return;
                }
                if(action=="leave"){await host.EnterWorldAsync(host.preview);return;}
                if(leaving)return;
                if(data.Str("runId",view.Local.Id)!=view.Local.Id)throw new InvalidOperationException("Dungeon run changed.");
                if(!test&&Reload(data,view.Local.Id,action)){
                    moves.Clear();priority=null;host.held.Clear();view.Local.Walking=false;
                    failed=true;
                    var destination=await client.PostAsync(Path,Entry(view.Local.Id),ct);
                    if(!Current||ct.IsCancellationRequested)return;
                    if(destination.Str("runId")!=view.Local.Id)throw new InvalidOperationException("Dungeon assignment changed.");
                    var owner=host.MyCharacterId;
                    var next=await Task.Run(()=>new DungeonRun(host,client,destination,owner),ct);
                    if(Current&&!ct.IsCancellationRequested)await host.EnterWorldAsync(host.preview,dungeon:next);
                    return;
                }
                failed=false;waiting=data.Bool("encounterInProgress");
                bool warped=ApplyMap(data);ApplyRoster(data);
                if(warped||!body.Bool("observe")||data.At("combat")!=null){
                    CopyPosition(data);
                    Instance["stateVersion"]=view.Local.Version+1;
                    if(!view.Local.Accept(Instance,warped||action!="move"||body.Int("elapsedMs")==0||data.At("combat")!=null,relocated:warped))
                        throw new InvalidOperationException("Dungeon position is out of date. Refresh the run.");
                }
                if(action=="finishHarvest" && (waiting || data.At("combat")!=null || data.Bool("completed")))recovery.Defer(Environment.TickCount64);
                if(waiting){moves.Clear();view.Local.Walking=false;}
                if(data.Bool("completed")){if(story?.Showing!=true)Command("leave");}
                else if(data.At("combat") is {} combat)await Launch(combat,ct);
                else if(!waiting&&action=="project"&&data.At("projectBook") is {} book){
                    host.nextGoldRefresh=DateTime.MinValue;
                    if(book.Int("tab")==2&&book.At("reveal") is JsonArray{Count:>0}){
                        Map.Project.FocusStart=Environment.TickCount64;
                        Map.Project.Focus=book.At("festival");
                        try{await Task.Delay(830,ct);}finally{Map.Project.Focus=null;view.InvalidateVisual();}
                        if(!Current||fighting||leaving)return;
                    }
                    if(host.tradePrompt==null)new ProjectSheet(host,book,cmd=>Command("project",cmd)).Show(book.Int("tab"));
                }
                else if(!waiting && action is ("beginHarvest" or "finishHarvest"))GatherResponse(body,data);
                else if(action is "talk" or "acceptQuest" or "turnInQuest")Dialogue(data,body.Str("targetId"),landing,guideChoice.Length>0?guideChoice:body.Str("marketChoice"));
            }catch(Exception ex){
                if(!Current)return;
                if(action is "beginHarvest" or "finishHarvest")harvesting=false;
                if(action=="finishHarvest"){
                    if(DungeonGatherRecovery.Rejected(ex))recovery.Complete(body);
                    else recovery.Defer(Environment.TickCount64);
                }
                if(leaving&&action!="leave")return;
                leaving=false;moves.Clear();
                if(action is "state" or "move"||failed){
                    failed=true;view.Local.Walking=false;
                    host.TradeQuestion("ui1332",()=>Command("state"),Map.Name,ex.Message,doc:"AdventurePrompts.editor.json",cancel:()=>Command("leave"));
                    host.promptDismissed=()=>{if(failed&&Current&&!busy&&!leaving)failed=false;};

                }else if((guideChoice.Length>0||body.At("marketChoice")!=null)&&host.panels.ContainsKey("NPC"))
                    host.NpcStatus(ex.Message,true);
                else host.ShowInteractionNotice(action=="finishHarvest"&&recovery.Pending?
                    "Harvest saved. Reconnect or tap a node to check the previous result.":ex.Message);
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
            if(story?.Showing==true)return;
            if(!Current||waiting||leaving||failed||host.tradePrompt!=null||host.CombatOwnsInput||host.panels.ContainsKey("NPC"))return;
            var id=spawn.Str("id");
            if(Map.Project.Focus!=null)return;
            if(id.StartsWith("@gift:",StringComparison.Ordinal)){if(priority==null&&!InHarvest&&Map.Project.Claim==id[6..])Command("project",id[6..]);return;}
            if(id=="@community"){if(priority==null&&!InHarvest)Command("project","open");return;}
            if(spawn.Int("kind")==5){
                if(Map.Interactions.Page(id,Map.Survey.At("here")) is {} key)host.OpenDungeonJournal(key);
                else host.ShowInteractionNotice("Move closer to read.");
                return;
            }
            if(spawn.Int("kind") is 3 or 4 or 7 or 9 or 10 or 11){
                if(InHarvest||priority!=null)return;
                var marker=Map.Markers.FirstOrDefault(m=>m.Str("id")==id&&(m.Int("kind")==3||!m.Bool("opening")));
                if(marker==null||spawn.Int("kind")==7&&!Map.Route(marker))return;
                if(marker.Int("kind")==4&&!marker.Bool("use")||marker.Int("kind")==3&&marker.Bool("opening"))
                    host.ShowInteractionNotice(Map.Interactions.Hint(marker,Map.Markers));
                else if(marker.Bool("locked"))host.ShowInteractionNotice("Locked. Requirements have not been met.");
                else if(!marker.Bool("use"))host.ShowInteractionNotice("Move closer to interact.");
                else Command(marker.Int("kind")==10?"beginHarvest":"use",id);
                return;
            }
            if(spawn.Int("kind")==1){Converse(id,null,true,null);return;}
            var assist=spawn.Bool("adventureAssist");
            host.TradeQuestion("ui1313",()=>Command(assist?"assist":"engage",id),$"{spawn.Str("name")} · Level {spawn.Int("level")}",spawn.Str("eventDetail"),doc:"AdventurePrompts.editor.json",positive:assist?"Assist":null);
        }
        internal void Shop(WorldActor actor,string choice){
            if(!Current||leaving||InHarvest||fighting||host.CombatOwnsInput||priority!=null||
                host.npcTarget!=actor||!host.panels.ContainsKey("NPC")||!dialogueOpen)return;
            host.NpcStatus(choice=="winter:shop"?"Loading shop.":"Confirming purchase.");
            landing=true;
            Command("talk",actor.Id,choice);
        }
        bool landing;
        string marshalSpawn="";
        internal void Converse(string id,string? choice,bool first,string? objective){
            if(priority!=null||leaving||!Current)return;
            if(!Map.Objects.Any(o=>o.Str("id")==id&&o.Int("kind")==1))return;
            if(choice?.StartsWith("snow:",StringComparison.Ordinal)==true||choice?.StartsWith("finder:",StringComparison.Ordinal)==true){
                if(test||marshalSpawn!=id||!dialogueOpen||host.npcTarget?.Id!=id||!host.panels.ContainsKey("NPC"))return;
                landing=false;Command("talk",id,choice);return;
            }
            if(choice?.StartsWith("winter:",StringComparison.Ordinal)==true){landing=true;Command("talk",id,choice);return;}
            string action=choice switch{null=>"talk","dungeon_accept_quest"=>"acceptQuest","dungeon_turn_in_quest"=>"turnInQuest",_=>""};
            if(action=="")return;
            landing=first;Command(action,id,objectiveKey:objective);
        }
        void Dialogue(JsonNode state,string id,bool first,string choice){
            if(choice=="winter:shop"||choice.StartsWith("winter:order:",StringComparison.Ordinal)){
                host.nextGoldRefresh=DateTime.MinValue;
                if(host.npcTarget is not {} actor||actor.Id!=id||!host.panels.ContainsKey("NPC"))return;
                var page=state.At("market");
                if(page.At("catalogue") is not {} cat||cat.At("tokenBalance")==null||
                    cat.Str("npcDefinitionId")!=Map.Objects.Single(n=>n.Str("id")==id).Str("contentId")){
                    host.NpcStatus(page.Str("text","The market is unavailable."),true);
                    return;
                }
                host.RenderVendor(actor,cat,false,cat.Str("notice"));
                if(choice!="winter:shop" && host.panels.TryGetValue("Inventory",out var frame))
                    _=host.PopulatePanelAsync("Inventory",host.panelHosts["Inventory"],frame);
                return;
            }
            var npc=Map.Objects.Single(n=>n.Str("id")==id);
            var record=Map.Content[npc.Str("contentId")];
            var service=state.At("arenaService");
            bool configured=!test&&service!=null&&service.Str("spawn")==id&&service.Str("npc")==record.Str("id");
            bool marshal=configured||(!test&&!state.Bool("arenaCatalogue")&&Map.FestivalVillage&&record.Str("id")==MarshalId);
            bool guideChoice=choice.StartsWith("snow:",StringComparison.Ordinal);
            var offer=state.At("finderService");
            bool hasService=!test&&offer!=null&&offer.Str("spawn")==id&&offer.Str("npc")==record.Str("id");
            bool finderChoice=choice.StartsWith("finder:",StringComparison.Ordinal);
            if(!guideChoice&&!finderChoice)marshalSpawn=marshal||hasService?id:"";
            if((guideChoice||finderChoice)&&
               (marshalSpawn!=id||!dialogueOpen||host.npcTarget?.Id!=id||!host.panels.ContainsKey("NPC")))return;
            var selected=state.At("selectedQuest");
            var q=selected??state.At("quest");
            bool accepted=selected?.Bool("accepted")??state.Bool("questAccepted"),done=selected?.Bool("turnedIn")??state.Bool("questTurnedIn"),ready=accepted&&!done&&q.Int("progress")>=q.Int("required");
            if(!host.panels.ContainsKey("NPC"))host.OpenPanel("NPC");
            host.held.Clear();
            host.npcTarget=new(npc.Str("name"),default,"npc",id,record.At("appearance"),Npc:new(record.Str("role"),record.Str("description"),Map.Tile*.015,true,false,""));
            string greeting=record.Str("greeting");
            var response=new JsonObject{["isLanding"]=first,["speakerText"]=first?(string.IsNullOrWhiteSpace(greeting)?"Greetings, traveller.":greeting):done?q.Str("receipt","Quest complete."):q.Str("description")};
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
            if(first){
                host.npcObjective=null;
                foreach(var task in state.Rows("npcQuests").Where(t=>t.Str("offerNpcId")==record.Str("id")&&!t.Bool("turnedIn"))){
                    bool active=task.Bool("accepted"),finished=active&&task.Int("progress")>=task.Int("required",1);
                    string list=active?"activeQuests":"availableQuests";
                    var entries=response[list] as JsonArray;
                    if(entries==null)response[list]=entries=new JsonArray();
                    entries.Add(new JsonObject{["objectiveKey"]=task.Str("id"),["title"]=task.Str("name"),
                        ["progressCurrent"]=task.Int("progress"),["progressRequired"]=task.Int("required"),
                        ["ready"]=finished,["status"]=finished?"completed":active?"active":"available"});
                }
            }
            if(selected!=null && accepted && !host.preview){
                host.lastQuestRefresh=DateTime.MinValue;
                host.nextGoldRefresh=DateTime.MinValue;
                _=host.RefreshQuestsAsync(true);
            }
            if(npc.At("walkPath")!=null||npc.Bool("speaks")){talkingTo=id;renewAt=Environment.TickCount64+7000;}
            dialogueOpen=true;moves.Clear();view.Local.Walking=false;
            if(state.At("market") is {} market){
                response["speakerText"]=market.Str("text");
                response["canTrade"]=market.Bool("canTrade");
                if(!market.Bool("canTrade"))response["choices"]=market.At("choices")?.DeepClone();
                response["isLanding"]=true;
                host.nextGoldRefresh=DateTime.MinValue;
            }
            if(configured&&first&&!guideChoice){
                var options=response["choices"] as JsonArray;
                if(options==null)response["choices"]=options=new JsonArray();
                options.Add(new JsonObject{["id"]="snow:welcome",["label"]=service.Str("title")});
            }
            else if(guideChoice||marshal&&!configured){
                host.npcObjective=null;
                string key=!marshal||!state.Bool("arenaAvailable")||waiting||state.Bool("completed")?"closed":
                    choice.Length==0?"landing":choice;
                var page=Guide.Value.At(key);
                if(key=="snow:queue"&&page.Bool("openQueue")){
                    host.ClosePanel("NPC");
                    dialogueOpen=false;
                    host.OpenArena(state.At("arenaModes")?.AsArray().Select(x=>x!.GetValue<string>()).ToHashSet(),state.Str("arenaTitle"),configured?service.Str("id"):"",id);
                    return;
                }
                response=new JsonObject{
                    ["isLanding"]=choice.Length==0,["dialogueId"]=key,
                    ["speakerText"]=key switch {
                        "snow:welcome" when configured=>"Welcome to "+service.Str("title")+"! Want a quick lesson, or shall we find you a match?",
                        "snow:modes" when configured=>service.Bool("exhibition")
                            ?"Choose an available match in the lobby. Exhibition games award no tokens."
                            :"Choose an available match in the lobby. Earn Frostlight tokens by participating. Practice awards no tokens.",
                        "closed" when state.Bool("arenaCatalogue")=>"This arena is closed. Speak to the marshal again later.",
                        _=>page.Str("text",greeting)
                    },["choices"]=page.At("choices")?.DeepClone()
                };
            }
            if(finderChoice){
                host.npcObjective=null;
                string reason=hasService?offer.Str("reason"):"Speak to this guide again to check availability.";
                if(reason==""&&choice=="finder:queue"){
                    host.ClosePanel("NPC");
                    dialogueOpen=false;
                    FinderActive=true;
                    host.finder?.Service(offer!);
                    return;
                }
                response=new JsonObject{["isLanding"]=false,["dialogueId"]=choice,
                    ["speakerText"]=reason==""?offer.Str("introduction"):reason,
                    ["choices"]=reason==""?new JsonArray(new JsonObject{["id"]="finder:queue",["label"]="Find a group"}):new JsonArray()};
            }else if(first&&hasService){
                var options=response["choices"] as JsonArray;
                if(options==null)response["choices"]=options=new JsonArray();
                options.Add(new JsonObject{["id"]="finder:welcome",["label"]=offer.Str("title")});
            }
            host.RenderNpcTalk(response);
        }
    }
}
