using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string HomeApi="/api/game/home";
    bool housingBusy;
    bool viewingHousing=>housingBusy||panels.ContainsKey("Housing")||indoor?.Editing==true;
    void ResetHousing(){
        if(panels.ContainsKey("Housing")){CloseTradePrompt();ClosePanel("Housing");}
        if(indoor is {} view&&(view.Cottage||view.Hall))view.ClearEdit();
        housingBusy=false;
    }
    void HousingPanel(string id,string title,StackPanel rows,WindowForm? form=null){
        mailRefresh=null;
        if(form==null)new WindowForm(catalog,id).ApplyRows(rows);
        openEquipmentService=null;held.Clear();CloseHudMenu();
        if(!panels.ContainsKey("Housing"))OpenPanel("Housing");
        if(!panels.TryGetValue("Housing",out var frame))return;
        BringFront(frame);
        var ui=PanelUi("Housing",catalog.Node("Windows.editor.json",id)!.Str("when"));
        ui.Values["ui.heading"]=title;ui.Actions["ui.close"]=()=>ClosePanel("Housing");
        ui.Factories["ui.list"]=(w,h)=>new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        ShowSharedPanel("Housing",ui,id);
    }
    static void HomeRow(StackPanel list,string caption,Action action,bool primary=false){
        var button=Button(caption,action,primary);button.Tag=primary?"primary":"secondary";button.Margin=new Thickness(3,4,3,4);list.Children.Add(button);
    }
    void HomeText(StackPanel list,string text,bool heading=false){
        var label=Label(text,heading?16:14,heading?cream:muted,heading);
        label.Tag=heading?"section":"body";label.TextWrapping=TextWrapping.Wrap;label.Margin=new Thickness(6);list.Children.Add(label);
    }
    void HomeConfirm(string title,string text,string yes,Action action,string? id=null){
        if(id==null)ConfirmAction(title,text,yes,action);
        else TradeQuestion(id,action,title,text,doc:"ServicePrompts.editor.json",positive:yes,negative:"Cancel");
    }

    // A single request owns the panel until it finishes. A new world or a
    // dismissed panel invalidates replies, including delayed mutation results.
    async Task HousingRequest(IndoorView? view,Func<CancellationToken,Task<Action>> request,Action? retry=null){
        if(housingBusy||gameplayBusy||worldLifetime==null||view!=indoor||changingRoom||changingFloor)return;
        if(preview){ShowInteractionNotice("Sign in to use this home service.");return;}
        var ct=worldLifetime.Token;var rev=view?.Local.Revision;
        if(!panels.ContainsKey("Housing"))HousingPanel("ui250","Housing",Stack(Label("Loading...",14,muted)));
        if(!panels.TryGetValue("Housing",out var panel))return;
        housingBusy=true;held.Clear();panel.IsEnabled=false;
        bool Current()=>!ct.IsCancellationRequested&&view==indoor&&rev==view?.Local.Revision&&panels.GetValueOrDefault("Housing")==panel;
        Action? next=null;
        try{next=await request(ct);}
        catch(Exception ex){
            if(!Current())return;
            var list=Stack(Label(ex is ApiException?ex.Message:"Could not confirm the request. Refresh before trying again.",14,cream));
            if(retry!=null)HomeRow(list,"Refresh",retry);
            HousingPanel("ui250","Housing",list);
        }finally{if(!ct.IsCancellationRequested){housingBusy=false;panel.IsEnabled=true;}}
        if(Current())next?.Invoke();
    }
    async Task OpenHousing(HomeMarker? selected=null,string? friend=null){
        if(InRoom||tether!=null||CombatOwnsInput||map==null||tetherBusy)return;
        if(preview){
            var rows=new StackPanel();
            foreach(var plan in new[]{IndoorScene.Starter,IndoorScene.Expanded}){
                var title=plan==IndoorScene.Starter?"Starter Cottage":"Expanded Cottage";
                HomeRow(rows,title,()=>_=EnterWorldAsync(true,PreviewCottage(plan)),true);
                HomeRow(rows,"Visit "+title,()=>_=EnterWorldAsync(true,PreviewCottage(plan,false)));
            }
            HousingPanel("ui250","Home",rows);return;
        }
        await HousingRequest(null,async ct=>{
            var home=(await api!.GetAsync(HomeApi,ct)).At("home");
            if(home.At("activeInstance") is {} current)return ()=>_=EnterWorldAsync(false,current);
            JsonNode? visits=null;
            try{var result=await api.GetAsync(HomeApi+"/visitable",ct);visits=result.At("visits")??result;}
            catch(ApiException){ }
            return ()=>{
                var list=new StackPanel();var entry=home.At("entry");
                if(friend==null&&selected?.Own!=false){
                    if(home.Bool("isPlaced")){
                        if(VillageHomeAvailable(home))HomeRow(list,"Enter Home",()=>_=EnterCottage(null),true);
                        else HomeText(list,entry.Str("reason","Move closer to Home.").Replace('_',' ')+$"   Entry range {entry.Num("entryRadiusMeters",40):0} m");
                        if(map?.HomeAnchor is {} point)HomeRow(list,"Show Home on map",()=>{ClosePanel("Housing");map.ViewHome(point);});
                    }else HomeRow(list,"Choose Home Site",()=>_=PlantSite(null,false),true);
                }
                if(VillageMode||visits==null)HomeText(list,VillageMode?"Return to the outdoor map to visit another home.":"Could not load visits.");
                else{
                    var matches=visits.Rows("homes").Where(n=>n.Str("homeId")!=""&&n.Str("instanceId")!=""&&
                        (friend==null||friend==n.Str("ownerCharacterId"))&&(selected?.Own!=false||selected.Id==n.Str("homeId"))).ToArray();
                    HomeText(list,matches.Length==0?"No open homes available to visit.":"Visit Home",true);
                    foreach(var row in matches){
                        string name=SafeName(row.Str("ownerDisplayName")),id=row.Str("homeId");
                        int count=row.Int("currentOccupants"),max=row.Int("maximumOccupants",5);
                        if(row.Bool("entryAvailable")&&count<max)HomeRow(list,$"Visit {name}   {count}/{max}",()=>_=EnterCottage(id));
                        else HomeText(list,name+(count>=max?"   Full":"   Unavailable"));
                    }
                }
                HomeRow(list,"Refresh",()=>_=OpenHousing(selected,friend));
                HousingPanel("ui250","Home",list);
            };
        },()=>_=OpenHousing(selected,friend));
    }
    async Task EnterCottage(string? id){
        if(BlockBossTravel())return;
        if(InRoom||worldLifetime==null||map==null||preview||tether!=null||CombatOwnsInput||tetherBusy||gameplayBusy||tradeWriting||housingBusy)return;
        var ct=worldLifetime.Token;
        if(villageBusy||villageWalk!=null&&(id!=null||!villageWalk.Settled)){
            ShowInteractionNotice("Wait for village movement to sync before entering Home.");return;
        }
        changingRoom=true;held.Clear();map.ClearSelection();ClosePanel("Housing");tetherRevision++;
        try{
            if(voice!=null)await LeaveVoice();ct.ThrowIfCancellationRequested();
            var path=id==null?"/enter":"/visitable/"+Uri.EscapeDataString(id)+"/enter";
            var instance=(await api!.PostAsync(HomeApi+path,new{},ct)).At("instance");
            if(!ct.IsCancellationRequested)await EnterWorldAsync(false,instance);
        }catch(ApiException ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
        catch{if(!ct.IsCancellationRequested)await EnterWorldAsync(false);}
        finally{if(!ct.IsCancellationRequested)changingRoom=false;}
    }
    (string,string,Action)[] CottageMenu(IndoorView view){
        if(view.Editing)return DecorationMenu(view);
        var door=view.Scene!.Nearest(view.Local.Location);
        List<(string,string,Action)> choices=[
            (view.DoorLabel(door),"hud_gui_location",()=>{if(door!=null)_=UseRoomDoor(view,door);else ShowInteractionNotice("Move closer to a door or gate.");}),
            ($"Occupants {view.Roster.Int("currentOccupants",1)}/{view.Roster.Int("maximumOccupants",5)}","hud_gui_social",()=>{
                var list=new StackPanel();
                foreach(var row in view.Roster.Rows("occupants")){
                    var room=view.Rooms.GetValueOrDefault(row.Str("zoneKey"))?.Name;
                    HomeText(list,SafeName(row.Str("displayName"))+"   "+row.Str("role")+"   "+room+"   "+row.Str("connectionState"));
                }
                HousingPanel("ui250","Occupants",list);
            })];
        if(view.Owner){
            choices.Add(("Edit Mode","hud_gui_home",()=>_=BeginDecoration(view)));
            choices.Add(("Housing Management","hud_gui_home",()=>_=ManageCottage(view)));
            if(Staged(view).Any())choices.Add(("Housing Move Storage","hud_gui_inventory",()=>FurnitureList(view,true)));
            choices.Add(("Home Access","hud_gui_social",()=>_=HomeAccess(view)));
        }else choices.Add(("View Furnishings","hud_gui_home",()=>FurnitureList(view)));
        return choices.ToArray();
    }
    async Task HomeAccess(IndoorView view,HttpMethod? method=null,string path="",object? body=null){
        if(!view.Owner||!view.Ready||view.Editing)return;
        await HousingRequest(view,async ct=>{
            if(method!=null)await api!.SendAsync(method,HomeApi+path,body,ct:ct);
            var root=await api!.GetAsync(HomeApi+"/visitor-access",ct);
            return ()=>RenderHomeAccess(view,root.At("visitorAccess")??root);
        },()=>_=HomeAccess(view));
    }
    void RenderHomeAccess(IndoorView view,JsonNode access){
        if(access.Str("homeId")!=view.Home||!view.Owner)return;
        var list=new StackPanel();
        HomeText(list,"Who can visit while you're home?",true);
        foreach(var (preset,title) in new[]{("private","Private"),("invite_only","Invite only"),("friends","Friends"),("guild","Guild"),("friends_and_guild","Friends and guild")}){
            bool active=preset==access.Str("permissionPreset");
            HomeRow(list,(active?"Selected   ":"")+title,()=>{
                if(!active)HomeConfirm("Change Home Access",title+". Guests who lose access may be removed.","Apply",
                    ()=>_=HomeAccess(view,HttpMethod.Put,"/visitor-access/permission",new{permissionPreset=preset,expectedHomeRowVersion=access.Long("homeRowVersion")}));
            },active);
        }
        foreach(var guest in access.Rows("guests")){
            string name=SafeName(guest.Str("displayName"));
            HomeRow(list,"Remove "+name,()=>HomeConfirm("Remove guest","Send "+name+" back to the map?","Remove",
                ()=>_=HomeAccess(view,HttpMethod.Post,"/guests/"+Uri.EscapeDataString(guest.Str("characterId"))+"/kick",new{})));
        }
        HomeText(list,"Invitations last two hours. You must be home for guests to enter.");
        foreach(var invite in access.Rows("invitations")){
            HomeRow(list,"Revoke   "+SafeName(invite.Str("targetDisplayName")),()=>_=HomeAccess(view,HttpMethod.Delete,
                "/visitor-access/invitations/"+Uri.EscapeDataString(invite.Str("invitationId"))));
        }
        var people=socialState.Rows("friends").Select(f=>f.At("identity")??f).Concat(guildState.At("guild").Rows("members"));
        foreach(var person in people.Where(p=>p.Str("characterId")!=""&&p.Str("characterId")!=MyCharacterId).DistinctBy(p=>p.Str("characterId"))){
            var id=person.Str("characterId");var name=SafeName(person.Str("displayName",person.Str("characterName","Adventurer")));
            if(access.Rows("invitations").Any(i=>i.Str("targetCharacterId")==id))continue;
            HomeRow(list,"Invite   "+name,()=>HomeConfirm("Invite to Home","Allow "+name+" to visit for two hours?","Invite",
                ()=>_=HomeAccess(view,HttpMethod.Post,"/visitor-access/invitations",new{clientActionId=Guid.NewGuid(),targetCharacterId=id})));
        }
        HomeRow(list,"Refresh",()=>_=HomeAccess(view));HousingPanel("ui254","Home Access",list);
    }
    async Task ManageCottage(IndoorView view){
        if(!view.Owner||!view.Ready||view.Editing)return;
        await HousingRequest(view,async ct=>{
            var result=await api!.GetAsync(HomeApi+"/floor-plans",ct);var plans=result.At("catalogue")??result;
            return ()=>{
                var list=new StackPanel();
                var active=plans.Rows("floorPlans").FirstOrDefault(p=>p.Bool("isActive"));
                foreach(var option in plans.Rows("floorPlans")){
                    HomeText(list,option.Str("displayName")+(option.Bool("isActive")?"   Active":""),true);
                    HomeText(list,option.Str("description")+$"   {option.Int("placementLimit")} placements");
                    if(!option.Bool("isUnlocked"))HomeText(list,$"Unlock at the furniture merchant for {option.Long("goldCost")} gold.");
                    else if(active.Str("definitionKey")==IndoorScene.Starter&&option.Str("definitionKey")==IndoorScene.Expanded)
                        HomeRow(list,"Upgrade Permanently",()=>HomeConfirm("Permanent upgrade","Move to the Expanded Cottage? Placed furnishings go to Housing Move Storage. This cannot be undone.","Upgrade",
                            ()=>_=UpgradeCottage(view,plans,active!,option),"ui940"),true);
                }
                HousingPanel("ui250","Housing Management",list);
            };
        },()=>_=ManageCottage(view));
    }
    async Task UpgradeCottage(IndoorView view,JsonNode plans,JsonNode active,JsonNode target){
        if(indoor!=view||worldLifetime==null||preview||!view.Owner||view.Editing||changingRoom||housingBusy)return;
        var ct=worldLifetime.Token;changingRoom=true;
        try{
            await api!.PostAsync(HomeApi+"/floor-plans/"+IndoorScene.Expanded+"/activate",new{clientActionId=Guid.NewGuid(),
                expectedHomeRowVersion=plans.Long("homeRowVersion"),expectedCurrentLayoutRevision=active.Long("layoutRevision",view.Furnishings.Long("layoutRevision",1)),
                expectedTargetLayoutRevision=target.Long("layoutRevision",1)},ct);
            if(!ct.IsCancellationRequested)await EnterWorldAsync(false);
        }catch(ApiException ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
        catch{if(!ct.IsCancellationRequested)await EnterWorldAsync(false);}
        finally{if(!ct.IsCancellationRequested)changingRoom=false;}
    }
}
