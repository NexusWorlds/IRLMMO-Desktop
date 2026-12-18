using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string FieldPath="/api/game/abilities/world-actions";
    sealed record FieldMenu(PetVisual? Pet,bool Recovery,List<MapAction> Items,ContractRing Ring);
    FieldMenu? fieldMenu;
    JsonNode? projection;
    long projectedAt,completeAt,nextFieldUpdate;
    int fieldRequest;
    string lastCompletion="";
    int completionAttempts;
    bool fieldBusy,fieldLoading;
    Task fieldWork=Task.CompletedTask;
    bool FieldReady=>worldLifetime!=null&&SelfAnchor()!=null&&!changingRoom&&sessionOverlay==null&&indoor?.Editing!=true;
    void ResetFieldActions(){
        lastCompletion="";completionAttempts=0;
        fieldRequest++;projection=null;completeAt=0;fieldBusy=fieldLoading=false;
        if(fieldMenu!=null&&tradePrompt==fieldMenu.Ring)CloseTradePrompt();
        fieldMenu=null;
        if(petCard!=null)hud?.Children.Remove(petCard);
        cardVitals=null;petCard=null;cardPet=null;petHealth=new PetHealth();
    }
    void OpenPetCommands(){
        if(map?.ActiveClassPet is {} pet&&FieldPolicy.CompanionClass(ActiveClassKey))OpenField(pet,false);
    }
    void OpenField(PetVisual? pet,bool recovery){
        if(!FieldReady||tradePrompt!=null||gameplayBusy)return;
        if(preview||api is not {SignedIn:true}){ShowInteractionNotice("Connect to the game to use class actions.");return;}
        Point? Anchor()=>!FieldReady||pet!=null&&!FieldPolicy.Same(pet,map?.ActiveClassPet)?null:
            pet==null||recovery?SelfAnchor():CompanionAnchor()??SelfAnchor();
        if(Anchor()==null)return;
        map!.ClearSelection();held.Clear();
        var items=new List<MapAction>();
        var ring=new ContractRing(catalog,Anchor,items,FieldChoice);
        if(pet==null||recovery)ring.AttachEffects(effects,BuffNow);
        fieldMenu=new(pet,recovery,items,ring);
        tradePrompt=ring;root.Children.Add(ring);Panel.SetZIndex(ring,1570);
        promptDismissed=()=>fieldMenu=null;
        if(!fieldBusy){completionAttempts=0;fieldWork=FieldRequest("read");}
        DrawField();
    }
    void DrawField(){
        if(fieldMenu is not {} menu||tradePrompt!=menu.Ring)return;
        if(!FieldReady||menu.Pet!=null&&!FieldPolicy.Same(menu.Pet,map?.ActiveClassPet)){CloseTradePrompt();return;}
        var choices=FieldPolicy.Commands(ActiveClassKey,fieldLoading?null:projection,menu.Pet,menu.Recovery,
            fieldBusy||fieldLoading||gameplayBusy,Environment.TickCount64-projectedAt);
        if(menu.Recovery){
            if(!PetDown&&FieldPolicy.Active(projection)==null){
                CloseTradePrompt();if(CanOpenGameTools||effects.Length>0)SelfActions();return;
            }
            choices.Insert(0,new("character","Character",true));
            if(CanOpenGameTools)choices.Add(new("admin","Admin",true));
        }
        choices.Add(new("close","Close",true));
        if(!choices.SequenceEqual(menu.Items)){
            menu.Ring.ReplaceFieldChoices(menu.Items,choices);
        }
    }
    sealed partial class ContractRing
    {
        internal void ReplaceFieldChoices(List<MapAction> current,List<MapAction> next){
            // Never complete a mouse-down on a different command after a projection refresh.
            if(armed&&pressed>=0&&(pressed>=next.Count||next[pressed].Id!=current[pressed].Id||current.Count!=next.Count||!current[pressed].Enabled)){
                armed=false;pressed=-1;if(IsMouseCaptured)ReleaseMouseCapture();
            }
            current.Clear();current.AddRange(next);InvalidateVisual();
        }
    }
    void FieldChoice(string id){
        if(fieldMenu is not {} menu)return;
        if(id=="close"){CloseTradePrompt();return;}
        DrawField();
        if(menu!=fieldMenu||!menu.Items.Any(a=>a.Id==id&&a.Enabled))return;
        if(id=="character"){CloseTradePrompt();OpenPanel("Character");return;}
        if(id=="admin"&&CanOpenGameTools){CloseTradePrompt();permissionRequest=AssistantRequest(null);return;}
        if(fieldBusy||fieldLoading||gameplayBusy)return;
        if(id is FieldPolicy.Cancel or FieldPolicy.PetCancel){
            if(FieldPolicy.Active(projection)!=null)fieldWork=FieldRequest("cancel");
            return;
        }
        var selected=FieldPolicy.Selected(projection,menu.Pet);
        if(id=="class_companion_rename"&&menu.Pet!=null&&selected!=null){RenamePet(menu.Pet,selected);return;}
        string target=menu.Pet==null?"self":selected.Str("companionId");
        if(id.StartsWith("hunter_switch_companion:",StringComparison.Ordinal)){
            target=id.Split(':',2)[1];id="hunter_switch_companion";
        }
        if(target!="")fieldWork=FieldRequest("start",id,target);
    }
    void RenamePet(PetVisual pet,JsonNode selected){
        const string doc="WorldPrompts.editor.json";
        var node=catalog.Node(doc,"ui1007")!;
        var ui=new SharedUi(catalog,doc,"Phone",node.Str("when"));
        string target=selected.Str("companionId");
        var input=new TextBox{MaxLength=24,Text=selected.Str("displayName"),Foreground=Brushes.White,CaretBrush=Brushes.White};
        ui.Values["ui.title"]="Rename "+input.Text;
        ui.Values["ui.message"]="Only the display name changes. Combat identity, abilities, progression and visuals stay the same.";
        ui.Controls["ui.custom"]=input;ui.Values["ui.custom"]="3-24 characters";
        ui.Actions["ui.negative"]=CloseTradePrompt;
        ui.Actions["ui.positive"]=()=>{
            if(input.Text.Trim().Length<3){input.Focus();return;}
            CloseTradePrompt();
            if(FieldPolicy.Same(pet,map?.ActiveClassPet)&&FieldPolicy.Selected(projection,pet).Str("companionId")==target)
                fieldWork=FieldRequest("rename",input.Text.Trim(),target);
        };
        CloseTradePrompt();ShowPrompt(ui,node);
        var button=(Button)ui.Elements["ui1006Body"];
        button.IsEnabled=input.Text.Trim().Length>=3;
        input.TextChanged+=(_,_)=>button.IsEnabled=input.Text.Trim().Length>=3;
        input.Focus();input.CaretIndex=input.Text.Length;
    }
    void TickField(){
        if(Environment.TickCount64<nextFieldUpdate)return;
        nextFieldUpdate=Environment.TickCount64+60;
        if(map!=null&&(!Equals(cardPet,map.Spectral?null:map.ActiveClassPet)||cardVitals!=petHealth.For(map.ActiveClassPet)))RefreshPetCard();
        if(!FieldReady){if(fieldMenu!=null)CloseTradePrompt();return;}
        if(completeAt>0&&Environment.TickCount64>=completeAt&&!fieldBusy&&!fieldLoading&&!gameplayBusy)
        {
            var id=FieldPolicy.Active(projection).Str("clientActionId");
            if(id!=lastCompletion){lastCompletion=id;completionAttempts=0;}
            if(++completionAttempts<=2)fieldWork=FieldRequest("complete");
            else{completeAt=0;ShowInteractionNotice("Cast still pending. Reopen the menu to refresh.");}
        }
        DrawField();
    }
    async Task FieldRequest(string mode,string ability="",string target=""){
        if(!FieldReady||fieldBusy||gameplayBusy||worldLifetime==null||api is not {SignedIn:true} client)return;
        var ct=worldLifetime.Token;
        bool read=mode=="read",rename=mode=="rename";
        string owner=MyCharacterId,session=client.SessionId,key=ActiveClassKey;
        int gen=worldGeneration;
        var pet=map?.ActiveClassPet;
        var active=FieldPolicy.Active(projection);
        string action=active.Str("clientActionId");
        if(mode is "complete" or "cancel"){
            if(action=="")return;
            ability=active.Str("abilityId");target=active.Str("targetKey");
        }
        int serial=++fieldRequest;
        bool Current()=>serial==fieldRequest&&worldGeneration==gen&&api==client&&client.SignedIn&&session==client.SessionId&&
            !ct.IsCancellationRequested&&owner==MyCharacterId&&ActiveClassKey==key&&FieldReady;
        fieldLoading=read;fieldBusy=!read;completeAt=0;DrawField();
        bool recover=false;
        try{
            JsonNode response;
            if(read)response=await client.GetAsync(FieldPath,ct);
            else{
                object body=mode switch{
                    "start"=>new{clientActionId=Guid.NewGuid().ToString(),abilityId=ability,targetKey=target},
                    "rename"=>new{companionId=target,displayName=ability},
                    _=>new{clientActionId=action}
                };
                response=await client.SendAsync(rename?HttpMethod.Put:HttpMethod.Post,rename?"/api/game/class-companion/name":FieldPath+"/"+mode,
                    body,ct:ct,acceptedStatus:HttpStatusCode.Conflict);
            }
            if(!Current())return;
            var data=response.At("projection")??response;
            if(!key.Equals(data.Str("classId"),StringComparison.OrdinalIgnoreCase)||data.Str("characterId",owner)!=owner||
                pet!=null&&!FieldPolicy.Same(pet,map?.ActiveClassPet))throw new InvalidOperationException("Class or companion changed. Reopen the menu.");
            projection=data;projectedAt=Environment.TickCount64;
            petHealth.Update(pet,data,true);RefreshPetCard();
            var next=FieldPolicy.Active(data);
            if(next!=null&&DateTimeOffset.TryParse(next.Str("completesAt"),out _))
                completeAt=projectedAt+FieldPolicy.Remaining(data,next.Str("completesAt"),0)+(mode=="complete"?500:60);
            if(read)return;
            var code=response.Str("resultCode");
            if(code=="world_class_action_started")FieldCue(ability,false,target);
            else if(code is "world_class_action_completed" or "class_companion_renamed"){
                if(!rename)FieldCue(ability,true,target);
                else if(FieldPolicy.Selected(data,pet) is {} named&&named.Str("companionId")==target&&pet!=null)
                    map!.ActiveClassPet=pet with {Name=named.Str("displayName")};
                nextVitalsRead=0;
                await Task.Delay(250,ct);
                if(!Current())return;
                var snapshot=await LoadCharacterDataAsync(ct,panels.ContainsKey("Character"));
                if(!Current()||snapshot.Str("characterId")!=owner||snapshot.At("currentClass").Str("classId")!=key)return;
                ApplyClassSheet(snapshot);
                if(panels.ContainsKey("Character")){panelData["Character"]=snapshot;RenderCharacter(snapshot);}
                lastActors=DateTime.MinValue;
            }else if(code is not ("world_class_action_cancelled" or "world_class_action_idempotent"))
                ShowInteractionNotice(response.Str("message","Action unavailable."));
        }catch(Exception ex){
            if(Current()){
                projection=null;completeAt=0;
                ShowInteractionNotice(ex is ApiException or InvalidOperationException?ex.Message:read?"Actions unavailable. Reopen the menu to retry.":"Unable to confirm the action. Refreshing server state.");
                recover=!read;
            }
        }finally{
            if(serial==fieldRequest){
                fieldLoading=fieldBusy=false;
                if(Current())DrawField();
            }
        }
        if(recover&&Current())await FieldRequest("read");
    }
    void FieldCue(string ability,bool resolved,string target){
        if(worldFeedback==null||map==null||SelfAnchor() is not {} source)return;
        string tint=ability switch{
            "hunter_revive_companion" or "necromancer_reanimate"=>"5BA4FF",
            "priest_blessing_of_resolve" or "paladin_blessing_of_courage" or "bard_steadying_refrain"=>"B46CFF",
            "priest_mend" or "paladin_renewing_light" or "bard_restorative_refrain" or "chloromancer_green_mend" or
            "hunter_tend_companion" or "necromancer_mend_undead"=>"43E077",_=>""
        };
        if(tint=="")return;
        if(!resolved){
            map.MagicUntil=Environment.TickCount64+750;
            worldFeedback.Show(tint=="5BA4FF"?"ASTRAL":"CASTING",source,false,tint);return;
        }
        var end=target=="self"?source:CompanionAnchor()??source;
        int delay=target=="self"?0:420;
        if(delay>0)worldFeedback.Show("BOLT",source,false,tint,destination:end);
        if(tint=="5BA4FF"){worldFeedback.Show("ASTRAL",end,false,delay:delay);delay+=180;}
        worldFeedback.Show(tint=="B46CFF"?"BUFF":"HEALING",end,false,tint=="B46CFF"?tint:"",delay);
    }
}
