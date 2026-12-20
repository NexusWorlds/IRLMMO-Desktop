using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private JsonNode? combatSnapshot,combatDefinitions,combatLearned,combatLoadout;private string pendingAllyAbility="";private HashSet<string> pendingAllyIds=[];private int allyGeneration;
    private CreatureActorInfo? encounterSource;
    private string combatSpawn="";
    private CombatView? combatView;private FrameworkElement? combatOverlay;private HubConnection? combatHub;
    private DispatcherTimer? combatTimer;private bool combatStarting,combatSending,combatPolling,combatConnecting,combatRecovered;
    private DateTime nextCombatPoll,nextCombatConnect,nextCombatRecovery;private string combatEnemy="",combatAlly="",combatMessage="";
    private CombatProgress combatProgress=new();
    private CombatJoinWatch? joinWatch;
    private readonly CombatClock combatClock=new();private DateTime combatMessageUntil;
    private bool CombatOwnsInput=>training!=null||combatStarting||combatOverlay!=null;
    private async Task BeginCreatureCombatAsync(WorldActor creature,bool assist)
    {
        if(AtBoss||tetherBusy||tetherMoving||CombatOwnsInput||worldLifetime==null||map==null||map.Spectral||map.Protected||creature.Creature?.CanFight(creature,map.Position)!=true)return;
        held.Clear(); map.ClearSelection();encounterSource=creature.Creature;combatSpawn=creature.Id;combatStarting=true;var gen=worldGeneration;var ct=worldLifetime.Token;
        try{
            if(preview&&api?.IsOfflineFixture!=true){OpenPreviewCombat();return;}
            if(!preview){
                while(sending||checkingReturn)await Task.Delay(15,ct);
                if(gen!=worldGeneration||movement==null||map==null||AtBoss||tetherBusy||tetherMoving)return;
                if(world?.Connected!=true){ShowInteractionNotice("World connection lost.");return;}
                if(tether==null&&!VillageMode&&(!presenceHealthy||acceptedCell==null||lastSent!=movement.Position)){
                    var position=movement.Position;
                    var cell=await world.SendPresenceAsync(position,movement.Heading,ct);
                    if(gen!=worldGeneration||world==null||map==null||movement==null||movement.Position!=position)return;
                    lastSent=position;lastHeartbeat=DateTime.UtcNow;acceptedCell=cell;moved=false;presenceHealthy=true;
                }
                if(!VillageMode){
                    if(!presenceHealthy||acceptedCell==null)return;
                    if(world.MovementBlock!=null)await world.ReconcileAsync(acceptedCell,ct);
                    if(gen!=worldGeneration||world==null||map==null||Veilkeeper.Ghost(world.WorldStatus))return;
                    if(world.MovementBlock!=null){ShowInteractionNotice(world.MovementBlock);return;}
                }
                var current=map.FindActor(creature.Kind,creature.Id);
                if(map.Spectral||map.Protected||current?.Creature?.CanFight(current,map.Position)!=true||
                    current.Creature.ActiveEncounter!=creature.Creature.ActiveEncounter)return;
                creature=current;encounterSource=current.Creature;
            }
            if((creature.Creature.DungeonCycle>=0)!=InProcedural)return;
            if(creature.Creature.WorldEvent&&!map.CurrentEventTarget(creature,assist))return;
            var response=creature.Creature.DungeonCycle>=0?await procedural!.Engage(creature,assist):
                await api!.PostAsync("/api/game/creatures/"+Uri.EscapeDataString(creature.Id)+(assist?"/assist":"/engage"),ct:ct);
            if(gen!=worldGeneration)return;world?.BlockUntilWorldStateChecked();var encounter=response.At("activeEncounter").Str("encounterId");
            if(encounter.Length>0)await AcknowledgeCombatAsync(encounter,gen,ct);
            else if(CombatApi.Snapshot(response) is {} session)await OpenCombatAsync(session,gen,ct);
            else throw new InvalidOperationException("Waiting for the server to publish combat.");
        }catch(OperationCanceledException){}catch(Exception ex){if(gen==worldGeneration)ShowInteractionNotice(ex.Message);}
        finally{if(gen==worldGeneration){combatStarting=false;if(combatOverlay==null){procedural?.RefreshEnemies();encounterSource=null;combatSpawn="";}}}
    }
    private async Task AcknowledgeCombatAsync(string encounter,int gen,CancellationToken ct)
    {
        var result=await api!.PostAsync("/api/game/encounters/"+Uri.EscapeDataString(encounter)+"/acknowledge",ct:ct);
        if(gen!=worldGeneration)return;
        var session=CombatApi.Snapshot(result)??CombatApi.Snapshot(await api.GetAsync("/api/game/combat/sessions/active",ct));
        if(session==null)throw new InvalidOperationException("Combat session is not ready; retrying.");
        await OpenCombatAsync(session,gen,ct);
    }
    private async Task ResumeEncounterAsync(string encounter)
    {
        if(AtBoss||CombatOwnsInput||worldLifetime==null||DateTime.UtcNow<nextCombatRecovery)return;
        combatStarting=true;nextCombatRecovery=DateTime.UtcNow.AddSeconds(5);var gen=worldGeneration;
        try{await AcknowledgeCombatAsync(encounter,gen,worldLifetime.Token);}
        catch(OperationCanceledException){}catch(Exception ex){if(gen==worldGeneration)ShowInteractionNotice(ex.Message);}
        finally{if(gen==worldGeneration)combatStarting=false;}
    }
    private async Task<bool> RecoverCombatOnLoginAsync(CancellationToken ct)
    {
        var session=CombatApi.Snapshot(await api!.GetAsync("/api/game/combat/sessions/active",ct));if(session==null)return false;
        combatRecovered=true;await OpenCombatAsync(session,worldGeneration,ct);return combatOverlay!=null;
    }
    private async Task OpenCombatAsync(JsonNode session,int gen,CancellationToken ct)
    {
        if(!CombatApi.CanAccept(null,session,MyCharacterId))throw new InvalidOperationException("The server did not return this character's combat session.");
        var received=System.Diagnostics.Stopwatch.GetTimestamp();
        var definitionRequest=api!.GetAsync("/api/game/combat/definitions",ct);
        var loadoutRequest=api.GetAsync("/api/game/combat/loadout",ct);
        var learnedRequest=api.GetAsync("/api/game/abilities/active",ct);
        var defs=await definitionRequest;JsonNode? loadout=null;try{loadout=(await loadoutRequest).At("loadout");}catch(OperationCanceledException){throw;}catch{if(CombatApi.Player(session,MyCharacterId).At("loadout")==null)throw;}JsonNode? learned=null;
        try{var data=await learnedRequest;learned=data.At("abilities") is JsonArray?data:data.At("snapshot")??data;}catch(OperationCanceledException){throw;}catch{}
        if(gen!=worldGeneration)return;
        if(CombatProgress.Departure(session,MyCharacterId) is {} notice){
            combatRecovered=false;ShowInteractionNotice(notice);return;
        }
        combatDefinitions=defs;combatLoadout=loadout;combatLearned=learned;
        var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(received);
        ShowCombat(session,elapsed);
        ClientTraffic.Current.CombatReady((long)elapsed.TotalMilliseconds);
        if(learned==null)_=LoadCombatLearnedAsync(gen,ct);
    }
    private async Task LoadCombatLearnedAsync(int gen,CancellationToken ct){try{var data=await api!.GetAsync("/api/game/abilities/active",ct);if(gen==worldGeneration)combatLearned=data.At("abilities") is JsonArray?data:data.At("snapshot")??data;}catch{}}
    private void ShowCombat(JsonNode session,TimeSpan elapsed=default)
    {
        CloseHudMenu();CloseLantern();recovery.Revision++;
        combatProgress=new CombatProgress();combatProgress.Observe(session,Environment.TickCount64);
        chat?.Suspend();CloseTradePrompt();ClearSocialNotice();held.Clear();combatSnapshot=CombatApi.WithLoadout(session,MyCharacterId,combatLoadout);combatClock.Reset();combatClock.Observe(session.At("serverTimeUtc")!=null?session:combatDefinitions,session.At("serverTimeUtc")!=null?elapsed:default);ClearAllyTargeting();combatEnemy=combatAlly=combatMessage="";nextCombatPoll=nextCombatConnect=DateTime.MinValue;
        partySync=false;
        joinWatch=new CombatJoinWatch(Environment.TickCount64);
        map?.ClearSelection();combatView=new CombatView(catalog,MyCharacterId,combatDefinitions,CombatSelect,slot=>_=CombatSlotAsync(slot),()=>_=FinishCombatAsync(),()=>SpineAvatar.SheetAppearance(sheet,character),id=>_=SubmitCombatAbilityAsync(id),()=>combatClock.Now,()=>combatLearned,()=>combatLoadout,audio);
        if(api is {} client&&assistantAccess.Reports&&assistantSession==client.SessionId&&(!preview||client.IsOfflineFixture)){
            var sessionId=client.SessionId;
            combatView.FetchStats=(id,token)=>{
                if(client!=api||client.SessionId!=sessionId||assistantSession!=sessionId||!assistantAccess.Reports)
                    throw new ApiException(System.Net.HttpStatusCode.Forbidden,"","Staff session changed.");
                return client.GetAsync($"/admin/combat/raids/{id:D}/fight-stats",token);
            };
        }
        if(!AtBoss&&run==null&&!InProcedural&&fieldEvents!=null){
            fieldEvents.ClearPhase();
            foreach(var participant in session.Rows("participants").Where(p=>p.Str("team")=="enemies")){
                var spawn=participant.Str("creatureSpawnId");
                if(spawn==""||fieldEvents.Source(spawn,Environment.TickCount64) is not {} source)continue;
                combatSpawn=spawn;encounterSource=source;break;
            }
        }
        if(InProcedural&&encounterSource==null){
            var enemy=session.Rows("participants").Where(p=>p.Str("team")=="enemies")
                .Select(p=>map?.FindActor("creature",p.Str("creatureSpawnId"))).FirstOrDefault(a=>a!=null);
            if(enemy!=null){combatSpawn=enemy.Id;encounterSource=enemy.Creature;}
        }
        combatView.InDungeon=run!=null||InProcedural;combatView.Loot=combatLoot=new(MyCharacterId);combatView.Answer=AnswerLoot;
        MountCombat();
        combatTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};combatTimer.Tick+=(_,_)=>CombatTick();combatTimer.Start();CombatTick();
    }
    void MountCombat(){
        var rim=new Border{Child=combatView!,BorderThickness=new Thickness(2),BorderBrush=new SolidColorBrush(Color.FromRgb(210,166,83)),Background=new SolidColorBrush(Color.FromRgb(21,28,32)),CornerRadius=new CornerRadius(10),Padding=new Thickness(2)};
        var panel=new Viewbox{Child=rim,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxWidth=PhoneW,MaxHeight=PhoneH,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6)};
        var overlay=new Grid{Background=new SolidColorBrush(Color.FromArgb(122,111,111,111)),Focusable=true};overlay.Children.Add(panel);combatOverlay=overlay;root.Children.Add(overlay);Panel.SetZIndex(overlay,2000);overlay.Focus();
        // Drag the original Android header, leaving the combat controls and
        // target selection untouched. Clamp to the available desktop viewport.
        var translation=new TranslateTransform();panel.RenderTransform=translation;Point? dragStart=null;double startX=0,startY=0;
        void Clamp(double x,double y){double maxX=Math.Max(0,(overlay.ActualWidth-panel.ActualWidth)/2-6),maxY=Math.Max(0,(overlay.ActualHeight-panel.ActualHeight)/2-6);translation.X=Math.Clamp(x,-maxX,maxX);translation.Y=Math.Clamp(y,-maxY,maxY);}
        panel.PreviewMouseLeftButtonDown+=(_,e)=>{if(combatView?.PromptOpen!=false||e.GetPosition(combatView).Y>58)return;dragStart=e.GetPosition(overlay);startX=translation.X;startY=translation.Y;panel.CaptureMouse();e.Handled=true;};
        panel.PreviewMouseMove+=(_,e)=>{if(dragStart is {} start&&e.LeftButton==MouseButtonState.Pressed){var delta=e.GetPosition(overlay)-start;Clamp(startX+delta.X,startY+delta.Y);e.Handled=true;}};
        panel.PreviewMouseLeftButtonUp+=(_,e)=>{if(dragStart!=null){dragStart=null;panel.ReleaseMouseCapture();e.Handled=true;}};
        panel.LostMouseCapture+=(_,_)=>dragStart=null;overlay.SizeChanged+=(_,_)=>Clamp(translation.X,translation.Y);
    }
    private void ClearAllyTargeting(){allyGeneration++;pendingAllyAbility="";pendingAllyIds.Clear();combatView?.SetAllyTargets(pendingAllyIds);}
    private void CombatSelect(JsonNode p){if(p.Str("team")=="enemies")combatEnemy=p.Str("participantId");else if(pendingAllyAbility.Length>0&&pendingAllyIds.Contains(p.Str("participantId"))){combatAlly=p.Str("participantId");var ability=pendingAllyAbility;ClearAllyTargeting();combatMessage="";_=SubmitCombatAbilityAsync(ability,combatAlly);}RefreshCombatPresentation();}
    private void CombatNotice(string message){combatMessage=message;combatMessageUntil=DateTime.UtcNow.AddSeconds(2);}
    private void AcceptCombat(JsonNode? payload,bool fromPoll=false)
    {
        if(combatOverlay==null||combatSnapshot==null)return;
        var session=CombatApi.Snapshot(payload);
        var result=payload.At("combat")??payload.At("combatConsumable")??payload;
        bool accepted=CombatLoot.Accepts(combatSnapshot,session,MyCharacterId);
        if(accepted){
            joinWatch?.Received(Environment.TickCount64);
            combatSnapshot=CombatApi.WithLoadout(session!,MyCharacterId,combatLoadout);
            combatClock.Observe(session);
            combatProgress.Observe(session!,Environment.TickCount64,fromPoll);
            if(CombatProgress.Departure(session!,MyCharacterId) is {} notice){
                _=ReturnFromCombatAsync(notice);return;
            }
            if(combatMessage.StartsWith("Submitting ",StringComparison.Ordinal))combatMessage="";
        }
        // A rejection may be delivered without a snapshot, or after the next
        // broadcast. Keep the newer state while still showing the rejection.
        if(result.At("accepted")!=null&&(session==null||session.Str("combatSessionId")==combatSnapshot.Str("combatSessionId"))){
            if(!result.Bool("accepted"))CombatNotice(result.Str("message",result.Str("resultCode","Action not accepted.")));
            else if(pendingAllyAbility==""&&combatMessage.StartsWith("Submitting ",StringComparison.Ordinal))combatMessage="";
        }
        RefreshCombatPresentation();
    }
    private void RefreshCombatPresentation(){if(combatSnapshot!=null){if(pendingAllyAbility.Length>0&&pendingAllyIds.Count>0&&CombatApi.Player(combatSnapshot,MyCharacterId) is {} p&&combatDefinitions.Rows("abilities").FirstOrDefault(a=>a.Str("id")==pendingAllyAbility) is {} ability){var valid=CombatClassPolicy.AllyTargets(combatSnapshot,p,ability,combatClock.Now).Select(a=>a.Str("participantId")).ToHashSet();if(!CombatTiming.CanSubmit(combatSnapshot,p,ability,combatDefinitions,combatLearned,combatEnemy,combatClock.Now)){ClearAllyTargeting();combatMessage="";}else{pendingAllyIds.IntersectWith(valid);if(pendingAllyIds.Count==0){ClearAllyTargeting();combatMessage="";}else combatView?.SetAllyTargets(pendingAllyIds);}}combatLoot?.Update(combatSnapshot,combatClock.Now,Environment.TickCount64);audio.Music(GameAudio.BattleMusic(combatSnapshot,encounterSource?.WorldEvent==true,encounterSource?.DungeonBoss==true||GameAudio.Boss(encounterSource?.Rank??""),dungeon:run!=null||InProcedural));combatView?.Update(combatSnapshot,combatEnemy,combatAlly,combatMessage,combatHub?.State==HubConnectionState.Connected||preview,combatSending,combatProgress.Stalled(Environment.TickCount64));}}
    private void CombatTick()
    {
        if(combatSnapshot==null||combatOverlay==null)return;
        if(combatMessage.Length>0&&pendingAllyAbility.Length==0&&DateTime.UtcNow>=combatMessageUntil)combatMessage="";
        RefreshCombatPresentation();
        if(!preview&&worldLifetime!=null&&CombatLoot.Pending(combatSnapshot)&&!combatPolling&&combatLoot is {} loot&&loot.StartPoll(Environment.TickCount64))
            lootRequest=ReadLoot(loot);
        if(preview||worldLifetime==null||CombatApi.Terminal(combatSnapshot))return;
        var gen=worldGeneration;var ct=worldLifetime.Token;
        bool connected=combatHub?.State==HubConnectionState.Connected;
        bool missingFirst=!combatPolling&&joinWatch?.Due(Environment.TickCount64)==true;
        bool regular=!combatPolling&&joinWatch?.Waiting!=true&&(connected
            ? IsActive&&combatProgress.ShouldPoll(combatSnapshot,Environment.TickCount64)
            : joinWatch?.DisconnectedPollAllowed(combatConnecting,Environment.TickCount64)!=false&&DateTime.UtcNow>=nextCombatPoll);
        if(!combatPolling&&(partySync||missingFirst||regular)){
            if(missingFirst)ClientTraffic.Current.Mark(ClientTraffic.Item.CombatFallback);
            partySync=false;_=PollCombatAsync(gen,ct);
        }
        if(!combatConnecting&&combatHub?.State!=HubConnectionState.Connected&&DateTime.UtcNow>=nextCombatConnect)_=ConnectCombatAsync(gen,ct);
    }
    private async Task PollCombatAsync(int gen,CancellationToken ct)
    {
        if(combatSnapshot==null)return;combatPolling=true;nextCombatPoll=DateTime.UtcNow.AddSeconds(1);
        string id=combatSnapshot.Str("combatSessionId");try{var n=await api!.GetAsync(CombatApi.Path(id),ct);if(gen==worldGeneration&&combatSnapshot.Str("combatSessionId")==id)AcceptCombat(n,fromPoll:true);}
        catch(OperationCanceledException){}catch(ApiException ex)when(CombatApi.TerminalError(ex.Code)){if(gen==worldGeneration&&combatSnapshot.Str("combatSessionId")==id&&!CombatApi.Terminal(combatSnapshot))await ReturnFromCombatAsync(ex.Message);}
        catch(Exception ex){if(gen==worldGeneration&&combatSnapshot.Str("combatSessionId")==id)CombatNotice("Combat sync: "+ex.Message);}
        finally{if(gen==worldGeneration)combatPolling=false;}
    }
    private async Task ConnectCombatAsync(int gen,CancellationToken ct)
    {
        if(combatConnecting||combatSnapshot==null||preview)return;combatConnecting=true;nextCombatConnect=DateTime.UtcNow.AddSeconds(10);string id=combatSnapshot.Str("combatSessionId");var old=combatHub;combatHub=null;
        var watch=joinWatch;
        bool Current()=>gen==worldGeneration&&watch==joinWatch&&combatSnapshot.Str("combatSessionId")==id;
        try{
            if(old!=null)await old.DisposeAsync();
            var hub=await CombatApi.Connect(api!,id,n=>Dispatcher.BeginInvoke(new Action(()=>{
                if(Current())AcceptCombat(n);
            })),ct);
            if(Current())combatHub=hub;else await hub.DisposeAsync();
        }
        catch{if(Current())watch?.Failed();}
        finally{if(Current())combatConnecting=false;}
    }
    Task retreatRequest=Task.CompletedTask;
    private async Task CombatSlotAsync(int index)
    {
        if(combatSnapshot==null||combatSending||CombatApi.Terminal(combatSnapshot))return;
        var player=CombatApi.Player(combatSnapshot,MyCharacterId);if(player==null)return;
        if(index==7){
            var view=combatView;
            bool Ready()=>view==combatView&&combatSnapshot!=null&&!combatSending&&!CombatApi.Terminal(combatSnapshot)&&
                !combatSnapshot.At("defeatRelease").Bool("isPending")&&CombatApi.Player(combatSnapshot,MyCharacterId).Str("state")!="downed";
            if(Ready())view?.ConfirmRetreat(()=>{
                if(Ready())retreatRequest=SendCombatAsync("retreat",CombatApi.Command(combatSnapshot!), "Retreat requested.");
            });
            return;
        }
        if(!CombatTiming.CanAct(combatSnapshot,player,combatClock.Now))return;
        var id=CombatApi.Slots(player,combatLoadout)[index];if(id.Length==0)return;
        if(index==6){await OpenCombatBagAsync();return;}
        if(CombatApi.PetMenu(id)){if(CombatTiming.QueueOccupied(player))return;var commands=CombatApi.PetCommands(combatSnapshot,player,combatLearned);if(commands.Length==0){combatMessage="No active class companion.";combatMessageUntil=DateTime.UtcNow.AddSeconds(2);return;}combatView?.TogglePetCommands(commands);return;}
        await SubmitCombatAbilityAsync(id);
    }
    private async Task SubmitCombatAbilityAsync(string id,string? selectedAlly=null)
    {
        if(combatSnapshot==null||combatSending||CombatApi.Terminal(combatSnapshot))return;
        var player=CombatApi.Player(combatSnapshot,MyCharacterId);if(player==null||!CombatApi.Living(player))return;
        var ability=combatDefinitions.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id);if(ability==null){CombatNotice("Ability definition unavailable.");return;}
        var now=combatClock.Now;if(!CombatTiming.CanSubmit(combatSnapshot,player,ability,combatDefinitions,combatLearned,combatEnemy,now))return;
        if(selectedAlly!=null&&!CombatClassPolicy.AllyTargets(combatSnapshot,player,ability,now).Any(a=>a.Str("participantId")==selectedAlly)){CombatNotice("That ally is no longer eligible.");return;}
        if(CombatApi.NeedsAlly(ability)&&selectedAlly==null){
            if(pendingAllyAbility==id){ClearAllyTargeting();CombatNotice("Target selection cancelled.");return;}
            ClearAllyTargeting();pendingAllyAbility=id;var request=allyGeneration;
            var allies=CombatClassPolicy.AllyTargets(combatSnapshot,player,ability,now);
            if(ability.Str("targetRule")=="ally_downed"){
                combatMessage="Checking downed party members.";
                try{var party=preview?partyState:SocialApi.Snapshot(await api!.GetAsync("/api/game/party",worldLifetime!.Token));if(request!=allyGeneration||combatSnapshot==null)return;var latest=CombatApi.Player(combatSnapshot,MyCharacterId);if(latest==null)return;allies=CombatClassPolicy.AllyTargets(combatSnapshot,latest,ability,combatClock.Now).Where(a=>party.At("party").Rows("members").Any(m=>m.Str("characterId").Equals(a.Str("characterId"),StringComparison.OrdinalIgnoreCase))).ToArray();}
                catch(Exception ex){if(request==allyGeneration){ClearAllyTargeting();CombatNotice(ex.Message);}return;}
            }
            if(allies.Length==0){ClearAllyTargeting();CombatNotice("No eligible ally is available.");return;}
            if(id=="mage_stillglass_ward"&&ability.Str("targetRule")!="ally_any"&&allies.Length==1)selectedAlly=allies[0].Str("participantId");
            else{pendingAllyIds=allies.Select(a=>a.Str("participantId")).ToHashSet();combatView?.SetAllyTargets(pendingAllyIds);combatMessage="Click a highlighted ally for "+ability.Str("displayName")+".";RefreshCombatPresentation();return;}
        }
        ClearAllyTargeting();
        var target=CombatApi.Target(combatSnapshot,player,ability,combatEnemy,selectedAlly??combatAlly,now,combatDefinitions);
        if(target==null){CombatNotice(id is "hunter_trick_shot" or "warrior_break_step"?"No eligible interruptible cast.":"Select a valid target.");return;}
        combatView?.ClosePetCommands();
        await SendCombatAsync("actions",CombatApi.Action(combatSnapshot,id,target,CombatApi.RequestedLine(player,target)),"Submitting "+ability.Str("displayName")+".");
    }
    private bool combatBagLoading;
    private async Task OpenCombatBagAsync()
    {
        if(combatView?.BagOpen==true){audio.Play("CLOSE");combatView.CloseBag();return;}
        if(combatBagLoading||combatSending||combatSnapshot==null||worldLifetime==null)return;
        combatBagLoading=true;var gen=worldGeneration;string sessionId=combatSnapshot.Str("combatSessionId");
        try{
            var inventory=preview?DemoData.For("Inventory"):await api!.GetAsync("/api/game/world/inventory",worldLifetime.Token);
            if(gen!=worldGeneration||combatSnapshot.Str("combatSessionId")!=sessionId||combatView==null||!CombatTiming.CanAct(combatSnapshot!,CombatApi.Player(combatSnapshot,MyCharacterId),combatClock.Now))return;
            var items=CombatBag.Items(inventory);if(items.Length==0){CombatNotice("No usable combat consumables are in the Bag.");return;}
            audio.Play("BAG");combatView.ShowBag(items,item=>_=UseCombatConsumableAsync(item));
        }catch(OperationCanceledException){}catch(Exception ex){if(gen==worldGeneration)CombatNotice(ex.Message);}finally{if(gen==worldGeneration)combatBagLoading=false;}
    }
    private async Task UseCombatConsumableAsync(JsonNode item)
    {
        if(combatSnapshot==null||combatSending||!CombatTiming.CanAct(combatSnapshot,CombatApi.Player(combatSnapshot,MyCharacterId),combatClock.Now)||CombatBag.Group(item)==null)return;
        if(CombatBag.Remaining(CombatApi.Player(combatSnapshot,MyCharacterId),item,combatClock.Now)>0)return;
        combatView?.CloseBag();if(preview){CombatNotice("Local preview only. No items consumed.");return;}
        var view=combatView;if(view==null)return;
        var body=CombatApi.Consumable(combatSnapshot,item);
        view.HoldConsumable(item);
        try{await SendCombatAsync("consumables/use",body);}
        finally{view.ReleaseConsumable();}
    }
    private async Task SendCombatAsync(string verb,object body,string submitting="")
    {
        if(combatSnapshot==null||combatSending||worldLifetime==null)return;bool exclusive=verb!="actions";if(exclusive)combatSending=true;var gen=worldGeneration;var id=combatSnapshot.Str("combatSessionId");combatMessage=submitting;combatMessageUntil=DateTime.UtcNow.AddSeconds(2);RefreshCombatPresentation();
        try{
            if(preview&&api?.IsOfflineFixture!=true){combatMessage="Local preview only. No server changes.";if(verb=="retreat"){combatSnapshot["status"]="retreated";combatSnapshot["stateVersion"]=CombatApi.Version(combatSnapshot)+1;}return;}
            // Android submits ordinary abilities through the already joined live hub.
            // Reuse the SAME clientActionId if transport fails and REST is needed.
            if(verb=="actions"&&combatHub?.State==HubConnectionState.Connected&&Guid.TryParse(id,out var sessionId)){
                try{await combatHub.InvokeAsync("SubmitCombatAction",sessionId,body,worldLifetime.Token);return;}
                catch(OperationCanceledException){throw;}catch{ /* authoritative REST fallback */ }
            }
            var n=await CombatApi.Mutation(api!,id,verb,body,worldLifetime.Token);
            if(gen!=worldGeneration||combatSnapshot.Str("combatSessionId")!=id)return;
            var result=n.At("combat")??n.At("combatConsumable")??n;
            AcceptCombat(n);
            if(!result.Bool("accepted"))combatMessage=result.Str("message",result.Str("resultCode","Action not accepted."));
            else if(verb is "retreat" or "release")combatMessage=result.Str("message",submitting);
            else if(verb=="consumables/use"&&combatView is {} view&&!result.Bool("isReplay")){
                audio.Play("DRINK",true,priority:3);
                var (duration,sound)=view.PlayConsumable(result);
                if(duration>0)await Task.Delay(duration,worldLifetime.Token);
                if(gen!=worldGeneration||combatView!=view)return;
                if(sound!="")audio.Play(sound,true,priority:3);
                combatMessage=result.Str("message","Consumable used.");
            }
            if(!result.Bool("accepted")&&result.Str("resultCode") is "future_state_version" or "combat_session_not_found")
                partySync=true;
            nextCombatPoll=DateTime.MinValue;
        }catch(OperationCanceledException){}catch(ApiException ex)when(CombatApi.TerminalError(ex.Code)){if(gen==worldGeneration&&combatSnapshot.Str("combatSessionId")==id&&!CombatApi.Terminal(combatSnapshot))await ReturnFromCombatAsync(ex.Message);}
        catch(Exception ex){if(gen==worldGeneration&&combatSnapshot.Str("combatSessionId")==id)combatMessage=ex.Message;}
        finally{if(gen==worldGeneration&&combatSnapshot.Str("combatSessionId")==id){if(exclusive)combatSending=false;combatMessageUntil=DateTime.UtcNow.AddSeconds(2);RefreshCombatPresentation();}}
    }
    private async Task FinishCombatAsync()
    {
        if(combatSnapshot==null||combatSending||combatLoot?.Blocking==true||combatView?.VictoryOpen==true)return;
        if(!CombatApi.Terminal(combatSnapshot)){
            if(!CombatApi.CanRelease(combatSnapshot,CombatApi.Player(combatSnapshot,MyCharacterId),combatClock.Now))return;
            await SendCombatAsync("release",CombatApi.Command(combatSnapshot),"Releasing to the Veil.");return;
        }
        await ReturnFromCombatAsync();
    }
    bool checkingReturn;
    DateTime retryReturn=DateTime.MaxValue;
    async Task CheckReturnAsync()
    {
        if(checkingReturn||world is not {} connection||acceptedCell is not {} cell||worldLifetime==null)return;
        checkingReturn=true;
        var gen=worldGeneration;
        try{
            await connection.ReconcileAsync(cell,worldLifetime.Token);
            if(gen!=worldGeneration||map==null||CombatOwnsInput||cell!=acceptedCell)return;
            if(Veilkeeper.Ghost(connection.WorldStatus)&&!map.Spectral){SetGhost(true);recovery.NextRead=0;UpdateRecoveryHud();}
            RefreshStatus();
        }catch(OperationCanceledException){}
        catch(Exception){if(gen==worldGeneration)RefreshStatus();}
        finally{if(gen==worldGeneration){checkingReturn=false;
                retryReturn=connection.MovementBlock==null?DateTime.MaxValue:DateTime.UtcNow.AddMilliseconds(500);}}
    }
    private async Task ReturnFromCombatAsync(string? notice=null)
    {
        if(combatSnapshot==null||combatLoot?.Blocking==true||combatView?.VictoryOpen==true)return;
        var sessionId=combatSnapshot.Str("combatSessionId");
        var reward=CombatRewards.Personal(combatSnapshot,MyCharacterId);
        var awards=LevelUpNotice.Awards(reward.Bool("rewardEligible",true)?reward:null).ToArray();
        var raid=AtBoss?finder:null;
        string status=CombatProgress.Departure(combatSnapshot,MyCharacterId)!=null?
            CombatApi.Player(combatSnapshot,MyCharacterId).Str("state"):combatSnapshot.Str("status");
        if(raid==null&&run==null&&(!preview||InProcedural)&&map!=null&&VictorySpawn(combatSnapshot,combatSpawn) is {Length:>0} defeated){
            if(InProcedural)procedural!.Victory(defeated,encounterSource?.DungeonCycle??-1);
            else map.DefeatCreature(defeated,Environment.TickCount64);
        }
        nextVitalsRead=Environment.TickCount64+5000;
        bool recovered=combatRecovered;int generation=worldGeneration;
        bool outdoor=!recovered&&run==null&&raid==null&&!preview&&!VillageMode;
        if(outdoor)world?.BlockUntilWorldStateChecked();
        var stopping=StopCombatAsync();
        if(outdoor){
            lastActors=DateTime.MinValue;
            if(acceptedCell==null)lastHeartbeat=DateTime.MinValue;
            else _=CheckReturnAsync();
        }
        await stopping;
        if(generation!=worldGeneration)return;
        if(raid!=null){await raid.AfterCombat(status);if(generation!=worldGeneration)return;}
        if(recovered)await EnterWorldAsync(false);
        if(notice!=null)ShowInteractionNotice(notice);
        levelUp?.Enqueue(awards,()=>audio.WorldEffect("level_up"));
        if(recovered)return;
        if(InProcedural)procedural!.Returning();
        else if(run==null&&raid==null)fieldEvents?.AfterCombat();
        if(run!=null)run.Resume(sessionId);
        else{recovery.NextRead=recovery.NextMarkers=0;_=ReadRecoveryAsync();}
        if(!outdoor){world?.BlockUntilWorldStateChecked();lastActors=lastHeartbeat=DateTime.MinValue;}
        _=RefreshGoldAsync(true);_=RefreshQuestsAsync(true);
        if(!preview&&worldLifetime!=null){
            var ct=worldLifetime.Token;
            try{
                await Task.Delay(50,ct);
                if(generation==worldGeneration&&!CombatOwnsInput)await RefreshAfterRewardAsync(generation,ct);
            }catch(OperationCanceledException){}
        }
    }
    internal static string VictorySpawn(JsonNode session,string original)=>session.Str("status")!="victory"?"":original.Length>0?original:
        session.Rows("participants").FirstOrDefault(p=>p.Str("team")=="enemies"&&p.Str("creatureSpawnId").Length>0).Str("creatureSpawnId");
    private async Task StopCombatAsync()
    {
        training?.Dispose();training=null;
        if(combatOverlay!=null)audio.Music(map!=null&&worldLifetime!=null&&!closing?(run?.Map.Track??(InProcedural?"music_necropolis":"music_reborn")):"");combatTimer?.Stop();combatTimer=null;combatLoot=null;combatView?.Dispose();combatView=null;if(combatOverlay!=null)root.Children.Remove(combatOverlay);combatOverlay=null;
        encounterSource=null;combatSpawn="";combatBagLoading=false;combatSnapshot=combatDefinitions=combatLearned=combatLoadout=null;ClearAllyTargeting();combatRecovered=combatStarting=combatSending=combatPolling=combatConnecting=false;nextCombatRecovery=DateTime.MinValue;var hub=combatHub;combatHub=null;if(hub!=null)await hub.DisposeAsync();
    }
    private void HandleCombatKey(KeyEventArgs e)
    {
        if(TextInputFocused||Keyboard.Modifiers!=ModifierKeys.None)return;
        int ix=CombatView.HotkeySlot(e.Key);
        if(ix<0)return;
        e.Handled=true;
        if(!e.IsRepeat)combatView?.TryUseHotkey(ix);
    }
    private void OpenPreviewCombat()
    {
        // Realistic Hunter snapshot fixture, including the non-sprite character
        // visual key, zero ordinary resource pool, both pets and enemy cast.
        combatDefinitions=DemoData.CombatHunterDefinitions;combatLearned=DemoData.HunterAbilities;
        var session=DemoData.CombatHunterSession;
        var player=session.Rows("participants").First();player["characterId"]=MyCharacterId;player["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone();ShowCombat(session);
    }
}
