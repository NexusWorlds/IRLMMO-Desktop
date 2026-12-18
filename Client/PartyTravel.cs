using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

internal static class PartyTravel
{
    internal const double MaximumStepMeters=1.2;
    internal const string Path="/api/game/party/local-session";
    internal static bool Active(JsonNode? session)=>session.Str("sessionId")!=""&&session.Str("status","active").Equals("active",StringComparison.OrdinalIgnoreCase);
    internal static GeoPoint Point(JsonNode? session,string key)=>new(session.Num(key+"Latitude",double.NaN),session.Num(key+"Longitude",double.NaN));
    internal static bool InRange(JsonNode session,GeoPoint point)=>point.Valid&&Point(session,"anchor") is {Valid:true} anchor&&anchor.Distance(point)<=session.Num("maximumRadiusMeters",50);
    internal static GeoPoint Limit(GeoPoint from,GeoPoint to,double maximum){
        double distance=from.Distance(to);
        if(distance<=maximum)return to;
        var fraction=maximum/distance;
        return new(from.Latitude+(to.Latitude-from.Latitude)*fraction,Math.IEEERemainder(from.Longitude+Math.IEEERemainder(to.Longitude-from.Longitude,360)*fraction,360));
    }
    internal static JsonObject? Move(JsonNode session,GeoPoint target,double angle){
        var current=Point(session,"current");double distance=current.Distance(target);
        if(!Active(session)||!current.Valid||!InRange(session,target)||distance<.05||!long.TryParse(session.Str("stateVersion"),out var version))return null;
        double step=Math.Min(1,MaximumStepMeters/distance);
        long.TryParse(session.Str("movementSequence"),out var seq);
        return new(){["sessionId"]=session.Str("sessionId"),["expectedStateVersion"]=version,["movementSequence"]=seq+1,
            ["latitude"]=current.Latitude+(target.Latitude-current.Latitude)*step,["longitude"]=Math.IEEERemainder(current.Longitude+Math.IEEERemainder(target.Longitude-current.Longitude,360)*step,360),
            ["facingDegrees"]=((int)Math.Round(angle)%360+360)%360};
    }
}

