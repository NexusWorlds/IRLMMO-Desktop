using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private (string Id,string Appearance,string Equipment,JsonNode? Social)? remotePolicy;
    private int remoteInspectionRevision;
    private long nextNotice;
    private bool partySync;
    private void RequestPartySync(){
        partySync=CombatOwnsInput;
        if(pendingAllyAbility!=""&&combatDefinitions.Rows("abilities").Any(a=>a.Str("id")==pendingAllyAbility&&a.Str("targetRule")=="ally_downed")){
            ClearAllyTargeting();CombatNotice("Party changed. Select a target again.");
        }
        nextTether=0;
        // Chat and social hubs may deliver the same change. Party actions still
        // invalidate targets immediately. Let the next tick read one fresh roster.
        nextSocialRefresh=DateTime.UtcNow.AddMilliseconds(150);
        if(!CombatOwnsInput){lastActors=lastHeartbeat=DateTime.MinValue;}
    }
    private void MultiplayerTick(){
        long now=Environment.TickCount64;
        DiscordTick(now);
        if(now>=nextNotice){nextNotice=now+250;UpdateSocialNotice();}
        if(preview||worldLifetime==null||!IsActive||CombatOwnsInput)return;
        if(now>=nextTrade)_=ReadTrade();
        if(now>=nextGuild)_=ReadGuild();
        if(!AtBoss&&!InRoom&&now>=nextTether)_=ReadTether();
    }
    private void ResetMultiplayer(){
        ResetTrade();guildState=tether=tetherState=null;outdoor=null;remotePolicy=null;
        guildLoading=guildBusy=tetherReading=tetherMoving=tetherBusy=partySync=false;
        guildScene=guildStatus=selectedMember="";nextGuild=nextStep=nextTether=nextNotice=0;
        searchRevision++;inspectionRevision++;guildRevision++;tetherRevision++;
        ClearSocialNotice();dismissedNotices.Clear();
    }
    private async Task InspectSocialAsync(WorldActor actor){
        int revision=++remoteInspectionRevision;
        remotePolicy=null;
        if(preview||worldLifetime==null||actor.AppearanceVersion==""||actor.EquipmentVersion=="")return;
        var ct=worldLifetime.Token;
        JsonNode? social;
        try{
            var result=await new ActorInteractionApi(api!).InspectAsync(actor,ct);
            social=result.At("social");
        }catch(OperationCanceledException){return;}
        catch(Exception ex){social=InspectionFallback(ex);}
        if(ct.IsCancellationRequested||revision!=remoteInspectionRevision||map?.IsSelectedPlayer(actor.Id)!=true||map.FindActor("player",actor.Id) is not {} now||now.AppearanceVersion!=actor.AppearanceVersion||now.EquipmentVersion!=actor.EquipmentVersion)return;
        remotePolicy=(actor.Id,actor.AppearanceVersion,actor.EquipmentVersion,social);
        map.InvalidateVisual();
    }
    private static JsonNode? InspectionFallback(Exception ex)=>
        ex is ApiException apiError && (int)apiError.Status is >=500 and <=599 && apiError.Code!="session_revoked"
            ? null : new JsonObject{["canInviteToParty"]=false};
    private bool CanInviteNearby(WorldActor actor,JsonNode? permissions){
        string id=actor.Id;
        bool Match(JsonNode n)=>id.Equals(n.Str("characterId"),StringComparison.OrdinalIgnoreCase);
        if(string.IsNullOrWhiteSpace(id)||id.Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase)||
            permissions.Bool("isBlockedByViewer")||socialState.Rows("blocks").Any(Match))return false;
        // A missing inspection hint lets the invitation endpoint decide. Keep explicit denials.
        var permitted=permissions.At("canInviteToParty")!=null ? permissions.Bool("canInviteToParty") : actor.PartyInvite;
        if(permitted==false)return false;
        var party=partyState.At("party");
        if(party!=null&&(!party.Bool("canInvite")||party.Rows("members").Any(Match)||
            party.Rows("members").Count(m=>!m.Str("memberKind").Equals("party_assistant",StringComparison.OrdinalIgnoreCase))>=party.Int("maximumMembers",5)))return false;
        return !partyState.Rows("outgoingInvites").Any(n=>id.Equals(n.Str("recipientCharacterId"),StringComparison.OrdinalIgnoreCase));
    }
    private string ActiveWorldClass=>sheet.At("currentClass").Str("classId",character.Str("currentClassId",sheet.At("currentClass").Str("className"))).ToLowerInvariant();
    private IReadOnlyList<MapAction> RemoteActions(WorldActor a){
        var permissions=remotePolicy is {} p&&p.Id==a.Id&&p.Appearance==a.AppearanceVersion&&p.Equipment==a.EquipmentVersion?p.Social:null;
        List<MapAction> actions=[new("inspect","Inspect",a.AppearanceVersion!=""&&a.EquipmentVersion!="")];
        if(CanInviteNearby(a,permissions))actions.Add(new("party_invite","Invite to Party",!socialBusy));
        actions.Add(new("social","Social",true));
        if(permissions.Bool("canTradeNow"))actions.Add(new("trade","Trade",!trade.Open&&!tradeWriting));
        if(guildState.At("capabilities").Bool("canInvite")&&(permissions==null?a.GuildInvite:permissions.Bool("canInviteToGuild")))
            actions.Add(new("guild_invite","Invite Guild",!guildBusy));
        if(a.Ghost&&map?.Spectral==false&&a.Id!=MyCharacterId){
            var offer=recovery.Revival.At("outgoingOffer");
            bool free=offer==null&&!recovery.Busy;
            string? status=recovery.Busy?"Offering…":offer.Str("targetCharacterId")==a.Id?"Revival Active":null;
            if(ActiveWorldClass=="priest"){
                bool enough=sheet.At("vitals").At("classResource").Num("current")>=80;
                actions.Add(new("priest_revive",status??(enough?"Revive · 80 Mana":"Need 80 Mana"),free&&enough));
            }
            if(ActiveWorldClass=="chloromancer")actions.Add(new("chloromancer_quick_rekindle",status??"Quick Rekindle",free));
            bool shard=recovery.Revival.Int("lanternShardQuantity")>0;
            actions.Add(new("offer_revival",status??(shard?"Lantern Revival":"Need Lantern Shard"),free&&shard));
        }
        actions.Add(new("close","Close",true));return actions;
    }
    private void HandlePlayerAction(WorldActor actor,string action){
        if(!RemoteActions(actor).Any(a=>a.Id==action&&a.Enabled))return;
        switch(action){
            case "trade":InviteTrade(actor.Id);break;
            case "social":_=OpenNearbySocialAsync(actor);break;
            case "guild_invite":_=GuildMutation("invites",SocialApi.Target(null,actor.Id),"Guild invitations");break;
            case "party_invite":_=MutateSocialAsync(SocialApi.Invite(null,actor.Id),"Invitations");break;
            case "offer_revival":_=RecoveryActionAsync("lantern_offer",actor.Id);break;
            case "priest_revive":case "chloromancer_quick_rekindle":_=RecoveryActionAsync("class_offer",actor.Id);break;
        }
    }
    sealed record SocialNotice(string Id,string Layout,string Heading,string Title,string Message,DateTimeOffset? Expires,Action Accept,Action? Decline=null,string Primary="Accept",string Notification="",string Secondary="Decline",bool Dismissible=true,string DismissLabel="",bool DismissOnClose=false,Action? OnClose=null);
    readonly HashSet<string> dismissedNotices=[];
    // A room change rebuilds the entire HUD. Keep just the last explicit
    // response per boss notice type, scoped to the character.
    readonly Dictionary<string,(string Owner,string Id)> bossResponses=[];
    private SocialNotice? displayedNotice;
    private FrameworkElement? socialPopup;
    private TextBlock? socialClock;
    IEnumerable<SocialNotice> SocialNotices(){
        if(finder?.Invitation is {} invitation&&bossResponses.GetValueOrDefault(invitation.Layout)!=(MyCharacterId,invitation.Id))
            yield return invitation;
        foreach(var offer in TradeNotices())yield return offer;
        foreach(var award in achievements.Values)yield return award;
        foreach(var n in socialState.Rows("notifications")){
            string id=n.Str("notificationId");
            if(string.IsNullOrWhiteSpace(id)||n.Bool("isRead")||dismissedNotices.Contains("notice:"+id))continue;
            if(Veilkeeper.Date(n,"expiresAt")<=DateTimeOffset.UtcNow)continue;
            if(SocialUpdate(n,id) is {} notice)yield return notice;
        }
    }

    static bool SameId(string a,string b)=>!string.IsNullOrWhiteSpace(a)&&a.Equals(b,StringComparison.OrdinalIgnoreCase);

    // SocialModels.fromJson and SocialNotificationPopupFactory. A retention expiry
    // filters stale records. Only actions with an actual deadline have a clock.
    SocialNotice? SocialUpdate(JsonNode n,string id){
        string type=n.Str("notificationType").Trim(),key="notice:"+id;
        string actor=SafeName(n.Str("actorDisplayName")).Trim();
        if(actor=="")actor="An adventurer";
        var payload=n.At("payload");
        string Entity(string field)=>n.Str("entityId").Trim() is {Length:>0} entity?entity:payload.Str(field);
        var expiry=Veilkeeper.Date(n,"expiresAt");
        void Friends()=>OpenSocial("Friends");
        void Party()=>OpenSocial("Party roster");
        void Guild()=>OpenGuild();
        SocialNotice Info(string layout,string heading,string title,string message,string primary="",Action? open=null)=>
            new(key,layout,heading,title,message,null,open??(()=>{}),Primary:primary,Notification:id);
        SocialNotice Invite(string layout,string heading,string title,string message,JsonNode source,Action accept,Action decline)=>
            new(key,layout,heading,title,message,expiry??Veilkeeper.Date(source,"expiresAt"),accept,decline,Notification:id,DismissLabel:"LATER");
        switch(type){
            case "":return null;
            case "party_disbanded":
                SilentNotice(id,false);return null;
            case "party_leadership_transferred":
                if(partyState==null)return null;
                var party=partyState.At("party");
                if(!SameId(party.Str("partyId"),n.Str("entityId"))||!SameId(party.Str("leaderCharacterId"),MyCharacterId)){
                    SilentNotice(id,true);return null;
                }
                return Info("ui458","Party update","You are the party leader","Party leadership has been transferred to you.","View Party",Party) with{DismissOnClose=true};
            case "friend_request_received":{
                string requestId=Entity("requestId");
                var request=socialState.Rows("incomingRequests").FirstOrDefault(r=>SameId(requestId,r.Str("requestId")));
                if(request==null)return null;
                var who=request.At("identity");
                return Invite("ui449","Friend request",SafeName(who.Str("displayName"))+"#"+who.Str("socialCode"),"Wants to add you as a friend.",request,
                    ()=>_=MutateSocialAsync(SocialApi.FriendRequest("accept",requestId),"Friends"),()=>_=MutateSocialAsync(SocialApi.FriendRequest("decline",requestId),"Friend requests")) with{Id="friend:"+requestId};
            }
            case "party_invite_received":{
                string inviteId=Entity("inviteId");
                var invite=partyState.Rows("incomingInvites").FirstOrDefault(r=>SameId(inviteId,r.Str("inviteId")));
                if(invite==null)return null;
                return Invite("ui458","Party invitation",SafeName(invite.Str("inviterDisplayName")),"Invited you to join a party. The invitation expires in two minutes.",invite,
                    ()=>_=MutateSocialAsync(SocialApi.Party("accept",inviteId),"Party roster"),()=>_=MutateSocialAsync(SocialApi.Party("decline",inviteId),"Invitations"));
            }
            case "guild_invite_received":{
                string inviteId=Entity("inviteId");
                var invite=guildState.Rows("incomingInvites").FirstOrDefault(r=>SameId(inviteId,r.Str("inviteId")));
                if(invite==null)return null;
                return Invite("ui467","Guild invitation","["+SafeName(invite.Str("guildTag"))+"] "+SafeName(invite.Str("guildName")),
                    SafeName(invite.Str("inviterDisplayName"))+" invited you to join. The invitation expires after seven days.",invite,
                    ()=>_=GuildMutation("invites/"+Enc(inviteId)+"/accept"),()=>_=GuildMutation("invites/"+Enc(inviteId)+"/decline"));
            }
            case "guild_ownership_transfer_requested":{
                string transferId=Entity("transferId");
                var transfer=guildState.At("pendingOwnershipTransfer");
                if(transfer==null||!SameId(transferId,transfer.Str("transferId"))||!guildState.At("capabilities").Bool("canAcceptOwnershipTransfer"))return null;
                string path="ownership-transfers/"+Enc(transferId)+"/";
                return Invite("ui467","Guild ownership","Ownership transfer requested",actor+" asked you to become the Guild Owner. The current Owner remains in authority until you accept.",
                    transfer,()=>_=GuildMutation(path+"accept"),()=>_=GuildMutation(path+"decline"));
            }
            case "friendship_accepted":
                return Info("ui449","New friend","Friendship accepted",actor+" accepted your friend request.","Open Social",Friends);
            case "moderation_notice":
                return Info("ui493","Safety notice","Moderation update","A private moderation notice is available in Social & Safety.","Review",()=>OpenSocial("Safety")) with{DismissLabel="ACKNOWLEDGE"};
            case "party_member_removed":
                return Info("ui458","Party update","Removed from party","You are no longer a member of that party.","View Party",Party);
            case "guild_member_removed":
                return Info("ui467","Guild update","Removed from Guild","You are no longer a member of that Guild.");
            case "guild_role_changed":
                var role=SafeName(payload.Str("role")).Trim();
                return Info("ui467","Guild role updated",role==""?"Role changed":EquipmentRequirements.Humanize(role),actor+" changed your Guild role.","Open Guild",Guild);
            case "guild_ownership_transferred":
                bool owner=guildState.At("guild").Rows("members").Any(m=>SameId(m.Str("characterId"),MyCharacterId)&&m.Str("role")=="owner");
                return Info("ui467","Guild ownership",owner?"You are the Guild Owner":"Ownership transferred","Guild ownership has been transferred and the roster authority was updated.","Open Guild",Guild);
            case "guild_disband_pending":
                return Info("ui467","Guild disband pending","24-hour cancellation window","The Owner scheduled Guild disband. Roster and Guild chat remain available while invitations and governance changes are frozen.","Open Guild",Guild) with{Expires=expiry};
            case "guild_disband_cancelled":
                return Info("ui467","Guild update","Disband cancelled","The Guild is active again and normal governance actions are available.","Open Guild",Guild);
            case "guild_disbanded":
                return Info("ui467","Guild update","Guild disbanded","The Guild has closed. Its retained chat history remains subject to normal server retention and moderation rules.");
            default:
                var title=SafeName(payload.Str("title")).Trim();
                if(title=="")title=EquipmentRequirements.Humanize(type).Trim();
                if(title=="")return null;
                var message=SafeName(payload.Str("message")).Trim();
                if(message=="")message=actor=="An adventurer"?"A new server notification is available.":actor+" • Server notification";
                return Info("ui501","Notification",title,message,"Open Social",Friends);
        }
    }
    void SilentNotice(string id,bool dismiss){
        if(dismissedNotices.Add("notice:"+id))_=AcknowledgeNotice(id,dismiss);
    }
    void ClearSocialNotice(){
        if(socialPopup!=null)root.Children.Remove(socialPopup);
        socialPopup=null;displayedNotice=null;socialClock=null;
    }
    async Task AcknowledgeNotice(string id,bool dismiss){
        if(api==null||preview&&!api.IsOfflineFixture||id==""||worldLifetime==null)return;
        var ct=worldLifetime.Token;
        try{await api!.PostAsync("/api/game/social/notifications/"+Enc(id)+(dismiss?"/dismiss":"/read"),new{},ct);if(!ct.IsCancellationRequested)nextSocialRefresh=DateTime.MinValue;}
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
    }
    void UpdateSocialNotice(){
        if(tradePrompt!=null||CombatOwnsInput||recovery.Notice!=null||lanternDialog!=null||socialBusy||guildBusy){ClearSocialNotice();return;}
        var now=DateTimeOffset.UtcNow;
        var item=SocialNotices().Where(n=>!dismissedNotices.Contains(n.Id)&&(n.Expires==null||n.Expires>now))
            .OrderByDescending(n=>n.Layout=="ui493"?4:n.Notification==""||n.Decline!=null?3:n.Layout=="ui501"?1:2).FirstOrDefault();
        if(item==null){ClearSocialNotice();return;}
        if(displayedNotice?.Id!=item.Id||displayedNotice.Title!=item.Title||displayedNotice.Message!=item.Message||displayedNotice.Expires!=item.Expires){
            ClearSocialNotice();displayedNotice=item;
            const string file="Notices.editor.json";
            var node=catalog.Node(file,item.Layout)!.DeepClone();
            if(item.Decline==null&&node.Rows("children").FirstOrDefault(n=>n.Str("binding")=="ui.primary") is {} primary){primary["wp"]=100;primary["w"]=-24;}
            var ui=new SharedUi(catalog,file,"Phone",node.Str("when"));
            ui.Values["ui.title"]=item.Title;ui.Values["ui.eyebrow"]=item.Heading.ToUpperInvariant();ui.Values["ui.message"]=item.Message;
            // SheetContent measures wrapped cells and shifts the following rows
            // by the extra height, preserving the editor's spacing.
            foreach(var binding in new[]{"ui.title","ui.message"}){
                var cell=node.Rows("children").First(c=>c.Str("binding")==binding);
                var bounds=ui.Box(cell,node.Num("maxW",346),node.Num("h",316))!.Value;
                var text=SharedUi.Text(cell,ui.Values[binding]);
                text.Measure(new Size(bounds.Width,double.PositiveInfinity));
                double extra=Math.Ceiling(text.DesiredSize.Height)-bounds.Height;
                if(extra<=0)continue;
                cell["h"]=bounds.Height+extra;node["h"]=node.Num("h",316)+extra;
                foreach(var later in node.Rows("children").Where(c=>c.Num("y")>=bounds.Bottom))
                    later["y"]=later.Num("y")+extra;
            }
            void Respond(Action? action){
                if(displayedNotice!=item)return;
                // Accept/decline disappears with the authoritative mutation.
                // If the request fails, leave the invitation available for retry.
                if(item.Layout is "ui517" or "ui526")bossResponses[item.Layout]=(MyCharacterId,item.Id);
                else if(item.OnClose!=null)item.OnClose();
                else if(item.Dismissible&&(action==null||item.Decline==null))dismissedNotices.Add(item.Id);
                ClearSocialNotice();
                if(item.Expires<=DateTimeOffset.UtcNow||CombatOwnsInput)return;
                if(action==null||item.Decline==null)_=AcknowledgeNotice(item.Notification,action==null&&item.DismissOnClose);
                action?.Invoke();
            }
            if(item.Layout=="ui509")ui.Images["ui.icon"]=catalog.Graphic("WorldHud.editor.json","ic_achievement_unlock")??catalog.Art("ic_achievement_unlock");
            if(item.Layout=="ui526")ui.Hidden.Add("ui.icon");
            if(item.Layout=="ui517")ui.Images["ui.icon"]=catalog.Graphic("WorldHud.editor.json","hud_gui_party")??catalog.Art("hud_gui_party");
            if(item.Primary=="")ui.Hidden.Add("ui.primary");
            ui.Values["ui.primary"]=item.Primary.ToUpperInvariant();ui.Actions["ui.primary"]=()=>Respond(item.Accept);
            if(item.Decline!=null){ui.Values["ui.secondary"]=item.Secondary.ToUpperInvariant();ui.Actions["ui.secondary"]=()=>Respond(item.Decline);}else ui.Hidden.Add("ui.secondary");
            if(item.Dismissible){ui.Values["ui.dismiss"]=item.DismissLabel!=""?item.DismissLabel:item.Layout is "ui517" or "ui526"?"LATER":"DISMISS";ui.Actions["ui.dismiss"]=()=>Respond(null);}else ui.Hidden.Add("ui.dismiss");
            var timer=node.Rows("children").FirstOrDefault(x=>x.Str("binding")=="ui.timer");
            if(timer!=null){socialClock=SharedUi.Text(timer,"");ui.Controls["ui.timer"]=socialClock;}
            socialPopup=ui.Build(node,node.Num("maxW",346),node.Num("h",316));socialPopup.VerticalAlignment=VerticalAlignment.Top;
            socialPopup.HorizontalAlignment=HorizontalAlignment.Center;socialPopup.Margin=new Thickness(0,node.Num("y",92),0,0);
            root.Children.Add(socialPopup);Panel.SetZIndex(socialPopup,1400);
        }
        if(socialClock!=null)socialClock.Text=item.Expires is {} t?NoticeTime(t-now):"";
    }
    static string NoticeTime(TimeSpan remaining){
        if(remaining.TotalDays>=1)return $"{remaining.Days}d {remaining.Hours}h REMAINING";
        if(remaining.TotalHours>=1)return $"{remaining.Hours}h {remaining.Minutes}m REMAINING";
        return $"{Math.Max(0,(int)Math.Ceiling(remaining.TotalSeconds))}s REMAINING";
    }
}
