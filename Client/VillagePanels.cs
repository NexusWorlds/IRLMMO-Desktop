using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string VillageApi="/api/game/village";
    VillageWalk? villageWalk;
    bool villageBusy;
    long edgeAt;
    bool VillageMode=>villageWalk!=null||villageBusy;
    void VillageControls(){
        if(villageWalk is {} walk){
            if(walk.Paused){
                TradeQuestion("ui972",()=>_=ChangeVillage(false),"Village Movement","Movement could not be confirmed. Reconnect to your village or return to the outdoor map.",doc:"ServicePrompts.editor.json",positive:"Return to Outdoor Map");
            }else TradeQuestion("ui972",()=>_=ChangeVillage(false),"Village Movement","Use WASD or the arrow keys to walk inside your private village. Outdoor encounters are paused.",doc:"ServicePrompts.editor.json",positive:"Return to Outdoor Map");
        }else if(map?.Village!=null){
            TradeQuestion("ui992",()=>_=ChangeVillage(true),"Your Player Village","All your characters share this Home and village. Walk inside its private boundary while outdoor encounters are paused.",doc:"ServicePrompts.editor.json",positive:"Enable Village Movement");
        }else ShowInteractionNotice("Use a Home Seed to found your village.");
    }
    void BindVillage(VillageWalk? walk){
        villageWalk=walk;held.Clear();map!.ClearSelection();map.PrivateVillage=walk!=null;
        map.Position=walk?.Position??movement!.Position;map.CenterCamera();
        map.RefreshActorPositions(Environment.TickCount64);
        lastVillageRoster=lastHeartbeat=lastActors=DateTime.MinValue;
        moved=true;interactionNotice=null;RefreshStatus();
    }
    async Task ChangeVillage(bool enter){
        if(enter&&BlockBossTravel())return;
        if(map?.Village is not {} site||movement==null||worldLifetime==null||VillageMode&&enter||
           villageBusy||InRoom||tetherBusy||tether!=null||CombatOwnsInput||housingBusy||gameplayBusy||map.Spectral)return;
        if(!enter&&villageWalk==null)return;
        if(enter&&!preview&&(!presenceHealthy||world?.Connected!=true||world.MovementBlock!=null)){
            ShowInteractionNotice("Waiting for outdoor movement to sync.");return;
        }
        var ct=worldLifetime.Token;villageBusy=true;held.Clear();tetherRevision++;
        try{
            while(sending||villageWalk?.Pending==true)await Task.Delay(25,ct);
            if(ct.IsCancellationRequested)return;
            if(enter){
                var entry=VillageWalk.Entry(site,movement.Position,movement.Heading);
                var state=preview?PreviewOccupant(site,MyCharacterId):
                    (await api!.PostAsync(VillageApi+"/movement/enter",entry,ct)).At("movement");
                if(ct.IsCancellationRequested)return;
                BindVillage(new VillageWalk(site,state??throw new InvalidOperationException(),MyCharacterId));
            }else{
                if(!preview){
                    var exit=await api!.PostAsync(VillageApi+"/movement/exit",new{},ct);
                    var response=exit.At("movement")??exit;
                    if(response.Str("result")=="")throw new InvalidOperationException();
                }
                if(!ct.IsCancellationRequested)BindVillage(null);
            }
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){}
        catch(Exception){
            // A lost response can mean the server has already changed phase.
            // Re-read the session before permitting another outdoor heartbeat.
            if(!ct.IsCancellationRequested)await RecoverVillage(site,ct);
        }finally{if(!ct.IsCancellationRequested)villageBusy=false;}
    }
    async Task RecoverVillage(VillageOverlay site,CancellationToken ct){
        try{
            var root=await api!.GetAsync(VillageApi,ct);if(ct.IsCancellationRequested)return;
            var snapshot=WorldConnection.VillageState(root);
            if(snapshot.At("village").Str("villageId")!=site.Id)throw new InvalidOperationException();
            BindVillage(snapshot.At("activeMovement") is {} active?new VillageWalk(site,active,MyCharacterId):null);
            ShowInteractionNotice("Village session refreshed.");
        }catch(Exception){
            if(ct.IsCancellationRequested)return;
            if(villageWalk!=null){
                villageWalk.Paused=true;
                ShowInteractionNotice("Village sync lost. Use Location to reconnect or leave.");
            }else{
                await ExitWorldAsync();ShowLogin();
            }
        }
    }
    void VillageFrame(VillageWalk walk,double dt){
        if(map==null||villageBusy||walk.Paused)return;
        if(IsActive&&!TextInputFocused&&!viewingHousing&&tradePrompt==null&&lanternDialog==null&&!panels.ContainsKey("NPC")){
            var direction=WalkInput();
            if(direction.LengthSquared>0){
                if(walk.Advance(direction,dt,Movement.SpeedForZoom(map.Zoom)))map.SetInputFacing(direction.X);
                else if(Environment.TickCount64>=edgeAt){edgeAt=Environment.TickCount64+1500;ShowInteractionNotice("You have reached the edge of your village.");}
            }
        }
        map.FollowWalk(walk.Position,dt);
    }
    async Task VillageTick(VillageWalk walk){
        if(villageBusy||worldLifetime==null||preview||world==null)return;
        var ct=worldLifetime.Token;
        if((DateTime.UtcNow-lastVillageRoster).TotalSeconds>=8){
            lastVillageRoster=DateTime.UtcNow;_=RefreshVillageRosterAsync(world,worldGeneration,ct);
        }
        if(walk.Command(Environment.TickCount64) is not {} command)return;
        walk.Pending=true;
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(10000);
            var reply=await api!.PostAsync(VillageApi+"/movement/move",command,timeout.Token);
            if(ct.IsCancellationRequested||walk!=villageWalk)return;
            walk.Apply(reply,Environment.TickCount64);
        }catch(Exception){
            if(!ct.IsCancellationRequested&&walk==villageWalk){
                walk.Paused=true;held.Clear();
                await RecoverVillage(walk.Site,ct);
            }
        }finally{walk.Pending=false;}
    }
    bool VillageHomeAvailable(JsonNode? home){
        if(villageWalk is not {} walk)return home.At("entry").Bool("available");
        if(walk.Site.HomeId!=home.Str("homeId")||map?.HomeAnchor is not {} anchor||walk.Paused)return false;
        return walk.Position.Distance(anchor)<=home.At("entry").Num("entryRadiusMeters",40);
    }
    (string,string,Action)[] VillageMenu(){
        List<(string,string,Action)> menu=[("Center","hud_gui_recenter",()=>map?.CenterCamera()),("Home","hud_gui_home",()=>_=OpenHousing())];
        if(map?.Village!=null)menu.Add((villageWalk==null?"Your Player Village":"Village Movement","hud_gui_location",VillageControls));
        if(villageWalk is {Paused:true} walk)menu.Add(("Reconnect","hud_gui_location",()=>{if(worldLifetime!=null)_=RecoverVillage(walk.Site,worldLifetime.Token);}));
        if(villageWalk!=null)menu.Add(("Return to Outdoor Map","hud_gui_location",()=>_=ChangeVillage(false)));
        return menu.ToArray();
    }
}
