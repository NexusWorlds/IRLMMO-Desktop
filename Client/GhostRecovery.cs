using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // One lifetime per world. Never let an old GET undo a later accepted revival.
    private sealed class Recovery
    {
        internal JsonNode? Revival,Keepers;
        internal DateTimeOffset? Grace,LastTime;
        internal readonly CombatClock Clock=new();
        internal long NextRead,NextDraw,NextMarkers;
        internal int Revision;
        internal bool Reading,Busy;
        internal string Action="",Layout="",NoticeKey="";
        internal FrameworkElement? Notice;
        internal TextBlock? Countdown;
        internal readonly StackPanel Stack=new(){HorizontalAlignment=HorizontalAlignment.Right,MaxWidth=390};
        internal bool HasOffer=>Revival.At("incomingOffer")!=null||Revival.At("outgoingOffer")!=null;
    }
    private Recovery recovery=new();
    private FrameworkElement? lanternDialog;

    private void SetupRecovery(){
        recovery=new();lanternDialog=null;
        hud!.Children.Add(recovery.Stack);
        Panel.SetZIndex(recovery.Stack,4);
        if(!preview){
            if(Veilkeeper.Ghost(sheet.At("character")))SetGhost(true);
            _=ReadRecoveryAsync();
        }
    }
    private void SetGhost(bool ghost){
        if(map==null||map.Spectral==ghost)return;
        map.Spectral=ghost;map.ClearSelection();held.Clear();
        ClosePanel("NPC");CloseHudMenu();
        if(ghost){
            recovery.Grace=null;recovery.NextMarkers=0;
            _=map.PrepareVeilAsync();
        }else{
            map.Keepers=[];recovery.Keepers=null;CloseLantern();
            var at=map.PlayerEffectPoint+new Vector(0,14.4);
            worldFeedback?.Show("ASTRAL",at,false);worldFeedback?.Show("HEALING",at,false,delay:180);
            lastActors=lastHeartbeat=DateTime.MinValue;
            nextVitalsRead=0;
            if(!preview&&worldLifetime!=null)_=RefreshAfterRewardAsync(worldGeneration,worldLifetime.Token);
        }
        map.RefreshActorPositions(Environment.TickCount64);
    }
    private void ObserveRecovery(JsonNode? state,bool keeperRoster=false){
        if(state==null||map==null)return;
        var r=recovery;
        var time=Veilkeeper.Date(state,"serverTimeUtc");
        if(time!=null&&r.LastTime>time)return;
        if(time!=null){r.Clock.Observe(state);r.LastTime=time;}
        if(!keeperRoster)r.Revival=state;
        if(Veilkeeper.Ghost(state)){
            SetGhost(true);
            if(keeperRoster){
                r.Keepers=state;map.Keepers=Veilkeeper.Parse(state);
                map.RefreshActorPositions(Environment.TickCount64);
            }
        }else if(state.Str("lifeState")=="alive"||state.Str("worldState")=="veil_grace"){
            r.Grace=state.Str("worldState")=="veil_grace"?Veilkeeper.Date(state,"veilGraceExpiresAt"):null;
            SetGhost(false);
        }
        UpdateRecoveryHud();
    }
    private void RecoveryTick(){
        if(CombatOwnsInput||map==null||worldLifetime==null)return;
        long now=Environment.TickCount64;
        if(now>=recovery.NextDraw){UpdateRecoveryHud();recovery.NextDraw=now+125;}
        if(!preview&&IsActive&&!recovery.Reading&&!recovery.Busy&&now>=recovery.NextRead)_=ReadRecoveryAsync();
    }
    private async Task ReadRecoveryAsync(){
        if(preview||worldLifetime==null||map==null||CombatOwnsInput||recovery.Busy||recovery.Reading)return;
        var r=recovery;var revision=r.Revision;var ct=worldLifetime.Token;
        bool Valid()=>r==recovery&&revision==r.Revision&&!ct.IsCancellationRequested&&map!=null&&!CombatOwnsInput;
        r.Reading=true;long start=Environment.TickCount64;
        try{
            try{
                var revival=await api!.GetAsync("/api/game/revival",ct);
                if(!Valid())return;
                ObserveRecovery(revival);
            }catch(Exception ex)when(ex is not OperationCanceledException&&Valid()&&map.Spectral){
                ShowInteractionNotice(ex.Message);
            }
            if(Valid()&&map!.Spectral&&start>=r.NextMarkers){
                var markers=await api!.GetAsync("/api/game/veilkeepers",ct);
                if(!Valid())return;
                ObserveRecovery(markers,true);r.NextMarkers=start+5000;
            }
        }catch(OperationCanceledException){}
        catch(Exception ex){if(Valid()&&map!.Spectral)ShowInteractionNotice(ex.Message);}
        finally{
            r.Reading=false;
            if(r.Revision==revision)r.NextRead=start+(map?.Spectral==true||r.HasOffer?1800:10000);
        }
    }
    private Task KeeperActionAsync(WorldActor actor,string action){
        if(actor.Keeper==null||map?.Spectral!=true||!actor.Keeper.Actions(actor,map.Position).Any(a=>a.Id==action&&a.Enabled))return Task.CompletedTask;
        return action switch{
            "return_to_life"=>RecoveryActionAsync("return",actor.Id),
            "talk"=>LanternAsync(actor.Id,"talk"),
            _=>Task.CompletedTask
        };
    }
    private async Task RecoveryActionAsync(string action,string id=""){
        if(worldLifetime==null||map==null||CombatOwnsInput||recovery.Busy||preview)return;
        var r=recovery;var ct=worldLifetime.Token;
        if((action is "call" or "self" or "return")&&!map.Spectral)return;
        if(action is "accept" or "decline" or "cancel"){
            var offer=r.Revival.At(action=="cancel"?"outgoingOffer":"incomingOffer");
            if(offer.Str("offerId")!=id||!offer.Bool(action switch{"accept"=>"canAccept","decline"=>"canDecline",_=>"canCancel"}))return;
            if(offer.Str("status")=="pending"&&Veilkeeper.Date(offer,"expiresAt")<=r.Clock.Now)return;
        }
        if(action=="call"&&!Veilkeeper.CanCall(r.Keepers,r.Clock.Now)||action=="self"&&!r.Revival.Bool("canSelfRevive"))return;
        r.Busy=true;r.Action=action;r.Revision++;UpdateRecoveryHud();
        try{
            var response=await RecoveryApi.ActAsync(api!,action,id,ct);
            if(r!=recovery||ct.IsCancellationRequested||map==null)return;
            if(response.At("roster") is {} roster)ObserveRecovery(roster,action is "call" or "return");
            ShowInteractionNotice(response.Str("message",action is "class_offer" or "lantern_offer"?"Revival offer sent.":map.Spectral?"Checking the Veil.":"Returned to life · Veil Grace protects you briefly."));
        }catch(OperationCanceledException){}
        catch(Exception ex){if(r==recovery)ShowInteractionNotice(ex.Message);}
        finally{
            r.Revision++;r.Busy=false;r.Action="";r.NextRead=r.NextMarkers=0;
            if(r==recovery&&!ct.IsCancellationRequested){UpdateRecoveryHud();_=ReadRecoveryAsync();}
        }
    }
}
