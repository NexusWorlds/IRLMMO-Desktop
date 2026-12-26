using Microsoft.AspNetCore.SignalR.Client;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private JsonNode? partyState,socialState;private bool socialLoading,socialBusy,socialConnecting;
    private DateTime nextSocialRefresh,nextSocialConnect;private HubConnection? socialHub;
    private string socialScene="Party roster",socialStatus="";private StackPanel? partyHud;
    private const string SocialDoc="Social.editor.json";
    private string MyCharacterId=>character.Str("characterId");
    private void BuildPartyHud(){
        partyHud=new StackPanel{Width=180};
        var host=new Viewbox{Child=partyHud,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,VerticalAlignment=VerticalAlignment.Top};
        UiAudit.Mark(host,"WorldHud.editor.json",catalog.Node("WorldHud.editor.json","hud_party")!,"control");
        hudElements[host]="hud_party";hud!.Children.Add(host);
    }
    private static double Ratio(JsonNode? p,string current,string max)=>p.Num(max)>0?Math.Clamp(p.Num(current)/p.Num(max),0,1):0;
    private static string MemberSummary(JsonNode p)=>$"L{p.Int("level",1)} {EquipmentRequirements.Humanize(p.Str("currentClassId"))} • {EquipmentRequirements.Humanize(p.Str("connectionState")=="offline"?"offline":p.Str("worldState","exploring"))}";
    private IEnumerable<JsonNode> PartyHudMembers=>partyState.At("party").Rows("members").Where(p=>!p.Str("characterId").Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase)&&run?.ShowPartyMember(p)!=false);
    private bool HasPartyHudMembers=>PartyHudMembers.Any();
    private int socialRevision;
    bool CanApplyParty(JsonNode snapshot,string owner){
        if(snapshot is not JsonObject obj||!obj.ContainsKey("party"))return false;
        // A delayed solo snapshot has no party revision. Compare only server timestamps.
        if(DateTimeOffset.TryParse(snapshot.Str("serverTimeUtc"),out var stamp)&&
            DateTimeOffset.TryParse(partyState.Str("serverTimeUtc"),out var prior)&&stamp<prior)return false;
        if(snapshot.At("party") is not {} incoming)return true; // Confirmed departure or disband.
        if(!incoming.Rows("members").Any(m=>m.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase)))return false;
        var current=partyState.At("party");
        return current==null||current.Str("partyId")==""||!current.Str("partyId").Equals(incoming.Str("partyId"),StringComparison.OrdinalIgnoreCase)||
            incoming.Num("revision")>=current.Num("revision");
    }
    private async Task RefreshRosterAsync(int generation,int revision,bool force,CancellationToken ct){
        var incoming=SocialApi.Snapshot(await api!.GetAsync("/api/game/party",ct));
        if(generation!=worldGeneration||revision!=socialRevision||socialBusy||ct.IsCancellationRequested||!CanApplyParty(incoming,MyCharacterId))return;
        if(!force&&JsonNode.DeepEquals(partyState,incoming))return;
        partyState=incoming;
        RenderPartyHud();chat?.Changed();
        if(socialScene=="Party member")RefreshPartyDetails();
        if(panels.ContainsKey("Social")&&!TextInputFocused&&socialScene is "Party roster" or "Invitations")RenderSocial(socialScene);
    }
    private async Task RefreshSocialStateAsync(bool force=false){
        if(worldLifetime==null||socialLoading||socialBusy||!force&&DateTime.UtcNow<nextSocialRefresh)return;
        var revision=socialRevision;socialLoading=true;
        var interval=WorldReadSchedule.SocialSeconds(socialHub?.State==HubConnectionState.Connected,
            panels.ContainsKey("Social")||socialState==null||partyState==null,partyState.At("party")!=null);
        if(interval>6)ClientTraffic.Current.Mark(ClientTraffic.Item.DeferredSocial);
        nextSocialRefresh=DateTime.UtcNow.AddSeconds(interval);var gen=worldGeneration;var ct=worldLifetime.Token;
        try{
            if(preview){guildState??=JsonNode.Parse("""{"capabilities":{"canCreate":true}}""");partyState??=JsonNode.Parse("""{"party":null,"incomingInvites":[],"outgoingInvites":[]}""");socialState??=JsonNode.Parse("""{"self":{"socialCode":"PREVIEW","displayName":"Preview adventurer"},"settings":{"clientBadWordFilterEnabled":true},"friends":[],"incomingRequests":[],"outgoingRequests":[]}""");}
            else{
                if(api!=null)_=WorldSky.Refresh(api,ct);
                bool Current()=>gen==worldGeneration&&revision==socialRevision&&!socialBusy&&!ct.IsCancellationRequested;
                async Task RefreshFriends(){
                    var next=SocialApi.Snapshot(await api!.GetAsync("/api/game/social/state",ct));
                    if(!Current())return;
                    if(next.At("self").Str("characterId") is {Length:>0} owner&&!owner.Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Social response belongs to another character.");
                    if(!force&&JsonNode.DeepEquals(socialState,next))return;
                    socialState=next;chat?.Changed();
                    if(socialScene=="Party member")RefreshPartyDetails();
                    if(panels.ContainsKey("Social")&&!TextInputFocused&&socialScene is "Party roster" or "Invitations" or "Friends" or "Friend requests")RenderSocial(socialScene);
                }
                // Each response updates its own views even if the other route fails or stalls.
                await Task.WhenAll(RefreshRosterAsync(gen,revision,force,ct),RefreshFriends());
                if(gen!=worldGeneration)return;
                if(!Current()){nextSocialRefresh=DateTime.MinValue;return;}
                if((socialHub==null||socialHub.State==HubConnectionState.Disconnected)&&!socialConnecting&&DateTime.UtcNow>=nextSocialConnect)_=ConnectSocialAsync(gen,ct);
            }
            if(preview&&force)RenderPartyHud();if(force&&panels.ContainsKey("Social")&&!TextInputFocused&&socialScene is "Party roster" or "Invitations" or "Friends" or "Friend requests")RenderSocial(socialScene);
        }catch(OperationCanceledException){}catch(Exception ex){if(gen==worldGeneration&&force){socialStatus=ex.Message;if(panels.ContainsKey("Social")&&socialScene is "Party roster" or "Invitations" or "Friends" or "Friend requests")RenderSocial(socialScene);}}
        finally{if(gen==worldGeneration)socialLoading=false;}
    }
    private async Task ConnectSocialAsync(int gen,CancellationToken ct){
        socialConnecting=true;nextSocialConnect=DateTime.UtcNow.AddSeconds(20);var previous=socialHub;socialHub=null;
        try{if(previous!=null)await previous.DisposeAsync();var hub=await SocialApi.Connect(api!,(eventName,payload)=>Dispatcher.BeginInvoke(new Action(()=>{if(gen==worldGeneration){if(eventName=="WorldSkyChanged"){WorldSky.Accept(payload);return;}if(eventName.StartsWith("Dungeon")){procedural?.Signal(eventName,payload);return;}if(eventName is "WorldBossLobbyChanged" or "WorldBossReadyCheck"){finder?.Notice();return;}if(eventName.StartsWith("Trade")){TradeSignal(eventName,payload);return;}if(eventName=="GuildStateChanged")nextGuild=0;nextSocialRefresh=DateTime.MinValue;if(eventName=="PartyStateChanged"){socialRevision++;RequestPartySync();procedural?.Signal(eventName,payload);finder?.PartyChanged();mercs?.Sync();return;}_=RefreshSocialStateAsync(true);}})),ct);if(gen==worldGeneration){socialHub=hub;_=WorldSky.Refresh(api!,ct,true);procedural?.Connect();finder?.Notice();}else await hub.DisposeAsync();}
        catch(Exception){}finally{if(gen==worldGeneration)socialConnecting=false;}
    }
    private void ResetSocialState(){var hub=socialHub;socialHub=null;if(hub!=null)_=hub.DisposeAsync();partyState=socialState=null;socialLoading=socialBusy=socialConnecting=false;nextSocialRefresh=nextSocialConnect=DateTime.MinValue;socialStatus="";partyHud=null;}
    private void OpenSocial(string scene){if(!panels.ContainsKey("Social"))OpenPanel("Social");else BringFront(panels["Social"]);socialStatus="";RenderSocial(scene);_=RefreshSocialStateAsync(true);}
    static string CountTab(string label,int count)=>count==0?label:label+"  "+count;
    static string ClassLevel(JsonNode person)=>EquipmentRequirements.Humanize(person.Str("currentClassId"))+"   ·   Level "+person.Int("level",1);
    ImageSource? ClassArt(string document,JsonNode member)=>catalog.Graphic(document,member.Str("currentClassId").ToLowerInvariant())??catalog.Graphic(document,"friends");
    private SharedUi SocialUi(string scene,string title,string sub=""){
        var ui=PanelUi("Social",scene);ui.Values["social.title"]=title;ui.Values["social.subtitle"]=sub;ui.Values["social.status"]=socialStatus;ui.Actions["social.exit"]=()=>ClosePanel("Social");ui.Values["social.back"]="Close";ui.Actions["social.back"]=()=>ClosePanel("Social");
        bool party=scene is "Party roster" or "Invitations" or "Party voice";bool friends=scene is "Friends" or "Friend requests" or "Private messages" or "Safety";
        ui.Selected.Add(scene switch{"Party voice"=>"social.voice","Party roster"=>"social.roster","Invitations"=>"social.invites","Friends"=>"social.friends","Friend requests"=>"social.requests","Private messages"=>"social.tells","Safety"=>"social.safety",_=>"social.none"});
        if(party||friends)ui.Hidden.Add("back");
        if(!party)ui.Hidden.Add("partyTabs");if(!friends)ui.Hidden.Add("socialTabs");
        if(party){ui.Values["social.roster"]="Roster";ui.Values["social.invites"]=CountTab("Invites",partyState.Rows("incomingInvites").Count());ui.Values["social.voice"]="Voice";ui.Actions["social.roster"]=()=>RenderSocial("Party roster");ui.Actions["social.invites"]=()=>RenderSocial("Invitations");EnableAction(ui,"social.voice","Voice",partyState.At("party").Rows("members").Any(m=>m.Str("characterId")==MyCharacterId&&m.Str("memberKind")!="party_assistant"),()=>RenderSocial("Party voice"));}
        if(friends){ui.Values["social.friends"]="Friends";ui.Values["social.requests"]=CountTab("Requests",socialState.Rows("incomingRequests").Count());ui.Actions["social.friends"]=()=>RenderSocial("Friends");ui.Actions["social.requests"]=()=>RenderSocial("Friend requests");EnableAction(ui,"social.tells",CountTab("Tells",chat?.Unread??0),true,()=>RenderSocial("Private messages"));EnableAction(ui,"social.safety","Safety",true,()=>RenderSocial("Safety"));}
        return ui;
    }
    private void SocialAction(SharedUi ui,string binding,string label,GameplayRequest request,string after,bool enabled=true)=>EnableAction(ui,binding,label,enabled&&!socialBusy,()=>_=MutateSocialAsync(request,after));
    private async Task MutateSocialAsync(GameplayRequest request,string after){
        if(socialBusy||worldLifetime==null)return;if(preview){socialStatus="Local preview — no social action sent.";if(panels.ContainsKey("Social"))RenderSocial(after);else ShowInteractionNotice(socialStatus);return;}
        socialBusy=true;socialRevision++;int gen=worldGeneration;try{
            // Android sends one invitation. The server handles creation when needed.
            var result=SocialApi.Snapshot(await api!.SendAsync(request.Method,request.Path,request.Method==System.Net.Http.HttpMethod.Delete?null:request.Body,ct:worldLifetime.Token));if(gen!=worldGeneration)return;
            bool report=request.Path=="/api/game/social/reports";
            if(request.Path.StartsWith("/api/game/party")){partyState=result;remotePolicy=null;RequestPartySync();}else if(!report)socialState=result;
            socialStatus=result.Str("message",report?"Report received.":"Updated from server.");RenderPartyHud();chat?.Changed();nextTether=0;
            if(request.Path=="/api/game/social/settings")chat?.Reload();
        }catch(OperationCanceledException){}catch(Exception ex){if(gen==worldGeneration)socialStatus=ex.Message;}
        finally{if(gen==worldGeneration){socialBusy=false;if(panels.ContainsKey("Social"))RenderSocial(after);else ShowInteractionNotice(socialStatus);nextSocialRefresh=DateTime.MinValue;_=RefreshSocialStateAsync(true);}}
    }
    private void RenderSocial(string scene){
        if(!panels.ContainsKey("Social"))return;
        socialScene=scene;
        var party=partyState.At("party");var self=socialState.At("self");
        bool isParty=scene is "Party roster" or "Invitations" or "Party voice";
        string subtitle=isParty?(party==null?"No active party":$"{party.Rows("members").Count()}/{party.Int("maximumMembers",5)} members"+(party.Bool("canDisband")?"   ·   You lead this party":"")):
            self==null?"":SafeName(self.Str("displayName"))+"   #"+self.Str("socialCode");
        var ui=SocialUi(scene,isParty?"Party":"Friends & Safety",subtitle);
        if(socialStatus=="")ui.Values["social.status"]=(isParty?partyState:socialState).Str("message");
        if(scene=="Party roster"){
            if(mercs?.HasContracts==true){ui.Values["social.status"]="Manage mercenary contracts";ui.Actions["social.status"]=()=>mercs?.Open();}
            var members=party.Rows("members").ToArray();ui.Values["social.empty"]=partyState==null?"Loading party…":"Join a party or invite a player from Invites.";
            if(party!=null){ui.Hidden.Add("create");ui.Hidden.Add("partyEmptyBody");}else SocialAction(ui,"social.create","Create party",SocialApi.Party("create"),scene,partyState!=null);
            var templates=catalog.Node(SocialDoc,"partyList")!.Rows("children").ToArray();
            var roster=new List<JsonNode>();
            foreach(var node in templates){
                var key=node.Str("id");
                if(!key.StartsWith("memberRow")){roster.Add(node);continue;}
                if(key!="memberRow0")continue;
                for(int i=0;i<members.Length;i++){
                    var member=members[i];var suffix=".runtime."+i;
                    bool selfRow=member.Str("characterId")==MyCharacterId,assistant=member.Str("memberKind")=="party_assistant";
                    bool ownMerc=mercs?.Owned(member)==true;
                    bool canOpen=ownMerc||!selfRow&&!assistant&&(member.Str("connectionState")!="offline"||party.Bool("canDisband"));
                    var template="memberRow"+Math.Min(i,templates.Count(t=>t.Str("id").StartsWith("memberRow"))-1);
                    roster.Add(RepeatNode(SocialDoc,template,suffix,ui,ownMerc?()=>mercs?.Target(member):canOpen?()=>RenderMember(member):null));
                    string Id(string k)=>k+template["memberRow".Length..]+suffix;
                    string presence=assistant?"AI "+EquipmentRequirements.Humanize(member.Str("assistantRoleKey","assistant")):
                        member.Str("worldState")=="in_home"?"In Home":EquipmentRequirements.Humanize(member.Str("connectionState","online"));
                    string label=SafeName(member.Str("displayName"))+(selfRow?"   ·   You":"");
                    if(!assistant&&voiceTarget?.Proximity==false&&voice is {Live:true} v&&v.Room.People.Any(p=>p.Character==member.Str("characterId")&&v.InCall(p)))
                        label+=voice.Indicator(member.Str("characterId"))==Speaker.Talking?"   ·   Speaking":"   ·   In voice";
                    ui.Values[Id("memberName")]=label;
                    ui.Values[Id("memberInfo")]=ClassLevel(member)+"   ·   "+presence+(member.Str("role")=="leader"?"   ·   Leader":"");
                    ui.Images[Id("memberArt")]=ClassArt(SocialDoc,member);
                    if(!canOpen)ui.Hidden.Add(Id("memberArrow"));
                    foreach(var (track,stat) in new[]{("healthTrack","Health"),("powerTrack","Resource")}){
                        if(member.At("current"+stat)==null||member.Num("maximum"+stat)<=0)ui.Hidden.Add(Id(track));
                        else ui.Factories[Id(track)]=(w,h)=>MeterContent(w,h,Ratio(member,"current"+stat,"maximum"+stat),track=="healthTrack"?"#72DCA0":"#6EB6E8");
                    }
                }
            }
            ui.Collections["partyList"]=()=>roster;
            if(tether==null)ui.Hidden.UnionWith(["tetherBody","returnMap"]);else{ui.Values["social.tether"]=$"Tethered to {tether.Str("anchorDisplayName")} ({tether.Int("maximumRadiusMeters",50)} m)";EnableAction(ui,"social.returnMap","Return to outdoor map",!tetherBusy,()=>ExitTether());}
            if(party?.Bool("canLeave")==true)ui.Actions["social.leave"]=()=>ConfirmSocial("Leave this party?",SocialApi.Party("leave"),scene);else ui.Hidden.Add("leave");ui.Values["social.leave"]="Leave party";
            if(party?.Bool("canDisband")==true)ui.Actions["social.disband"]=()=>ConfirmSocial("Disband the party for all members?",SocialApi.Party("disband"),scene);else ui.Hidden.Add("disband");ui.Values["social.disband"]="Disband party";
        }else if(scene=="Invitations"){
            ui.Values["social.inviteTitle"]="INVITE BY SOCIAL CODE";var input=new TextBox{MaxLength=8};ui.Controls["social.inviteCode"]=input;ui.Values["social.inviteCode"]="Enter an 8-character code";ui.Values["social.sendInvite"]="Send invitation";
            EnableAction(ui,"social.sendInvite","Send invitation",partyState!=null&&(party==null||party.Bool("canInvite")),()=>{if(input.Text.Trim().Length==8)_=MutateSocialAsync(SocialApi.Invite(input.Text,null),scene);else ShowInteractionNotice("Enter an eight-character social code.");});
            var rows=new List<JsonNode>();
            void Add(string key)=>rows.Add(catalog.Node(SocialDoc,key)!);
            if(party==null||party.Bool("canInvite")){Add("inviteTitle");Add("inviteCode");Add("sendInvite");}
            bool incoming=partyState.Rows("incomingInvites").Any(),sent=partyState.Rows("outgoingInvites").Any();
            if(incoming)Add("inviteIncoming");
            ui.Values["social.incoming"]="RECEIVED";ui.Values["social.outgoing"]="SENT";
            foreach(var invite in partyState.Rows("incomingInvites"))BindInvite(ui,rows,invite,false,scene);
            if(sent)Add("inviteOutgoing");
            foreach(var pending in partyState.Rows("outgoingInvites"))BindInvite(ui,rows,pending,true,scene);
            if(!incoming&&!sent){Add("invitesEmptyBody");ui.Values["social.empty"]="No pending invitations.";}
            ui.Collections["partyInvites"]=()=>rows;
        }else if(scene=="Party voice")RenderVoice(ui);
        else if(scene=="Private messages")RenderMessages(ui);
        else if(scene=="Safety")RenderSafety(ui);
        else if(scene=="Friends"){
            string entry=DiscordEntry();
            ui.Values["social.discordFriends"]=entry;
            ui.Actions["social.discordFriends"]=()=>{
                pickedDiscord=0;discordPage=0;nextPeople=0;ShowDiscordFriends();
                if(entry!=DiscordEntry())return;
                if(entry=="Link Discord for invites")AccountAction();
                else if(entry=="Resume Discord")SocialAction();
            };
            ui.Values["social.add"]="+  Add a friend";ui.Actions["social.add"]=()=>RenderFindPlayer();var list=socialState.Rows("friends").Select(f=>f.At("identity")).Where(f=>f!=null).OrderBy(f=>f.Str("displayName"),StringComparer.OrdinalIgnoreCase).ToArray();ui.Values["social.friendsCount"]=$"FRIENDS   ·   {list.Length}";ui.Values["social.empty"]=socialState==null?"Loading friends…":"Find your first friend by name or social code.";if(list.Length>0)ui.Hidden.Add("friendsEmptyBody");
            var rows=catalog.Node(SocialDoc,"friendsList")!.Rows("children").Where(n=>!n.Str("id").StartsWith("friendRow")).ToList();int insert=3;
            for(int i=0;i<list.Length;i++){var f=list[i]!;var suffix=".runtime."+i;var row=RepeatNode(SocialDoc,"friendRow0",suffix,ui,()=>RenderFriend(f));ui.Images["friendArt0"+suffix]=ClassArt(SocialDoc,f);ui.Values["friendName0"+suffix]=SafeName(f.Str("displayName"));ui.Values["friendInfo0"+suffix]=ClassLevel(f);rows.Insert(insert++,row);}
            if(DiscordReady&&!Guest){
                foreach(var peer in discordPeers.Where(p=>p.Kind==1&&!p.Muted&&(p.Playing||p.Invite!=0||p.Status is 0 or 3 or 4 or 6)).Take(3)){
                    var suffix=".runtime."+insert;
                    var row=RepeatNode(SocialDoc,"friendRow0",suffix,ui,()=>{pickedDiscord=peer.Id;discordPage=0;ShowDiscordFriends();});
                    ui.Images["friendArt0"+suffix]=catalog.Graphic(SocialDoc,"friends");
                    ui.Values["friendName0"+suffix]=SafeName(peer.Name);
                    ui.Values["friendInfo0"+suffix]="Discord   ·   "+peer.Summary;
                    rows.Insert(insert++,row);ui.Hidden.Add("friendsEmptyBody");
                }
            }
            int shown=insert-3-list.Length;
            if(shown>0)ui.Values["social.friendsCount"]=$"IRLMMO   ·   {list.Length}      FROM DISCORD   ·   {shown}";
            ui.Collections["friendsList"]=()=>rows;
        }else if(scene=="Friend requests"){
            var incoming=socialState.Rows("incomingRequests").ToArray();var sent=socialState.Rows("outgoingRequests").ToArray();ui.Values["social.incoming"]="INCOMING   ·   "+incoming.Length;ui.Values["social.outgoing"]="SENT";ui.Values["social.empty"]="No incoming requests.";
            var rows=new List<JsonNode>{catalog.Node(SocialDoc,"incomingTitle")!};
            foreach(var req in incoming){
                string suffix=".runtime."+rows.Count;
                var id=req.Str("requestId");
                rows.Add(RepeatNode(SocialDoc,"requestCard0",suffix,ui));
                ui.Values["requestName0"+suffix]=SafeName(req.At("identity").Str("displayName"));
                ui.Values["requestNote0"+suffix]="Friend request";ui.Hidden.Add("requestCancel0"+suffix);
                if(id.Length>0){
                    SocialAction(ui,"requestAccept0"+suffix,"Accept",SocialApi.FriendRequest("accept",id),scene);
                    SocialAction(ui,"requestDecline0"+suffix,"Decline",SocialApi.FriendRequest("decline",id),scene);
                }else ui.Hidden.UnionWith(["requestAccept0"+suffix,"requestDecline0"+suffix]);
            }
            if(sent.Length>0)rows.Add(catalog.Node(SocialDoc,"outgoingTitle")!);
            foreach(var req in sent){
                string suffix=".runtime."+rows.Count;
                rows.Add(RepeatNode(SocialDoc,"sent0",suffix,ui));
                ui.Values["sent0"+suffix]=SafeName(req.At("identity").Str("displayName"));
            }
            if(incoming.Length==0)rows.Add(catalog.Node(SocialDoc,"requestsEmptyBody")!);
            ui.Collections["friendRequests"]=()=>rows;
        }
        ShowSharedPanel("Social",ui);
    }
    private static FrameworkElement MeterContent(double w,double h,double ratio,string colour){var c=new Canvas{Width=w,Height=h};c.Children.Add(new Border{Width=w*ratio,Height=h,CornerRadius=new CornerRadius(3),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour))});return c;}
    private void BindInvite(SharedUi ui,List<JsonNode> rows,JsonNode inv,bool outgoing,string scene){
        string p=outgoing?"pending":"invite",suffix=".runtime."+rows.Count;
        var id=inv.Str("inviteId");
        rows.Add(RepeatNode(SocialDoc,p+"Card0",suffix,ui));
        ui.Values[p+"Name0"+suffix]=SafeName(inv.Str(outgoing?"recipientDisplayName":"inviterDisplayName"));
        ui.Values[p+"Note0"+suffix]="Expires "+(SocialTime(inv,"expiresAt") is {Length:>0} time?time:"soon");
        foreach(var verb in new[]{"Accept","Decline","Cancel"}){
            string key=p+verb+"0"+suffix;
            if(id==""||outgoing!=(verb=="Cancel"))ui.Hidden.Add(key);
            else SocialAction(ui,key,outgoing?"Cancel invitation":verb,SocialApi.Party(verb.ToLowerInvariant(),id),scene);
        }
    }
    private void ConfirmSocial(string description,GameplayRequest request,string back){socialScene="Confirm action";var ui=SocialUi(socialScene,"Confirm action");ui.Values["social.warning"]=description;SocialAction(ui,"social.confirm","Confirm",request,back);ui.Values["social.back"]="Cancel";ui.Actions["social.back"]=()=>RenderSocial(back);ShowSharedPanel("Social",ui);}
}
