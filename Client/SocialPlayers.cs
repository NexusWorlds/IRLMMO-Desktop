using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static readonly string[] reportReasons=["harassment","hate_or_abuse","sexual_content","threat_or_violence","spam_or_scam","impersonation","inappropriate_name","cheating_or_exploit","unsafe_location","other"];
    private int searchRevision,inspectionRevision;
    string SafeName(string name)=>ChatProtocol.Filter(name,socialState.At("settings").Bool("clientBadWordFilterEnabled",true));
    void StartTell(TellAddress address){
        ClosePanel("Social");ClosePanel("Guild");chat?.Tell(address);
    }
    void RenderFindPlayer(bool guild=false,bool byCode=false,bool discordSearch=false){
        if(discordSearch&&(!DiscordReady||Guest)){ShowDiscordFriends();return;}
        string name=guild?"Guild":"Social",prefix=guild?"guild.":"social.";
        if(guild)guildScene="Find player";else socialScene=discordSearch?"Discord search":"Find player";
        string doc=PanelDocument(name);
        var ui=guild?GuildUi("Find player","Invite a player"):discordSearch?SocialUi("Find player","Discord friends","Use a Discord username"):SocialUi("Find player","Add friend");
        ui.Selected.Add(prefix+(byCode?"codeMode":"nameMode"));
        Action back=()=>{if(discordSearch)ShowDiscordFriends();else if(guild)RenderGuild("Guild management");else RenderSocial("Friends");};
        ui.Values[prefix+"back"]=discordSearch?"Back to Discord":"Back";ui.Actions[prefix+"back"]=back;
        EnableAction(ui,prefix+"nameMode",discordSearch?"Find friend":"Name",byCode,()=>RenderFindPlayer(guild,false,discordSearch));
        EnableAction(ui,prefix+"codeMode",discordSearch?"Add friend":"Social code",!byCode,()=>RenderFindPlayer(guild,true,discordSearch));
        var input=new TextBox{MaxLength=byCode&&!discordSearch?8:64};ui.Controls[prefix+"query"]=input;ui.Values[prefix+"query"]=discordSearch?(byCode?"Discord username":"Name or username"):byCode?"Social code":"Character name";
        var help=SharedUi.Text(catalog.Node(doc,"searchHelpBody")!,byCode?"Enter the eight-character social code.":"Enter at least two letters, then choose a player.");
        help.ToolTip=null;ui.Controls[prefix+"searchHelp"]=help;
        string? selected=null;
        var results=new StackPanel();ui.Factories["match0"]=(_,_)=>new ScrollViewer{Content=results,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        var original=catalog.Node(doc,"findPlayer")!.Rows("children").Where(c=>!c.Str("id").StartsWith("match")||c.Str("id")=="match0").ToArray();
        ui.Collections["findPlayer"]=()=>original;ui.Heights["match0"]=220;
        if(byCode)ui.Hidden.Add("match0");ui.Hidden.Add("change");
        var send=new Button{Content=guild?"Send invitation":"Send friend request",IsEnabled=false};ui.Controls[prefix+"send"]=send;
        void Match(string title,Action select){
            var button=new Button{Content=title,Height=44};
            SharedUi.StyleButton(button,catalog.Node(doc,"match0")!);
            button.Click+=(_,_)=>select();results.Children.Add(button);
        }
        // Discord search stays local and returns before registering game search and tell handlers.
        if(discordSearch){
            bool add=byCode;
            ui.Hidden.Add("tellCode");send.Content="Send Discord friend request";
            if(!add)ui.Hidden.Add("send");
            void Update(){
                var username=DiscordUsername(input.Text);
                if(add){
                    var taken=username!=null&&discordPeers.Any(p=>p.Handle.Equals(username,StringComparison.OrdinalIgnoreCase));
                    help.Text=taken?"Already on your list.":"Enter the exact username, not their display name.";
                    send.IsEnabled=username!=null&&!taken;
                    return;
                }
                results.Children.Clear();
                var q=input.Text.Trim().TrimStart('@');
                foreach(var p in discordPeers.Where(p=>p.Name.Contains(q,StringComparison.OrdinalIgnoreCase)||p.Handle.Contains(q,StringComparison.OrdinalIgnoreCase)).Take(10)){
                    string title=SafeName(p.Name[..Math.Min(16,p.Name.Length)])+"  ·  @"+p.Handle[..Math.Min(18,p.Handle.Length)];
                    Match(title,()=>{pickedDiscord=p.Id;ShowDiscordFriends();});
                }
                help.Text=results.Children.Count==0?"No match. Use Add friend to send a request.":"Select a friend, or narrow your search.";
            }
            send.Click+=(_,_)=>{
                var username=DiscordUsername(input.Text);
                if(username==null||!add||!DiscordReady||Guest||DiscordWorking||discordPeers.Any(p=>p.Handle.Equals(username,StringComparison.OrdinalIgnoreCase)))return;
                if(preview||socialClient==null)return;
                ShowDiscordFriends();socialClient.AddFriend(username);
                WaitDiscord(ok=>DiscordFeedback(ok?"Friend request sent to @"+username+".":"Couldn’t send request. Check the username and privacy settings."));
            };
            input.TextChanged+=(_,_)=>Update();
            ShowSharedPanel(name,ui);Update();input.Focus();return;
        }
        var tell=new Button{Content="Send Tell",IsEnabled=false};if(!guild&&byCode)ui.Controls["social.tellCode"]=tell;else ui.Hidden.Add("tellCode");
        tell.Click+=(_,_)=>StartTell(new(input.Text.Trim(),Code:input.Text.Trim()));
        send.Click+=(_,_)=>{
            string? code=byCode?input.Text.Trim():null;
            if(selected==null&&code?.Length!=8)return;
            if(guild)_=GuildMutation("invites",SocialApi.Target(code,selected),"Guild invitations");
            else _=MutateSocialAsync(SocialApi.Friend(code,selected),"Friend requests");
        };
        input.TextChanged+=async (_,_)=>{
            int rev=++searchRevision;selected=null;results.Children.Clear();var q=input.Text.Trim();
            send.IsEnabled=tell.IsEnabled=byCode&&q.Length==8;
            if(byCode||worldLifetime==null)return;
            help.Text=q.Length<2?"Enter at least two letters.":"Searching…";if(q.Length<2)return;
            var ct=worldLifetime.Token;
            try{
                await Task.Delay(300,ct);if(rev!=searchRevision||!input.IsLoaded)return;
                JsonNode? data=null;
                if(!preview)try{data=await api!.GetAsync("/api/game/social/players/search?purpose="+(guild?"guild":"friend")+"&query="+Uri.EscapeDataString(q),ct);}
                    catch(ApiException ex)when(ex.Status is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed){}
                if(ct.IsCancellationRequested||rev!=searchRevision||!input.IsLoaded)return;
                var known=partyState.At("party").Rows("members").Concat(socialState.Rows("friends").Select(f=>f.At("identity")).OfType<JsonObject>())
                    .Concat((map?.RadarActors??[]).Where(a=>a.Kind=="player").Select(a=>new JsonObject{["displayName"]=a.Name,["characterId"]=a.Id}));
                var matches=(data==null?known.Where(m=>m.Str("displayName").Contains(q,StringComparison.OrdinalIgnoreCase)):data.Rows("matches"))
                    .Where(m=>m.Str("displayName")!=""&&m.Str("characterId")!=""&&m.Str("characterId")!=MyCharacterId).DistinctBy(m=>m.Str("characterId"),StringComparer.OrdinalIgnoreCase).Take(12).ToArray();
                help.Text=matches.Length==0?"No matches. Try a social code.":"Choose a player from the results.";
                foreach(var m in matches){
                    string title=SafeName(m.Str("displayName"))+(m.Str("codeSuffix") is {Length:>0} suffix?"  #"+suffix:"");
                    Match(title,()=>{if(rev!=searchRevision)return;selected=m.Str("characterId");help.Text="Selected  "+title;send.IsEnabled=true;});
                }
            }catch(OperationCanceledException){}catch(Exception ex){if(rev==searchRevision)help.Text=ex.Message;}
        };
        ShowSharedPanel(name,ui);input.Focus();
    }
    private void RenderMessages(SharedUi ui){
        var rows=new List<JsonNode>();
        foreach(var t in (chat?.Conversations??[]).Take(30)){
            var last=t.At("lastMessage");string suffix=".runtime."+rows.Count;
            rows.Add(RepeatNode(SocialDoc,"tellRow0",suffix,ui,()=>StartTell(TellAddress.From(t))));
            ui.Images["tellArt0"+suffix]=catalog.Graphic(SocialDoc,"friends");
            ui.Values["tellName0"+suffix]=SafeName(t.Str("counterpartDisplayName"))+(t.Int("unreadCount")>0?"  ("+t.Int("unreadCount")+")":"");
            ui.Values["tellInfo0"+suffix]=last.Str("status")=="removed"?"Message removed":(last.Bool("isFromViewer")?"You  ":"")+SafeName(last.Str("text").ReplaceLineEndings(" "));
        }
        if(rows.Count==0){rows.Add(catalog.Node(SocialDoc,"messagesEmptyBody")!);ui.Values["social.empty"]="No recent conversations. Select a friend and tap Send Tell.";}
        ui.Collections["conversations"]=()=>rows;
    }
    void RenderSafety(SharedUi ui){
        ui.Values["social.report"]="Report a problem";ui.Actions["social.report"]=()=>Report();
        var settings=socialState.At("settings");
        ui.Values["social.privacy"]=(settings.Str("friendRequestPolicy") switch{"nobody"=>"Friend requests are off.","nearby_only"=>"Only nearby players can send friend requests.",_=>"Anyone can send you a friend request."})+" Change this in Settings under Privacy and Content.";
        ui.Values["social.discord"]="Discord account";ui.Actions["social.discord"]=OpenDiscord;
        var rows=new List<JsonNode>{catalog.Node(SocialDoc,"report")!,catalog.Node(SocialDoc,"discord")!,catalog.Node(SocialDoc,"privacyBody")!};
        foreach(var (list,title,action) in new[]{("mutes","muted","unmute"),("blocks","blocked","unblock")}){
            var entries=socialState.Rows(list).ToArray();ui.Values["social."+title]=title.ToUpperInvariant()+"   ·   "+entries.Length;
            rows.Add(catalog.Node(SocialDoc,title+"Title")!);
            foreach(var entry in entries){
                var who=entry.At("identity")??entry;string code=who.Str("socialCode");if(code=="")continue;
                string suffix=".runtime."+rows.Count;
                rows.Add(RepeatNode(SocialDoc,action+"0",suffix,ui,()=>LiftRestriction(list,code,who.Str("displayName"))));
                ui.Values[action+"0"+suffix]=EquipmentRequirements.Humanize(action)+"   "+SafeName(who.Str("displayName"))+"  #"+code;
            }
        }
        ui.Collections["safetyList"]=()=>rows;
    }
    void LiftRestriction(string list,string code,string name){
        var request=RemoveRestriction(list,code);
        if(list=="blocks")ConfirmSocial($"Unblock {SafeName(name)}? Friendship and prior requests will not be restored.",request,"Safety");
        else _=MutateSocialAsync(request,"Safety");
    }
    static GameplayRequest RemoveRestriction(string list,string code)=>new(HttpMethod.Delete,"/api/game/social/"+list+"/"+Uri.EscapeDataString(code),new{});
    void Report(string? id=null,string? message=null,string? reason=null,string draft=""){
        socialScene="Report problem";var ui=SocialUi(socialScene,"Report a problem");
        ui.Values["social.back"]="Cancel";ui.Actions["social.back"]=()=>RenderSocial("Safety");
        ui.Values["social.help"]=reason==null?"Choose a reason for your report.":EquipmentRequirements.Humanize(reason);
        for(int i=0;i<reportReasons.Length;i++){
            var key=reportReasons[i];if(reason!=null||message!=null&&i is 6 or 7 or 8)ui.Hidden.Add("reason"+i);
            else EnableAction(ui,"social.reason."+i,EquipmentRequirements.Humanize(key),true,()=>Report(id,message,key,draft));
        }
        if(reason==null)ui.Hidden.UnionWith(["submit","changeReason","detailsInput"]);
        else{
            var box=new TextBox{Text=draft,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MaxLength=1000};
            ui.Controls["social.detailsInput"]=box;ui.Values["social.detailsInput"]="Optional details";
            EnableAction(ui,"social.changeReason","Change reason",true,()=>Report(id,message,null,box.Text));
            EnableAction(ui,"social.submit","Submit report",!socialBusy,()=>_=MutateSocialAsync(new(HttpMethod.Post,"/api/game/social/reports",
                new{targetType=message!=null?"chat_message":id!=null?"nearby_interaction":"other",targetCharacterId=id,targetId=message,category=reason,
                    details=string.IsNullOrWhiteSpace(box.Text)?null:box.Text.Trim(),clientActionId=Guid.NewGuid()}),"Safety"));
        }
        ShowSharedPanel("Social",ui);
    }
    void ChatActions(ChatLine line){
        if(!panels.ContainsKey("Social"))OpenPanel("Social");else BringFront(panels["Social"]);
        var identity=new JsonObject{["characterId"]=line.Sender,["displayName"]=line.Name,["conversationId"]=line.Conversation};
        ShowPlayer(identity,null,line.Id,tavern:line.Channel=="tavern"&&indoor is {Tavern:true});
    }
    void RenderFriend(JsonNode identity)=>ShowPlayer(identity,null,null,true);
    void ShowPlayer(JsonNode identity,JsonNode? permissions,string? message=null,bool friend=false,bool tavern=false){
        string code=identity.Str("socialCode"),id=identity.Str("characterId"),name=SafeName(identity.Str("displayName"));
        bool Has(JsonNode n)=>id!=""&&n.Str("characterId")==id||code!=""&&n.Str("socialCode")==code;
        friend|=socialState.Rows("friends").Any(n=>Has(n.At("identity")??n))||permissions.Bool("isFriend");
        bool muted=socialState.Rows("mutes").Any(n=>Has(n.At("identity")??n))||permissions.Bool("isMutedByViewer");
        bool blocked=socialState.Rows("blocks").Any(Has)||permissions.Bool("isBlockedByViewer");
        bool Allowed(string k)=>permissions==null||permissions.Bool(k);
        socialScene="Player actions";var ui=SocialUi(socialScene,name,code!=""?"#"+code:"");
        var rows=new List<JsonNode>{catalog.Node(SocialDoc,"friendDetailsBody")!};
        ui.Values["social.details"]=identity.Int("level")>0?ClassLevel(identity):name;
        void Choice(string caption,Action action){
            string suffix=".runtime."+rows.Count;rows.Add(RepeatNode(SocialDoc,"nearby0",suffix,ui,action));ui.Values["nearby0"+suffix]=caption;
        }
        if(id!=""||code!=""){
            if(friend&&!blocked&&id!=""&&id!=MyCharacterId&&!InRoom&&tether==null)Choice("Visit Home",()=>{ClosePanel("Social");_=OpenHousing(friend:id);});
            if(tavern&&!blocked&&id!=""&&id!=MyCharacterId)Choice("Join Tavern",()=>{ClosePanel("Social");_=TravelRoom(true,id);});
            if(!blocked&&Allowed("canTell"))Choice("Send Tell",()=>StartTell(TellAddress.From(identity)));
            var request=socialState.Rows("incomingRequests").FirstOrDefault(n=>Has(n.At("identity")??n));
            if(!blocked&&request!=null)Choice("Accept friend request",()=>_=MutateSocialAsync(SocialApi.FriendRequest("accept",request.Str("requestId")),"Friends"));
            else if(!blocked&&!friend&&Allowed("canSendFriendRequest")&&!socialState.Rows("outgoingRequests").Any(n=>Has(n.At("identity")??n)))
                Choice("Add friend",()=>_=MutateSocialAsync(SocialApi.Friend(code,id),"Friend requests"));
            if(!blocked&&Allowed("canInviteToParty")&&(partyState.At("party")==null||partyState.At("party").Bool("canInvite"))&&!partyState.At("party").Rows("members").Any(Has))
                Choice("Invite to party",()=>_=MutateSocialAsync(SocialApi.Invite(code,id),"Invitations"));
            if(!blocked&&Allowed("canInviteToGuild")&&guildState.At("capabilities").Bool("canInvite")&&!guildState.At("guild").Rows("members").Any(Has))
                Choice("Invite to guild",()=>_=GuildMutation("invites",SocialApi.Target(code,id),"Guild invitations"));
            if(muted&&code!="")Choice("Unmute",()=>_=MutateSocialAsync(RemoveRestriction("mutes",code),"Safety"));
            if(!muted&&!blocked)Choice("Mute",()=>{var body=SocialApi.Target(code,id);body["expiresAtUtc"]=null;ConfirmSocial("Mute "+name+"?",new(HttpMethod.Post,"/api/game/social/mutes",body),"Safety");});
            if(friend&&code!="")Choice("Remove friend",()=>ConfirmSocial("Remove "+name+" from your friends?",SocialApi.RemoveFriend(code),"Friends"));
            if(blocked&&code!="")Choice("Unblock",()=>LiftRestriction("blocks",code,name));
            else if(!blocked&&Allowed("canBlock"))Choice("Block",()=>ConfirmSocial("Block "+name+"? Friendship and pending invites will be removed.",new(HttpMethod.Post,"/api/game/social/blocks",SocialApi.Target(code,id)),"Safety"));
            if(id!=""&&Allowed("canReport"))Choice(message==null?"Report player":"Report message",()=>Report(id,message));
        }
        ui.Values["social.back"]="Back to friends";ui.Actions["social.back"]=()=>RenderSocial("Friends");
        ui.Collections["playerActions"]=()=>rows;ShowSharedPanel("Social",ui);
    }
    async Task OpenNearbySocialAsync(WorldActor actor){
        if(!panels.ContainsKey("Social"))OpenPanel("Social");else BringFront(panels["Social"]);
        int revision=++inspectionRevision;var ct=worldLifetime!.Token;socialScene="Player actions";
        var identity=new JsonObject{["characterId"]=actor.Id,["displayName"]=actor.Name,["level"]=actor.Level};
        if(preview||actor.AppearanceVersion==""||actor.EquipmentVersion==""){ShowPlayer(identity,null);return;}
        try{
            var result=await new ActorInteractionApi(api!).InspectAsync(actor,ct);
            if(ct.IsCancellationRequested||revision!=inspectionRevision||socialScene!="Player actions"||!panels.ContainsKey("Social"))return;
            var social=result.At("social");var who=social.At("identity")?.DeepClone()??identity;who["characterId"]=actor.Id;
            ShowPlayer(who,social);
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested&&revision==inspectionRevision&&socialScene=="Player actions"&&panels.ContainsKey("Social")){ShowInteractionNotice(ex.Message);ShowPlayer(identity,null);}}
    }
}
