using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    internal static bool CanEnterHall(JsonNode? data,string character,bool temporary=false){
        var guild=data.At("guild");var progress=guild.At("progression");
        var member=guild.Rows("members").FirstOrDefault(m=>m.Str("characterId").Equals(character,StringComparison.OrdinalIgnoreCase));
        var housing=progress.Rows("features").FirstOrDefault(f=>f.Str("key")=="guild.feature.housing.v1");
        return !string.IsNullOrWhiteSpace(character)&&guild.Str("guildId")!=""&&guild.Str("status")=="active"&&
            member.Str("role").ToLowerInvariant() is "owner" or "officer" or "member"&&(temporary||progress.Int("level")>=12&&
            (housing==null||housing.Bool("isUnlocked")&&progress.Int("level")>=housing.Int("unlockLevel")));
    }
    (string,string,Action)[] RoomMenu(IndoorView view){
        if(run is {} current){
            var exploreRows=new List<(string,string,Action)>();
            const string icon="hud_gui_location";
            var dungeon=current.Map;
            if(dungeon.Survey is {} survey){
                var reward=survey.At("reward");
                var goals=reward.Int("total")>0?$" · {reward.Int("done")}/{reward.Int("total")} goals":"";
                var offer=reward.At("offer") as JsonObject;
                if(offer!=null){
                    exploreRows.Add(($"Roll · {offer.Str("itemName")} ×{offer.Int("quantity")}",icon,()=>current.Command("roll",offer.Str("id"))));
                    exploreRows.Add(("Pass",icon,()=>current.Command("pass",offer.Str("id"))));
                }
                var nearby=dungeon.Markers.Where(n=>n.Bool("use")&&!(n.Int("kind")==3&&n.Bool("opening"))).ToArray();
                int slots=(survey.Bool("checkpoint")?3:4)-(dungeon.Interactions.Journal?1:0);
                var page=nearby.Length>slots?slots-1:slots;
                if(dungeon.ActionOffset>=nearby.Length)dungeon.ActionOffset=0;
                foreach(var marker in nearby.Skip(dungeon.ActionOffset).Take(offer==null?page:0)){
                    string title=marker.Bool("locked")?"Locked":marker.Int("kind") switch{7 or 8=>"Travel",9=>"Open",10=>"Gather",11=>marker.Str("style")=="Pickup"?"Collect":"Rescue",_=>"Use"};
                    exploreRows.Add((title+" · "+marker.Str("name"),icon,()=>current.Command(marker.Int("kind")==10?"beginHarvest":"use",marker.Str("id"))));
                }
                if(offer==null&&nearby.Length>slots)exploreRows.Add(("More nearby",icon,()=>{
                    dungeon.ActionOffset=dungeon.ActionOffset+page>=nearby.Length?0:dungeon.ActionOffset+page;
                    ActivateHudButton("location");
                }));
                exploreRows.Add((dungeon.Expanded?"Minimap":"Map · "+survey.Str("area")+goals,icon,()=>{dungeon.Expanded=!dungeon.Expanded;RenderTracker();view.InvalidateVisual();}));
                if(dungeon.Interactions.Journal)exploreRows.Add(("Adventure Journal",icon,()=>OpenDungeonJournal()));
                if(survey.Bool("checkpoint"))exploreRows.Add(("Return to checkpoint",icon,()=>current.Command("checkpoint")));
            }
            exploreRows.Add(("Leave Dungeon",icon,()=>current.Command("leave")));return exploreRows.ToArray();
        }
        if(!view.Ready)return [("Leave "+view.Place,"hud_gui_location",()=>_=TravelRoom(false))];
        if(view.Cottage)return CottageMenu(view);
        if(view.Hall&&view.Editing)return DecorationMenu(view);
        var door=view.Scene!.Nearest(view.Local.Location);
        int max=view.Roster.Int("maximumOccupants");
        string occupants=max>0?$"Occupants {view.Roster.Int("currentOccupants",view.Roster.Rows("occupants").Count())}/{max}":"Occupants";
        List<(string,string,Action)> choices=[
            (view.Hall?view.DoorLabel(door):"Leave Tavern","hud_gui_location",()=>{
                if(!view.Hall)_=TravelRoom(false);
                else if(door==null)ShowInteractionNotice("Walk to a door or staircase and click the ring.");
                else _=UseRoomDoor(view,door);
            }),
            (occupants,"hud_gui_social",()=>ShowOccupants(view)),
            (RoomVoiceLabel(view),"hud_gui_party",()=>OpenRoomVoice(view))];
        if(view.Hall&&view.Local.Zone=="front_yard")choices.Add(("Courtyard star","icon_frostlight_bell",()=>view.StarOpen?.Invoke()));
        if(view.Hall){
            if(view.CanDecorate)choices.Add(("Edit Mode","hud_gui_home",()=>_=BeginDecoration(view)));
            else choices.Add(("View Furnishings","hud_gui_home",()=>ShowOccupants(view,true)));
        }
        return choices.ToArray();
    }
    void ShowOccupants(IndoorView view,bool furniture=false,int page=0){
        if(indoor!=view)return;
        var names=furniture?view.Furnishings.Rows("furnishings").Select(f=>f.Str("displayName")).ToArray():
            view.Roster.Rows("occupants").Select(n=>SafeName(n.Str("displayName"))+"  ·  "+(view.Hall?"Guild member":"Adventurer")+"  ·  "+(view.Rooms.GetValueOrDefault(n.Str("zoneKey"))?.Name??"Interior")+"  ·  "+n.Str("connectionState").Replace('_',' ')).ToArray();
        var message=string.Join("\n",names.Skip(page*2).Take(2));
        var title=furniture?"Furnishings":(view.Hall?"Guild Hall":"Tavern Players")+"  "+names.Length+" / "+view.Roster.Int("maximumOccupants",50);
        bool more=names.Length>(page+1)*2;
        TradeQuestion(furniture?"ui910":"ui935",()=>{
            if(!more&&!preview&&homeHub!=null&&worldLifetime!=null)_=RequestRoom(view,homeHub,furniture?"RequestFurnishings":"RequestOccupancy",worldLifetime.Token);
            ShowOccupants(view,furniture,more?page+1:0);
        },title,message==""?"No entries to display.":message,doc:"ServicePrompts.editor.json",positive:more?"Next":"Refresh");
    }
    async Task RequestRoom(IndoorView view,HubConnection hub,string action,CancellationToken ct){
        try{if(homeHub==hub)await hub.InvokeAsync(action,view.Local.Id,ct);}
        catch{if(!ct.IsCancellationRequested)ReconnectRoom(view,hub);}
    }
    void SwitchFloor(IndoorView view,JsonNode result){
        if(indoor!=view||result.Str("homeId")!=view.Home||!view.Local.ChangeZone(result,view.Rooms))return;
        if(view.Cottage)ResetHousing();
        if(bank!=null)ClosePanel("Guild");
        CloseHudMenu();CloseTradePrompt();held.Clear();view.Activate();interactionNotice=null;lastStep=Environment.TickCount64;
        if(homeHub is {} hub&&worldLifetime!=null){
            _=RequestRoom(view,hub,"RequestOccupancy",worldLifetime.Token);
            _=RequestRoom(view,hub,"RequestServices",worldLifetime.Token);
        }
        RefreshStatus();nextPresence=0;
    }
    async Task UseRoomDoor(IndoorView view,IndoorScene.Door door){
        if(view.Editing||housingBusy||bank?.Busy==true||indoor!=view||!view.Ready||changingFloor||changingRoom||!view.Scene!.Doors.Contains(door)||worldLifetime==null)return;
        if(!door.Near(view.Local.Location)){ShowInteractionNotice("Move closer to "+view.DoorLabel(door)+".");return;}
        if(door.Exit){
            if(view.Local.Zone!="front_yard")return;
            TradeQuestion("ui924",()=>{
                if(indoor==view&&view.Local.Zone=="front_yard"&&door.Near(view.Local.Location))_=TravelRoom(false);
            },view.Cottage?(view.Owner?"Exit Home":"Leave Visit"):"Leave Guild Hall",view.Owner?"Return to the world map and close this visit for all guests?":"Return to the world map?",doc:"ServicePrompts.editor.json",positive:"Leave");return;
        }
        var ct=worldLifetime.Token;var hub=homeHub;var local=view.Local;
        bool rejoin=voiceTarget?.Proximity==true&&voice!=null;
        bool muted=voice?.Muted==true,deaf=voice?.Deaf==true;
        changingFloor=true;held.Clear();CloseHudMenu();
        try{
            if(voiceTarget?.Proximity==true)await LeaveVoice();
            if(preview){
                var dest=view.Rooms[door.Target];
                var entry=dest.Doors.Single(d=>d.Target==local.Zone);
                var arrival=dest.Spawn;
                if(!entry.Near(arrival)&&(entry.Anchor-arrival).Length>300){
                    var inward=arrival-entry.Anchor;inward.Normalize();
                    var candidate=entry.Anchor+inward*120;
                    if(dest.Allowed(candidate))arrival=candidate;
                }
                SwitchFloor(view,new JsonObject{["instanceId"]=local.Id,["homeId"]=view.Home,["characterId"]=local.Character,
                    ["zoneKey"]=dest.Zone,["floorId"]=dest.Floor,["zoneRevision"]=local.Revision+1,["stateVersion"]=local.Version+1,
                    ["positionXCm"]=(int)arrival.X,["positionYCm"]=(int)arrival.Y});
                return;
            }
            if(hub==null)return;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(12000);
            while(movingInRoom>0)await Task.Delay(20,timeout.Token);
            if(!view.Ready||hub!=homeHub||!view.Scene!.Doors.Contains(door))return;
            if(local.Move(view.Scene,default,0) is {} stop)await RoomCommand(view,hub,stop,timeout.Token);
            if(hub!=homeHub||!view.Ready)return;
            if(!door.Near(local.Server))throw new InvalidOperationException("Move closer to the door.");
            var reply=await hub.InvokeAsync<JsonNode>("TransitionZone",local.Transition(door),timeout.Token);
            if(ct.IsCancellationRequested||hub!=homeHub)return;
            SwitchFloor(view,reply);
            if(local.Zone!=door.Target)throw new InvalidOperationException("The server did not confirm this door.");
        }catch(Exception ex){
            if(!ct.IsCancellationRequested&&indoor==view){
                ShowInteractionNotice(ex is InvalidOperationException?ex.Message:"Unable to change rooms. Refreshing the room.");
                if(hub!=null)ReconnectRoom(view,hub);
            }
        }finally{
            if(!ct.IsCancellationRequested&&indoor==view){
                changingFloor=false;
                if(rejoin&&view.Ready&&IsActive&&voiceTarget==null)await JoinVoice(true,muted,deaf);
            }
        }
    }
    void OpenRoomService(IndoorView view,JsonNode service){
        if(indoor!=view||!view.CanReach(service))return;
        if(view.Cottage){OpenCottageService(view,service);return;}
        if(service.Str("serviceType")=="shared_storage"&&view.Local.Zone=="treasury")_=OpenBank(view,service);
        else ShowInteractionNotice(service.Str("displayName","This service")+" is not available on desktop yet.");
    }
    void TalkStaff(IndoorView view,string role){
        if(view!=indoor||!view.Tavern)return;
        if(role=="board"){
            if((view.Local.DisplayLocation-new Point(-1230,1740)).Length>350)ShowInteractionNotice("Move closer to the Wanted Board.");
            else if(finder==null)ShowInteractionNotice("Sign in to use the Wanted Board.");
            else finder.Board();
            return;
        }
        if(role!="merrick"){
            if(mercs==null)ShowInteractionNotice("Sign in to manage mercenary contracts.");
            else mercs.Staff(role);
            return;
        }
        ClosePanel("NPC");OpenPanel("NPC");held.Clear();
        npcObjective=null;
        npcTarget=new WorldActor("Merrick Copperkeg",default,"npc","merrick_copperkeg",view.BartenderAppearance.DeepClone(),Npc:new("Bartender","",5.5,true,false,""));
        RenderNpcTalk(JsonNode.Parse("""{"isLanding":true,"speakerText":"A warm seat and a cold drink. What brings you in?","choices":[{"id":"explore_dungeons","label":"I'm looking to explore some dungeons"}]}""")!);
    }
}
