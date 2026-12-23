using System.Text.Json.Nodes;
using System.Windows;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    IndoorView? indoor;
    bool tavernUnlocked,changingRoom,changingFloor;
    HubConnection? homeHub;
    Task indoorPresence = Task.CompletedTask;
    long lastStep,nextHeartbeat,nextJoin,roomDeadline;
    int movingInRoom;
    bool InRoom=>indoor!=null||changingRoom;
    async Task TravelRoom(bool entering,string? joinCharacterId=null,bool hall=false){
        if(villageBusy||run!=null||entering&&BlockBossTravel())return;
        if(bank?.Busy==true||changingFloor||entering&&(hall?indoor?.Hall==true:indoor?.Tavern==true)&&joinCharacterId==null)return;
        if(housingBusy||indoor?.Editing==true||changingRoom||worldLifetime==null||map==null||CombatOwnsInput||tetherBusy||gameplayBusy||tradeWriting||entering&&!hall&&!tavernUnlocked)return;
        if(entering&&villageWalk!=null){await ChangeVillage(false);if(VillageMode||worldLifetime==null||map==null)return;}
        var ct=worldLifetime.Token;
        if(preview){
            if(entering){
                if(indoor!=null)await EnterWorldAsync(true);
                BuildRoom(hall?PreviewHall():PreviewInstance());
            }
            else await EnterWorldAsync(true);
            return;
        }
        changingRoom=true;held.Clear();SetVoice("release");if(voice!=null)await LeaveVoice();if(ct.IsCancellationRequested)return;map.ClearSelection();tetherRevision++;
        ShowInteractionNotice(entering?(hall?"Travelling to the Guild Hall...":"Travelling to the Tavern..."):"Leaving "+indoor?.Place+"...");
        try{
            var result=entering&&hall?await api!.PostAsync("/api/game/home/guild/enter",new{},ct):entering?await api!.PostAsync("/api/game/home/tavern/enter",new{joinCharacterId},ct):
                await api!.PostAsync("/api/game/home/leave",new{},ct);
            if(ct.IsCancellationRequested)return;
            var instance=result.At("instance");
            if(entering&&instance.Str("activeFloorPlanDefinitionKey")!=(hall?IndoorScene.GuildPlan:IndoorScene.Plan))throw new InvalidOperationException();
            if(entering&&instance.Str("instanceId")==indoor?.Local.Id)return;
            await EnterWorldAsync(false,entering?instance:null);
        }catch(ApiException ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
        catch(Exception){if(!ct.IsCancellationRequested)await EnterWorldAsync(false);} // reconcile an uncertain transition before publishing again
        finally{if(!ct.IsCancellationRequested)changingRoom=false;}
    }
    void BuildRoom(JsonNode instance){
        var view=new IndoorView(instance,catalog,map!,run?.Map);
        indoor=view;view.StarOpen=()=>_=GuildCommand(view,"open");if(view.Cottage||view.Hall)WireDecoration(view);
        view.Notice=message=>ShowInteractionNotice(message);
        view.UseDoor=door=>_=UseRoomDoor(view,door);
        view.UseService=service=>OpenRoomService(view,service);
        view.Interact=role=>TalkStaff(view,role);
        map!.ClearSelection();int index=root.Children.IndexOf(map);
        root.Children.Remove(map);root.Children.Insert(index,view);
        audio.Music(run!=null?"music_necropolis":view.Tavern?"music_lighthold_tavern":"music_reborn");held.Clear();interactionNotice=null;
        lastStep=Environment.TickCount64;nextJoin=nextHeartbeat=0;
        if(run!=null)run.Attach(view);
        else if(preview)LoadPreview(view);
        else{
            // One presence connection per room session, independent of JoinHome retries.
            var ct=worldLifetime!.Token;
            var session=api!;
            indoorPresence=WorldConnection.KeepIndoorPresenceAsync(()=>WorldConnection.PresenceBuilder(session).Build(),ct);
            _=JoinRoom(view,ct);
            mercs?.ChangeScene();
        }
        LayoutHud();RefreshStatus();chat?.Changed();
    }
    async Task StopRoom(){
        // ExitWorldAsync has cancelled this room's lifetime. Drain before character or world changes.
        var stoppingPresence=indoorPresence;
        indoorPresence=Task.CompletedTask;
        if(indoor is {Lease:{} token} editing&&homeHub is {} active){
            try{using var timeout=new CancellationTokenSource(1500);await active.InvokeAsync("EndEdit",editing.Local.Id,token,timeout.Token);}catch{ /* The server also expires abandoned leases. */ }
        }
        ResetHousing();bank=null;
        mercs?.ChangeScene();var old=homeHub;homeHub=null;changingFloor=changingRoom=false;movingInRoom=0;
        if(indoor!=null)root.Children.Remove(indoor);indoor=null;
        if(old!=null)try{await old.DisposeAsync();}catch{}
        await stoppingPresence;
    }
    void ReconnectRoom(IndoorView view,HubConnection hub){
        if(indoor!=view||homeHub!=hub)return;
        if(bank!=null){CloseTradePrompt();ClosePanel("Guild");}
        if(view.Cottage||view.Hall)ResetHousing();
        view.HallManager=false;view.AccessDue=view.StarNext=0;view.ProjectState=null;
        homeHub=null;changingFloor=false;view.Reset();movingInRoom=0;view.Status=view.Place+" reconnecting...";nextJoin=Environment.TickCount64+3500;
        _=hub.DisposeAsync();
    }
    async Task JoinRoom(IndoorView view,CancellationToken ct){
        if(ct.IsCancellationRequested||indoor!=view||homeHub!=null)return;
        var hub=new HubConnectionBuilder().WithUrl(api!.Resolve("/realtime/home"),api.ConfigureHub).Build();
        homeHub=hub;roomDeadline=Environment.TickCount64+20000;
        bool Current()=>!ct.IsCancellationRequested&&indoor==view&&homeHub==hub;
        void Listen(string name,Action<JsonNode> apply)=>hub.On<JsonNode>(name,payload=>{
            Dispatcher.BeginInvoke(new Action(()=>{
                if(!Current()||payload==null)return;
                try{apply(payload);}
                catch(Exception){view.Reset();view.Status="Unable to load "+view.Place+". Use the room menu to leave.";roomDeadline=long.MaxValue;}
            }));
        });
        bool Same(JsonNode n)=>n.Str("instanceId")==view.Local.Id&&n.Str("homeId")==view.Home;
        Listen("HomeSnapshot",n=>{
            if(!Same(n))return;
            if(view.Cottage&&n.Str("activeFloorPlanDefinitionKey",view.Local.PlanKey)!=view.Local.PlanKey){if(!changingRoom)_=EnterWorldAsync(false);return;}
            if(n.Str("zoneKey")!=view.Local.Zone&&n.Long("zoneRevision")>view.Local.Revision){
                if(view.Rooms.Count==0) view.Local.Resume(n);
                else SwitchFloor(view,n);
            }
            view.SyncClock(n,Environment.TickCount64);
            view.Local.Accept(n,true);
        });
        Listen("HomeZoneSnapshot",n=>{
            if(!Same(n)||n.Long("currentZoneRevision")<view.Local.Revision||n.Str("currentZoneKey")!=view.Local.Zone)return;
            view.SyncClock(n,Environment.TickCount64);
            view.LoadRooms(n);nextHeartbeat=Environment.TickCount64+12000;
        });
        Listen("HomeZoneTransition",n=>{
            if(!Same(n))return;
            if(n.Str("characterId")==view.Local.Character)SwitchFloor(view,n);
            else _=RequestRoom(view,hub,"RequestOccupancy",ct);
        });
        Listen("FurnishingSnapshot",n=>{if(Same(n)&&!view.Tavern&&n.Long("layoutRevision")>=view.Furnishings.Long("layoutRevision")){view.ApplyLayout(n);}});
        Listen("HomeServiceSnapshot",n=>{if(Same(n)&&n.Long("layoutRevision")>=view.Services.Long("layoutRevision")&&
            (!view.Cottage||n.Long("currentZoneRevision",view.Local.Revision)>=view.Local.Revision))view.Services=n;});
        Listen("HomeOccupancyChanged",view.Occupants);
        Listen("OccupantMovementSnapshot",view.Movement);
        Listen("HomeOccupancyUnavailable",_=>ReconnectRoom(view,hub));
        Listen("LayoutDelta",n=>{if(view.Cottage||view.Hall)RefreshFurniture(view);else ReconnectRoom(view,hub);});
        Listen("FloorPlanActivated",n=>{if(view.Cottage){if(!changingRoom)_=EnterWorldAsync(false);}else ReconnectRoom(view,hub);});
        Listen("InstanceClosed",n=>{if(!changingRoom)_=EnterWorldAsync(false);});
        Listen("HomeOccupantEjected",n=>{if(!changingRoom&&n.Str("characterId",MyCharacterId)==MyCharacterId)_=EnterWorldAsync(false);});
        hub.Closed+=error=>{Dispatcher.BeginInvoke(new Action(()=>ReconnectRoom(view,hub)));return Task.CompletedTask;};
        try{
            await hub.StartAsync(ct);
            foreach(string method in new[]{"JoinHome","RequestZones","RequestOccupancy","RequestFurnishings","RequestServices"}){
                if(!Current())return;
                await hub.InvokeAsync(method,view.Local.Id,ct);
            }
        }catch(Exception ex){
            if(!Current())return;
            if(ex.Message.Contains("home_instance_not_found")||ex.Message.Contains("home_instance_closed")||ex.Message.Contains("home_occupant_ejected")||ex.Message.Contains("home_guest_reconnect_expired")||ex.Message.Contains("home_access_revoked")||ex.Message.Contains("home_session_displaced")){
                if(!changingRoom)await EnterWorldAsync(false);
            }else ReconnectRoom(view,hub);
        }
    }
    async Task RefreshHallPermissions(IndoorView view,HubConnection hub,CancellationToken ct){
        view.AccessDue=long.MaxValue;
        bool allowed=false,confirmed=false;
        try{
            var rights=await api!.GetAsync(HomeApi+"/guild/"+Enc(view.Local.Id)+"/access",ct);
            allowed=rights.Bool("canManage")&&ValidRanks(rights.At("rules"));
            confirmed=true;
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
        catch(Exception){ /* Fail closed and retry without disrupting movement. */ }
        if(ct.IsCancellationRequested||view!=indoor||homeHub!=hub)return;
        view.AccessDue=Environment.TickCount64+(confirmed?30000:5000);
        if(view.HallManager==allowed)return;
        view.HallManager=allowed;
        if(!allowed&&view.Editing){
            ResetHousing();
            ShowInteractionNotice("Hall editing stopped. Your guild access could not be confirmed.");
            RefreshFurniture(view);
        }
        if(Equals(hudMenu?.Tag,"location")){
            CloseHudMenu(false);
            ActivateHudButton("location");
        }
    }
    async Task RoomCommand(IndoorView view,HubConnection hub,object? move,CancellationToken ct){
        try{
            ClientTraffic.Current.Mark(move==null?ClientTraffic.Item.HomeHeartbeat:ClientTraffic.Item.HomeMove);
            if(move==null)await hub.InvokeAsync("Heartbeat",view.Local.Id,ct);
            else{
                movingInRoom++;
                var result=await hub.InvokeAsync<JsonNode>("Move",move,ct);
                if(homeHub==hub&&result!=null)view.Movement(result);
            }
        }catch{if(!ct.IsCancellationRequested)ReconnectRoom(view,hub);}
        finally{if(move!=null&&homeHub==hub)movingInRoom--;}
    }
    void IndoorTick(IndoorView view,Vector direction){
        if(view.Hall && !preview && view.Ready && !view.Editing && view.Local.Zone=="front_yard" && !CombatOwnsInput && Environment.TickCount64>=view.StarNext)
            _=GuildCommand(view,"view");
        if(run!=null){run.Tick(direction);return;}
        if(!housingBusy&&mailRefresh!=null&&Environment.TickCount64>=mailRefreshAt)mailRefresh();
        long now=Environment.TickCount64;
        RefreshStatus();
        if(changingRoom||worldLifetime==null){lastStep=now;return;}
        var ct=worldLifetime.Token;
        if(!preview){
            if(homeHub==null){lastStep=now;if(now>=nextJoin)_=JoinRoom(view,ct);return;}
            if(!view.Ready){lastStep=now;if(now>=roomDeadline)ReconnectRoom(view,homeHub);return;}
            if(view.Hall&&now>=view.AccessDue)_=RefreshHallPermissions(view,homeHub,ct);
            if(view.Editing&&now>=renewEditAt)_=RenewDecoration(view,homeHub,ct);
            if(now>=nextHeartbeat){nextHeartbeat=now+12000;_=RoomCommand(view,homeHub,null,ct);}
        }
        if(view.Scene==null||changingFloor||housingBusy||view.Editing){lastStep=now;return;}
        if(view.Tavern)chat?.TavernTick(view,now);
        int elapsed=IndoorMovement.Sample(ref lastStep,now,movingInRoom>=3);
        if(elapsed>0){
            var move=view.Local.Move(view.Scene,direction,elapsed);
            if(move!=null&&homeHub!=null)_=RoomCommand(view,homeHub,move,ct);
        }
        view.InvalidateVisual();
    }
}