public sealed partial class MainWindow
{
    private JsonNode? tetherState,tether;
    private bool tetherBusy,tetherMoving,tetherReading;
    private long nextTether,nextStep;
    private double visitLatency=.085;
    private double VisitSpeed(double requested)=>Math.Min(requested,PartyTravel.MaximumStepMeters/Math.Max(.05,visitLatency));
    private void AnimateVisit(double dt){
        if(tether==null||map==null||movement==null)return;
        var accepted=map.Position;
        // Bound queued input even during a long request. Interaction tests and
        // cell updates always read Position, never this display-only prediction.
        if(!PartyTravel.InRange(tether,movement.Position)){ExitTether("client_boundary");return;}
        movement.Restore(PartyTravel.Limit(accepted,movement.Position,2));
        var visual=PartyTravel.Limit(map.DisplayPosition,movement.Position,Math.Clamp(dt,0,.1)*Movement.SpeedForZoom(map.Zoom)*1.25);
        map.DisplayTravel(visual);
    }
    private int tetherRevision;
    private Movement? outdoor;
    private string selectedMember="";
    private bool CanVisitMember(JsonNode member)=>!AtBoss&&!VillageMode&&!InRoom&&member.Str("memberKind")!="party_assistant"&&member.Str("connectionState")!="offline"&&member.Str("characterId")!=MyCharacterId&&
        tether==null&&!tetherBusy&&tetherState.Rows("targets").Any(t=>t.Str("characterId")==member.Str("characterId")&&t.Bool("canTeleport"));
    private void RenderMember(JsonNode member){
        selectedMember=member.Str("characterId");var id=selectedMember;
        socialScene="Party member";var name=SafeName(member.Str("displayName"));
        var ui=SocialUi(socialScene,name,ClassLevel(member));
        ui.Values["social.details"]=string.Join("   ·   ",new[]{"connectionState","lifeState","worldState"}.Select(k=>member.Str(k)).Where(s=>s!="").Distinct().Select(s=>EquipmentRequirements.Humanize(s)));
        ui.Values["social.back"]="Back to roster";ui.Actions["social.back"]=()=>RenderSocial("Party roster");
        bool other=id!=""&&id!=MyCharacterId&&member.Str("memberKind")!="party_assistant";
        if(other&&member.Str("connectionState")!="offline")EnableAction(ui,"social.tellMember","Send Tell",true,()=>StartTell(new(name,Character:id)));
        else ui.Hidden.Add("tellMember");
        var target=tetherState.Rows("targets").FirstOrDefault(t=>t.Str("characterId")==id);
        ui.Hidden.UnionWith(["teleport","exitTether","tetherReasonBody"]);
        if(tether.Str("anchorCharacterId")==id){ui.Hidden.Remove("exitTether");EnableAction(ui,"social.exitTether","Return to outdoor map",!tetherBusy,()=>ExitTether());}
        else if(CanVisitMember(member)){
            ui.Hidden.Remove("teleport");EnableAction(ui,"social.teleport","Teleport to player",true,()=>{
                socialScene="Confirm action";var ask=SocialUi(socialScene,"Teleport");
                ask.Values["social.warning"]=$"Teleport to {name} and use joystick movement within a 50 m tether?";
                EnableAction(ask,"social.back","Cancel",true,()=>RenderMember(member));
                EnableAction(ask,"social.confirm","Teleport",true,()=>_=StartTether(id));ShowSharedPanel("Social",ask);
            });
        }else if(other&&target!=null&&tether==null){ui.Hidden.Remove("tetherReasonBody");ui.Values["social.tetherReason"]=InRoom?"Teleport from the outdoor map.":target.Str("blockReason","Teleport unavailable.");}
        if(other&&partyState.At("party").Bool("canDisband")){
            EnableAction(ui,"social.promote","Make leader",true,()=>ConfirmSocial("Promote "+name+" to party leader?",SocialApi.Party("promote",id),"Party roster"));
            EnableAction(ui,"social.kick","Remove from party",true,()=>ConfirmSocial("Remove "+name+" from the party?",SocialApi.Party("kick",id),"Party roster"));
        }else ui.Hidden.UnionWith(["promote","kick"]);
        ShowSharedPanel("Social",ui);
    }
    void RefreshPartyDetails(){
        if(!panels.ContainsKey("Social"))return;
        if(socialScene=="Party member"&&partyState.At("party").Rows("members").FirstOrDefault(m=>m.Str("characterId")==selectedMember) is {} member)RenderMember(member);
        else if(socialScene is "Party member" or "Party roster")RenderSocial("Party roster");
    }
    async Task ReadTether(){
        if(AtBoss||VillageMode||InRoom||tetherBusy||tetherReading||tetherMoving||worldLifetime==null||preview)return;
        var ct=worldLifetime.Token;var rev=tetherRevision;tetherReading=true;
        nextTether=Environment.TickCount64+(tether==null&&partyState.At("party")==null?15000:2000);
        try{
            var data=await api!.GetAsync(PartyTravel.Path,ct);
            if(ct.IsCancellationRequested||rev!=tetherRevision||tetherBusy||tetherMoving||sending||CombatOwnsInput)return;
            bool changed=!JsonNode.DeepEquals(tetherState.At("targets"),data.At("targets"));tetherState=data;
            if(data.At("activeSession") is {} active&&PartyTravel.Active(active))BindTether(active);
            else if(tether!=null)EndTether(data);
            if(changed)RefreshPartyDetails();
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested&&tether!=null)ShowInteractionNotice(ex.Message);}
        finally{if(!ct.IsCancellationRequested)tetherReading=false;}
    }
    async Task StartTether(string id){
        if(preview||map==null||worldLifetime==null||CombatOwnsInput||tetherBusy||tether!=null)return;
        var member=partyState.At("party").Rows("members").FirstOrDefault(m=>m.Str("characterId")==id);
        if(member==null||!CanVisitMember(member)){ShowInteractionNotice("Teleport unavailable.");return;}
        var ct=worldLifetime.Token;tetherRevision++;tetherBusy=true;held.Clear();ClosePanel("Social");map.ClearSelection();
        ShowInteractionNotice("Teleporting to "+member.Str("displayName")+"…");
        try{
            worldFeedback?.Show("CASTING",map.PlayerEffectPoint,false);worldFeedback?.Show("ASTRAL",map.PlayerEffectPoint,false,delay:900);
            await Task.Delay(2000,ct);
            if(!IsActive||CombatOwnsInput||sending||map.Spectral||!partyState.At("party").Rows("members").Any(m=>m.Str("characterId")==id)){ShowInteractionNotice("Party teleport cancelled.");return;}
            var response=await api!.PostAsync(PartyTravel.Path,new{targetCharacterId=id,clientActionId=Guid.NewGuid()},ct);
            if(ct.IsCancellationRequested)return;
            if(response.At("session") is not {} session||!PartyTravel.Active(session))throw new InvalidOperationException(response.Str("message","Teleport unavailable."));
            BindTether(session);audio.Play("TELEPORT");worldFeedback?.Show("ASTRAL",map.PlayerEffectPoint,false);worldFeedback?.Show("HEALING",map.PlayerEffectPoint,false,delay:180);
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
        finally{if(!ct.IsCancellationRequested){tetherBusy=false;nextTether=0;}}
    }
    void BindTether(JsonNode session){
        var pos=PartyTravel.Point(session,"current");
        if(map==null||movement==null||!pos.Valid||!PartyTravel.Active(session)||session.Str("visitorCharacterId",MyCharacterId)!=MyCharacterId)return;
        bool first=tether.Str("sessionId")!=session.Str("sessionId");
        if(!first&&long.TryParse(session.Str("stateVersion"),out var version)&&long.TryParse(tether.Str("stateVersion"),out var prior)&&version<prior)return;
        bool idle=!first&&!tetherMoving&&held.Count==0&&movement.Position.Distance(PartyTravel.Point(tether,"current"))<.05;
        tether=session;
        if(first){
            nextStep=0;visitLatency=.085;map.DisplayTravel(pos);outdoor??=movement;movement=new Movement(pos,double.PositiveInfinity);held.Clear();map.ClearSelection();map.CenterCamera();
            lastActors=lastHeartbeat=DateTime.MinValue;actorRequestCell=null;acceptedCell=null;world?.BlockUntilWorldStateChecked();
            ShowInteractionNotice($"Teleported to {session.Str("anchorDisplayName")}. Stay within {session.Num("maximumRadiusMeters",50)} m.");
            RefreshPartyDetails();
        }
        if(first||idle)movement.Restore(pos);
        map.Position=pos;if(radar!=null)radar.Position=pos;
    }
    void ExitTether(string reason="manual_exit"){
        if(tether==null||tetherBusy||worldLifetime==null||preview)return;
        _=ExitTetherAsync(reason,worldLifetime.Token);
    }
    async Task ExitTetherAsync(string reason,CancellationToken ct){
        tetherBusy=true;tetherRevision++;held.Clear();
        try{
            while(tetherMoving||sending)await Task.Delay(20,ct);
            var result=await api!.PostAsync(PartyTravel.Path+"/exit",new{reason},ct);
            if(ct.IsCancellationRequested)return;
            if(result.At("session") is {} active&&PartyTravel.Active(active)&&!result.Bool("returnedToGps"))BindTether(active);
            else EndTether(result);
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
        finally{if(!ct.IsCancellationRequested){tetherBusy=false;nextTether=0;RefreshPartyDetails();}}
    }
    void EndTether(JsonNode response){
        if(map==null||movement==null||outdoor==null)return;
        var pos=PartyTravel.Point(response,"return");if(!pos.Valid)pos=PartyTravel.Point(tether,"return");
        movement=outdoor;outdoor=null;tether=null;tetherRevision++;held.Clear();
        if(pos.Valid)movement.Restore(pos);
        map.DisplayTravel(null);map.Position=lastSent=movement.Position;if(radar!=null)radar.Position=map.Position;
        map.CenterCamera();map.ClearSelection();lastActors=lastHeartbeat=DateTime.MinValue;actorRequestCell=null;acceptedCell=null;
        world?.BlockUntilWorldStateChecked();ShowInteractionNotice(response.Str("message","Returned to outdoor movement."));RefreshPartyDetails();
    }
    async Task MoveTether(){
        if(tether==null||movement==null||worldLifetime==null||tetherBusy||tetherMoving||Environment.TickCount64<nextStep)return;
        if(!PartyTravel.InRange(tether,movement.Position)){ExitTether("client_boundary");return;}
        var body=PartyTravel.Move(tether,movement.Position,movement.Heading);if(body==null)return;
        var ct=worldLifetime.Token;tetherMoving=true;int rev=++tetherRevision;var start=Environment.TickCount64;bool more=false;
        try{
            var result=await api!.PostAsync(PartyTravel.Path+"/move",body,ct);
            if(ct.IsCancellationRequested||rev!=tetherRevision)return;
            if(result.Bool("returnedToGps")||!PartyTravel.Active(result.At("session"))){EndTether(result);return;}
            BindTether(result.At("session")!);
            if(result.Bool("accepted")){
                visitLatency=.8*visitLatency+.2*Math.Clamp((Environment.TickCount64-start)/1000d,.02,.6);
                more=true;
            }
            if(result.Str("result")=="party_tether_move_rate_limited")nextStep=Environment.TickCount64+150;
            else if(!result.Bool("accepted")&&result.Str("result") is not ("party_tether_state_conflict" or "party_tether_sequence_conflict")){
                held.Clear();movement.Restore(map!.Position);ShowInteractionNotice(result.Str("message","Tether position corrected."));
            }
        }catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested){held.Clear();movement.Restore(map!.Position);nextStep=Environment.TickCount64+1500;nextTether=0;ShowInteractionNotice("Party tether paused while reconnecting.");}}
        finally{if(!ct.IsCancellationRequested)tetherMoving=false;}
        if(more&&!ct.IsCancellationRequested&&!CombatOwnsInput)_=MoveTether();
    }
}
