using System.IO;
using SocialState = IRLMMO.Desktop.DiscordSocial.State;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string DiscordRoute="/api/game/social/discord";
    private DiscordVoice? voice;
    private VoiceTarget? voiceTarget;
    private DiscordPresence? presence;
    private JsonNode? discord;
    private CancellationTokenSource? authorization;
    private bool discordBusy,sharing,automaticVoice,refreshingVoice;
    private string discordStatus="",voiceStatus="",lastVoiceText="";
    private long nextDiscordTick,nextPresence,nextVoiceRead;
    private TextBlock? presencePreview,voiceText;
    private Button? voiceOverlay;
    private string SharingFile=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop",
        "discord-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(api!.BaseUri.Host+"/"+api.UserId)))+".txt");
    void OnGameFocusLost(){
        held.Clear();
        audio.Active(false);
        if(voice!=null)_=LeaveVoice();
        // Keep the opted-in activity alive while the player checks Discord.
    }
    DiscordSocial? socialClient;
    SocialState socialConnection;
    int socialGeneration;
    bool discordSocialLoading;
    string socialOwner="",socialSession="";
    void EndSocial(SocialState state=SocialState.Connect){
        ResetDiscordFriends();
        ++socialGeneration;discordSocialLoading=false;
        socialClient?.Dispose();socialClient=null;socialConnection=state;
        socialOwner=socialSession="";
    }
    string DiscordEntry(){
        if(discord.Bool("social")&&!discordBusy&&discordReview==0&&discordIssue==""){
            if(discord.Bool("linked")&&!Eligible)return "Resume Discord";
            if(!discord.Bool("linked")&&!discord.Bool("guestAvailable")&&!discord.Bool("hasGuest")&&!Guest)
                return "Link Discord for invites";
        }
        return "Discord friends & invites";
    }
    bool Guest => discord.Bool("provisional") && !discord.Bool("linked");
    bool Eligible => discord.Bool("eligible");
    string Consent(string text)=>Eligible?text:text+" Confirm you’re at least 13 and meet Discord’s age limit in your country.";
    string Yes(string label)=>Eligible?label:"I qualify · "+label;

    async Task AccessDiscord(string choice,Action? next=null){
        if(preview||discordBusy||api==null||worldLifetime==null||api.BaseUri.Scheme!="https"||discord==null)return;
        if(choice=="confirm"&&Eligible){next?.Invoke();return;}
        var ct=worldLifetime.Token;var user=api.UserId;var session=api.SessionId;
        bool Current()=>!ct.IsCancellationRequested&&api.UserId==user&&api.SessionId==session;
        discordBusy=true;ClearDiscordIssue();discordStatus="Checking Discord…";RefreshDiscordViews();
        try{
            if(choice=="stop")EndSocial();
            var value=await api.PostAsync(DiscordRoute+"/access",new JsonObject{
                ["expectedUserId"]=user,["choice"]=choice,["meetsMinimumAge"]=choice!="stop"},ct);
            if(!Current())return;
            if(!value.Bool("enabled")||!value.Bool("eligible")||value.Str("applicationId")!=DiscordNative.AppId.ToString())
                throw new InvalidOperationException();
            discord=value;discordStatus="";
        }catch(Exception error){
            if(Current())discordStatus=choice=="guest"?"Guest access unavailable. You can still link Discord.":DiscordFailure(error,"Discord setup");
            return;
        }finally{if(Current()){discordBusy=false;RefreshDiscordViews();}}
        if(choice=="guest" || (choice=="confirm" && discord.Bool("linked"))){
            EndSocial();_=RestoreSocial();
        }
        next?.Invoke();
    }
    void GuestAction(){
        if(Guest){_=AccessDiscord("stop");return;}
        if(!discord.Bool("guestAvailable")||discord.Bool("linked"))return;
        TradeQuestion("ui667",()=>_=AccessDiscord("guest"),title:"Use Discord as a guest?",
            message:Consent("Use Discord friends without linking. Discord gets a game-specific ID. Linking later moves this guest’s connections to your Discord account."),doc:"AccountPrompts.editor.json",positive:Yes("Use guest"));
    }
    string SocialCaption()=>discordBusy||!discord.Bool("social")||!discord.Bool("linked")?"":!Eligible?"Resume Discord":discordReview!=0?ReviewCaption:socialConnection switch{
        SocialState.Busy=>"Connecting to Discord…",
        SocialState.Ready=>"Discord Social Experience",
        SocialState.Retry=>"Retry Discord connection",
        SocialState.Reauthorize=>browserRetry?"Retry in browser":"Reconnect Discord Social",
        SocialState.Opening=>"Opening Discord…",
        SocialState.OpenFailed=>"Retry opening Discord settings",
        _=>browserRetry?"Retry in browser":"Connect Discord Social"
    };
    const string ReviewCaption="Review permissions";
    int discordReview;
    static int ReviewMask(Exception error){
        const string prefix="discord_review_";
        if(error is not ApiException {Status:System.Net.HttpStatusCode.Forbidden} e ||
            !e.Code.StartsWith(prefix,StringComparison.Ordinal))return 0;
        return int.TryParse(e.Code[prefix.Length..],out var mask)&&e.Code==prefix+mask&&
            (mask==127||mask is >0 and <=63&&(mask&15)!=0)?mask:0;
    }
    static string ReviewText(int mask){
        var abilities=new[]{"manage lobbies","list DMs","read DMs","send DMs","list servers","list channels"};
        return "Discord also allows IRLMMO to "+
            string.Join(", ",abilities.Where((_,i)=>(mask&(1<<i))!=0))+". Save and renew access until you unlink? Voice stays separate.";
    }
    void ReviewDiscord(bool reconnect){
        int mask=discordReview;
        var owner=api?.UserId;var session=api?.SessionId;
        TradeQuestion("ui667",()=>{
            if(mask!=0&&mask==discordReview&&api?.UserId==owner&&api?.SessionId==session&&discord.Bool("linked")==reconnect)
                _=DiscordRequest(reconnect?"/reconnect":"/link",mask);
        },title:"Allow extra access?",message:ReviewText(mask),doc:"AccountPrompts.editor.json",positive:"Allow and retry");
    }
    void SocialAction(){
        if(SocialCaption()=="")return;
        if(!Eligible){
            TradeQuestion("ui667",()=>_=AccessDiscord("confirm"),title:"Resume Discord?",
                message:Consent("Resume Discord for this game account? Your existing link stays in place."),doc:"AccountPrompts.editor.json",positive:Yes("Resume"));
            return;
        }
        if(discordReview!=0){ReviewDiscord(true);return;}
        if(socialConnection is SocialState.Ready or SocialState.OpenFailed){
            if(preview)return;
            if(api?.UserId!=socialOwner||api.SessionId!=socialSession){EndSocial(SocialState.Retry);RefreshDiscordViews();return;}
            try{socialClient?.Open();}catch{EndSocial(SocialState.Retry);RefreshDiscordViews();}
        }else if(socialConnection==SocialState.Retry){ClearDiscordIssue();awaitingDiscordReady=true;_=RestoreSocial(true);}
        else if(socialConnection is SocialState.Connect or SocialState.Reauthorize)
            TradeQuestion("ui667",()=>_=DiscordRequest("/reconnect"),title:browserRetry?"Retry in your browser?":"Connect Discord Social?",
                message:"Approve the same Discord account. The server saves and renews access until you unlink.",
                doc:"AccountPrompts.editor.json",positive:"Connect");
    }
    // Only a new explicit attempt, a verified connection, unlink or sign-out ends this notice.
    string discordIssue="";
    bool browserRetry,awaitingDiscordReady;
    void ClearDiscordIssue(){discordIssue="";discordReview=0;browserRetry=awaitingDiscordReady=false;}
    void DiscordIssue(string issue,bool browser=false){
        discordReview=0;discordIssue=issue;browserRetry=browser;awaitingDiscordReady=false;
    }
    void ReportApproval(Exception error,bool browser){
        var mask=ReviewMask(error);
        if(mask!=0){
            DiscordIssue("Discord returned extra access. Review before saving.",browser);
            discordReview=mask;
        }else if(error is ApiException {Status:System.Net.HttpStatusCode.Forbidden,Code:"discord_scope_blocked"})
            DiscordIssue("Unsupported Discord permissions. Run Check-Discord on the server.");
        else DiscordIssue(DiscordFailure(error,"Approval"),!browser&&error is not OperationCanceledException);
    }
    static string DiscordFailure(Exception error,string stage){
        if(error is ApiException apiError){
            int status=(int)apiError.Status;
            return status switch{
                400=>$"{stage} 400. Start a fresh Discord approval.",
                401=>$"{stage} 401. Sign in to IRLMMO again.",
                403=>$"{stage} 403. The game server refused access.",
                409=>$"{stage} 409. Check that you approved the linked account.",
                429=>$"{stage} 429. Wait a minute before retrying.",
                502=>$"{stage} 502. Server could not verify Discord access.",
                _=>$"{stage} failed (HTTP {status}). Try again."
            };
        }
        if(error is OperationCanceledException)return stage+" timed out. Try again.";
        if(error is System.Net.Http.HttpRequestException)return stage+" could not reach the game server.";
        return stage+" failed. Check the Discord app and try again.";
    }
    void ReportDiscordState(SocialState state){
        if(state==SocialState.Ready){
            bool notify=awaitingDiscordReady;
            ClearDiscordIssue();
            if(notify&&!preview)ShowInteractionNotice("Discord Social connected. Open Social → Friends.");
        }else if(state==SocialState.Reauthorize){
            DiscordIssue("Discord SDK rejected this session. Approve the linked account.",true);
        }else if(state==SocialState.Retry){
            DiscordIssue("Discord SDK could not connect. Retry the connection.");
        }
    }
    async Task RestoreSocial(bool approved=false){
        if(preview||api==null||worldLifetime==null||discordSocialLoading||api.BaseUri.Scheme!="https"||api.UserId==""||api.SessionId=="")return;
        var ct=worldLifetime.Token;var user=api.UserId;var session=api.SessionId;
        int version=++socialGeneration;
        bool Same()=>version==socialGeneration&&!ct.IsCancellationRequested&&api.UserId==user&&api.SessionId==session;
        discordSocialLoading=true;
        if(socialClient==null){socialConnection=SocialState.Busy;RefreshDiscordViews();}
        long sent=Environment.TickCount64;
        bool startingSdk=false;
        try{
            var result=await api.PostAsync(DiscordRoute+"/session",new JsonObject{["expectedUserId"]=user},ct);
            if(!Same())return;
            if(!result.Bool("enabled")||result.Str("applicationId")!=DiscordNative.AppId.ToString()||!result.Bool("social")){
                EndSocial();
                if(approved)DiscordIssue("The server did not enable Discord Social. Check Server 794.");
                return;
            }
            // Keep only account metadata in the UI. The bearer belongs to the SDK session.
            var metadata=new JsonObject();
            foreach(var key in new[]{"enabled","applicationId","linked","eligible","hasGuest","guestAvailable","provisional","social","displayName"})
                if(result.At(key) is {} field)metadata[key]=field.DeepClone();
            if(!discordBusy||approved)discord=metadata;
            if(!result.Bool("eligible")||(!result.Bool("linked")&&!result.Bool("provisional"))||result.Str("accessToken")==""){
                bool wasActive=socialClient!=null;
                EndSocial();
                if(result.Bool("provisional")){DiscordIssue("Guest access unavailable. Retry or link Discord.");return;}
                if(approved||wasActive)DiscordIssue(!result.Bool("linked")?"Discord link missing. Check your game account.":
                    "No active Discord access returned. Approve the linked account.",result.Bool("linked"));
                return;
            }
            startingSdk=true;
            int previous=socialClient?.Generation??0;
            (socialClient??=new()).Accept(result,sent);
            if(previous!=0&&previous!=socialClient.Generation)ResetDiscordFriends();
            discordPrefs.Apply(result,socialClient.Subject,sent);nextPeople=0;
            socialOwner=user;socialSession=session;
        }catch(ApiException ex) when ((int)ex.Status is 404 or 501){
            if(Same()){EndSocial();if(approved)DiscordIssue("Session endpoint unavailable. Check Server 794.");}
        }catch(Exception ex){
            if(Same()){EndSocial(SocialState.Retry);DiscordIssue(DiscordFailure(ex,startingSdk?"SDK startup":"Session"));}
        }
        finally{
            if(version==socialGeneration)discordSocialLoading=false;
            if(!ct.IsCancellationRequested)RefreshDiscordViews();
        }
    }
    void PumpSocial(long now){
        if(socialClient==null)return;
        try{
            if(api?.UserId!=socialOwner||api.SessionId!=socialSession){EndSocial();RefreshDiscordViews();return;}
            DiscordNative.Discord_RunCallbacks();
            var state=socialClient.Poll(now);
            if(state!=socialConnection){
                if(state is SocialState.Retry or SocialState.Reauthorize)EndSocial(state);
                else socialConnection=state;
                ReportDiscordState(state);RefreshDiscordViews();
            }
            if(socialClient!=null&&state is DiscordSocial.State.Ready or DiscordSocial.State.OpenFailed)PumpDiscordFriends(now,socialClient);
            if(socialClient!=null&&now>=socialClient.RenewAt&&!discordSocialLoading)_=RestoreSocial();
        }catch{EndSocial(SocialState.Retry);DiscordIssue("Discord SDK interrupted. Retry the connection.");RefreshDiscordViews();}
    }
    void InitializeDiscord(){
        if(!preview)_=RestoreSocial();
        if(!preview&&api?.UserId.Length>0)try{sharing=File.Exists(SharingFile)&&File.ReadAllText(SharingFile)=="enabled";}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        map!.SpeakerFor=id=>voice?.Indicator(id==""?MyCharacterId:id)??Speaker.Hidden;
    }
    void SharePresence(bool on){
        if(preview){ShowInteractionNotice("Sign in to use Discord Rich Presence.");return;}
        if(api==null||api.UserId=="")return;
        sharing=on;
        if(!on){presence?.Dispose();presence=null;}
        try{Directory.CreateDirectory(Path.GetDirectoryName(SharingFile)!);File.WriteAllText(SharingFile,on?"enabled":"disabled");}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){discordStatus="Could not save this device preference.";}
        nextPresence=0;presenceError="";RefreshDiscordViews();
    }
    private string presenceError="";
    private (TextBlock Account,Button Link,Button Social,Button Share,TextBlock Preview)? settingsDiscord;
    string ActivityCaption()=>sharing&&!Eligible?"Activity paused. Confirm your age to resume Discord.":linkedActivity?"Sharing on your linked account. Manage in Friends → Discord.":!sharing?"Sharing is off. Rich Presence uses the Discord app on this PC.":
        presenceError!=""?presenceError:presence?.Status??"Waiting for a connected game session.";
    string AccountCaption(){
        if(discordIssue!="")return discordIssue;
        if(awaitingDiscordReady)return "Approved. Connecting to Discord Social…";
        if(discordStatus!="")return discordStatus;
        if(discord==null)return preview?"Local preview. No Discord connection.":"Checking Discord account…";
        if(Guest)return "Discord guest · Link for party invites and voice.";
        if(!discord.Bool("linked"))return "Link Discord to find friends and join parties.";
        var name=discord.Str("displayName").Trim();
        string account=name.Length==0?"Discord linked":"Linked to "+name[..Math.Min(80,name.Length)];
        return DiscordReady?"Connected · "+account:account;
    }
    string LinkCaption()=>discordBusy?(authorization!=null?"Cancel linking":""):
        discord==null?"Check again":discord.Bool("linked")?"Unlink Discord":discordReview!=0?ReviewCaption:browserRetry?"Retry in browser":"Link Discord";
    string ShareCaption()=>sharing?"Turn off Rich Presence":"Turn on Rich Presence";
    void AccountAction(){
        if(discordBusy){authorization?.Cancel();return;}
        if(discord==null){
            if(preview)ShowInteractionNotice("Sign in to manage Discord.");
            else _=DiscordRequest("");
            return;
        }
        if(discord.Bool("linked"))
            TradeQuestion("ui787",()=>_=DiscordRequest("/unlink"),title:"Unlink Discord?",
                message:"End voice, turn off sharing here and remove your link. The server will try to revoke saved access. You can also remove IRLMMO from Discord Authorized Apps.",
                doc:"AccountPrompts.editor.json",positive:"Unlink");
        else if(discordReview!=0)ReviewDiscord(false);
        else TradeQuestion("ui667",()=>_=AccessDiscord("confirm",()=>_=DiscordRequest("/link")),title:browserRetry?"Retry in your browser?":"Link Discord?",
            message:Consent("Find friends and join parties. IRLMMO saves and renews access until you unlink. Voice is separate."+(discord.Bool("hasGuest")?" Move guest connections to this account.":"")),
            doc:"AccountPrompts.editor.json",positive:Yes("Link"));
    }
    void SharingAction(){
        if(sharing){SharePresence(false);return;}
        TradeQuestion("ui667",()=>_=AccessDiscord("confirm",()=>SharePresence(true)),title:"Share activity on Discord?",
            message:Consent("Share activity, time and party size through desktop Discord, even when switching windows. No location or names."),
            doc:"AccountPrompts.editor.json",positive:Yes("Share"));
    }
    void UpdateDiscordPreview(){
        var text=ActivityCaption();
        if(presencePreview!=null)presencePreview.Text=text;
        if(settingsDiscord is {} row){row.Preview.Text=text;row.Preview.ToolTip=text;}
    }
    void RefreshDiscordViews(){
        if(settingsDiscord is {} row){
            row.Account.Text=AccountCaption();row.Account.ToolTip=row.Account.Text;
            row.Link.Content=LinkCaption();
            row.Link.Visibility=LinkCaption()==""?Visibility.Collapsed:Visibility.Visible;
            row.Link.IsEnabled=!preview||discord!=null||discordStatus!="";
            row.Social.Content=SocialCaption();
            row.Social.Visibility=SocialCaption()==""?Visibility.Collapsed:Visibility.Visible;
            row.Social.IsEnabled=socialConnection is not (SocialState.Busy or SocialState.Opening);
            row.Share.Content=ShareCaption();row.Share.IsEnabled=sharing||(!discordBusy&&discord!=null);
        }
        if(socialScene=="Discord"&&panels.ContainsKey("Social"))RenderDiscord();
        if(socialScene=="Party voice"&&voiceTarget==null&&panels.ContainsKey("Social"))RenderSocial("Party voice");
        // The Social panel and Settings can be open at the same time.
        UpdateDiscordPreview();RefreshDiscordFriends();
    }
    void AddDiscordSettings(StackPanel list,WindowForm form){
        var account=form.Text("discordStatus","");
        var social=form.Action("discordSocial","",SocialAction);
        var link=form.Action("discordLink","",AccountAction);
        var share=form.Action("discordSharing","",SharingAction);
        var status=form.Text("discordPreview","");
        list.Children.Add(form.Text("discordTitle",form.Part("discordTitle").Str("text")));
        list.Children.Add(account);list.Children.Add(social);list.Children.Add(link);list.Children.Add(share);list.Children.Add(status);
        settingsDiscord=(account,link,social,share,status);
        RefreshDiscordViews();
    }
    void OpenDiscord(){
        if(!panels.ContainsKey("Social"))OpenPanel("Social");
        else BringFront(panels["Social"]);
        RenderDiscord();if(!preview)_=DiscordRequest("");
    }
    void RenderDiscord(){
        if(!panels.ContainsKey("Social"))return;
        socialScene="Discord";var ui=SocialUi("Player actions","Discord","Account and activity");
        ui.Values["social.back"]="Back";ui.Actions["social.back"]=()=>RenderSocial("Safety");
        var rows=new List<JsonNode>();
        void TextRow(string caption,bool live=false){
            string suffix=".discord."+rows.Count,key="friendDetailsBody"+suffix;
            rows.Add(RepeatNode(SocialDoc,"friendDetailsBody",suffix,ui));ui.Heights[key]=live?89:68;
            var label=Label(caption,14,cream);label.TextWrapping=TextWrapping.Wrap;label.Margin=new Thickness(6);
            ui.Controls[key]=label;if(live)presencePreview=label;
        }
        void Choice(string label,Action run){
            string suffix=".discord."+rows.Count;rows.Add(RepeatNode(SocialDoc,"nearby0",suffix,ui,run));ui.Values["nearby0"+suffix]=label;
        }
        TextRow(AccountCaption());
        if(SocialCaption()!="")Choice(SocialCaption(),SocialAction);
        if(LinkCaption()!="")Choice(LinkCaption(),AccountAction);
        TextRow("Rich Presence uses desktop Discord. Your linked voice account can be different.");
        Choice(ShareCaption(),SharingAction);
        TextRow(ActivityCaption(),true);
        Choice(indoor is null or {Cottage:true}?"Party voice":$"Party and {indoor.Place} voice",()=>RenderSocial("Party voice"));
        ui.Collections["playerActions"]=()=>rows;ShowSharedPanel("Social",ui);
    }
    async Task<JsonObject> AuthorizeDiscord(bool communication,CancellationToken ct,bool browser=false){
        if(authorization!=null)throw new InvalidOperationException("Finish the current Discord request first.");
        using var attempt=CancellationTokenSource.CreateLinkedTokenSource(ct);authorization=attempt;
        if(!communication)RefreshDiscordViews();
        try{
            var signIn=new DiscordAuthorization(communication);
            return browser?await signIn.RunBrowser(attempt.Token):await signIn.Run(attempt.Token);
        }
        finally{if(authorization==attempt)authorization=null;}
    }
    async Task DiscordRequest(string suffix,int approvedExtras=0){
        if(preview||discordBusy||api==null||worldLifetime==null)return;
        var ct=worldLifetime.Token;var user=api.UserId;var session=api.SessionId;
        bool Same()=>!ct.IsCancellationRequested&&api.UserId==user&&api.SessionId==session;
        if(user==""||session==""||api.BaseUri.Scheme!="https"){discordStatus="Sign in again before using Discord.";RefreshDiscordViews();return;}
        bool linking=suffix is "/link" or "/reconnect";
        bool browser=linking&&browserRetry;
        bool received=false;
        if(suffix!="")ClearDiscordIssue();
        discordBusy=true;
        discordStatus=suffix switch{"/link" or "/reconnect"=>browser?DiscordAuthorization.BrowserWaiting:DiscordAuthorization.Waiting,"/unlink"=>"Unlinking Discord…",_=>"Checking Discord account…"};
        RefreshDiscordViews();
        try{
            if(suffix=="/unlink"){EndSocial();SharePresence(false);await LeaveVoice();}
            var data=linking?await AuthorizeDiscord(false,ct,browser):new JsonObject();
            if(!Same())return;
            if(linking){
                if(approvedExtras!=0)data["approvedExtras"]=approvedExtras;
                data["mergeGuest"]=discord.Bool("hasGuest");
                received=true;data["social"]=true;data["reconnect"]=suffix=="/reconnect";
                discordStatus=DiscordAuthorization.Checking;RefreshDiscordViews();
            }
            data["expectedUserId"]=user;
            var result=suffix==""?await api.GetAsync(DiscordRoute,ct):await api.PostAsync(DiscordRoute+(linking?"/link":suffix),data,ct);
            if(!Same())return;
            if(result.At("linked") is not JsonValue linked||!linked.TryGetValue<bool>(out _)||!result.Bool("enabled")||result.Str("applicationId")!=DiscordNative.AppId.ToString()){discord=null;discordStatus="Discord linking is unavailable on this server.";}
            else{
                discord=result;discordStatus="";
                if((!result.Bool("linked")&&!result.Bool("provisional"))||!result.Bool("social")||!Eligible){
                    EndSocial();
                    if(linking)DiscordIssue("Approval received but Social is unavailable. Check Server 794.");
                }else if(linking){
                    EndSocial();awaitingDiscordReady=true;
                    await RestoreSocial(true);
                }else if(socialClient==null&&!discordSocialLoading&&discordIssue==""){
                    EndSocial();_=RestoreSocial();
                }
                if(suffix=="/unlink"&&!result.Bool("revoked"))discordStatus="Unlinked. Remove IRLMMO from Discord Authorized Apps to finish revoking access.";
            }
        }catch(Exception ex){
            if(Same()){
                if(linking&&received){
                    ReportApproval(ex,browser);discordStatus="";
                }else if(linking){
                    string issue=
                        ex is OperationCanceledException?"Discord approval cancelled.":
                        ex is InvalidOperationException?ex.Message:"Could not open Discord approval.";
                    DiscordIssue(issue,!browser&&ex is not OperationCanceledException);
                    discordStatus="";
                }else{
                    discordStatus=DiscordFailure(ex,suffix=="/unlink"?"Unlink":"Account");
                }
            }
        }
        finally{if(!ct.IsCancellationRequested){discordBusy=false;RefreshDiscordViews();}}
    }
    string RoomVoiceLabel(IndoorView view){
        var place=view.Hall?"Hall":"Tavern";
        if(voiceTarget?.Proximity!=true)return "Join "+place+" Voice";
        if(voice?.Live!=true)return place+" Voice…";
        if(voice.Deaf)return place+" • Deafened";
        if(voice.Muted)return place+" • Muted";
        return place+" Voice • "+voice.PeerCount+" connected";
    }
    string? PartyVoiceShortcut(){
        var party=partyState.At("party");
        string group=party.Str("partyId");
        if(!discord.Bool("linked")||discord.Bool("provisional")||string.IsNullOrWhiteSpace(group)||
           string.IsNullOrWhiteSpace(MyCharacterId))return null;
        if(voiceTarget is {} current&&(current.Character!=MyCharacterId||(!current.Proximity&&current.GroupId!=group)))return null;
        return party.Rows("members").Any(m=>m.Str("characterId")==MyCharacterId&&m.Str("memberKind")!="party_assistant")?group:null;
    }

    void ConfirmPartyVoice(string group){
        if(PartyVoiceShortcut()!=group||voiceTarget is {Proximity:false})return;
        if(!Eligible){SocialAction();return;}
        var previous=voiceTarget;
        bool switching=previous?.Proximity==true;
        async Task Confirm(){
            if(voiceTarget!=previous||PartyVoiceShortcut()!=group)return;
            if(switching)await LeaveVoice();
            if(voiceTarget!=null||PartyVoiceShortcut()!=group||(!preview&&!IsActive))return;
            await JoinVoice();
            if(voiceTarget==null&&voiceStatus!=""&&socialScene!="Party voice")ShowInteractionNotice(voiceStatus);
        }
        TradeQuestion("ui667",()=>_=Confirm(),title:switching?"Switch to Party voice?":"Join Party voice?",
            message:(switching?"Switching ends your nearby call. ":"")+"Discord carries the audio. Party members can see your Discord identity. Push to talk uses V or the microphone button.",
            doc:"AccountPrompts.editor.json",positive:switching?"Switch":"Join voice");
    }

    void OpenRoomVoice(IndoorView view){
        if(indoor!=view||!view.Ready||changingFloor)return;
        if(voiceTarget!=null){OpenSocial("Party voice");return;}
        if(!preview&&(!discord.Bool("linked")||!Eligible)){OpenSocial("Party voice");return;}
        TradeQuestion("ui667",()=>{if(indoor==view&&view.Ready&&!changingFloor)_=JoinVoice(true);},
            title:$"Join {view.Place} voice?",message:"Discord carries the audio. Players in this room can see your Discord identity. Voices fade between 3 and 12 metres. Distance does not guarantee privacy. Hold V to speak.",doc:"AccountPrompts.editor.json",positive:"Join voice");
    }
    private void RenderVoice(SharedUi ui){
        var party=partyState.At("party");
        var active=voice!=null;
        var location=indoor is {Ready:true,Cottage:false}?indoor:null;
        voiceText=Label(VoiceCaption(),13,cream);voiceText.TextWrapping=TextWrapping.Wrap;ui.Controls["voiceStateBody"]=voiceText;
        ui.Heights["voiceStateBody"]=82;
        void Action(string key,string caption,Action execute,bool show=true){
            if(!show){ui.Hidden.Add(key);return;}
            EnableAction(ui,"social."+key,caption,true,execute);
        }
        bool setup=!preview&&voiceTarget==null&&(!discord.Bool("linked")||!Eligible);
        if(setup){
            var caption=discordBusy?"Checking Discord…":discord.Bool("linked")?"Resume Discord":LinkCaption();
            EnableAction(ui,"social.joinVoice",caption,!discordBusy,()=>{
                if(discord.Bool("linked"))SocialAction();else AccountAction();
            });
        }else if(!active&&voiceTarget==null&&party==null&&indoor is {Ready:true,Cottage:false} room)
            Action("joinVoice","Join "+room.Place+" voice",()=>OpenRoomVoice(room));
        else Action("joinVoice",location!=null?"Join party voice":"Join voice",()=>ConfirmPartyVoice(party.Str("partyId")),!active&&voiceTarget==null&&party!=null);
        if(active)EnableAction(ui,"social.muteVoice",voice!.Muted?"Unmute":"Mute",!voice.Deaf,()=>SetVoice("mute"));
        else ui.Hidden.Add("muteVoice");
        Action("deafen",voice?.Deaf==true?"Undeafen":"Deafen",()=>SetVoice("deaf"),active);
        Action("leaveVoice",active?"Leave voice":"Cancel",()=>_=LeaveVoice(),voiceTarget!=null);
        if(voice is {Live:true,Muted:false,Deaf:false}&&!automaticVoice){
            var hold=new Button{Content="Hold to talk  •  V"};WireTalk(hold);ui.Controls["social.talk"]=hold;
        }else ui.Hidden.Add("talk");
        var rows=catalog.Node(SocialDoc,"partyVoice")!.Rows("children").ToList();
        var members=voice is {Live:true} call ? call.Room.People.Where(p=>p.Discord!=call.Room.Self&&call.InCall(p)).ToArray():Array.Empty<VoiceMember>();
        var names=party.Rows("members").Where(p=>p.Str("memberKind")!="party_assistant").ToList();
        string Display(VoiceMember p)=>voiceTarget?.Proximity==true?indoor?.VoiceName(p.Character)??"":
            names.FirstOrDefault(m=>m.Str("characterId")==p.Character).Str("displayName");
        rows.RemoveAll(t=>t.Str("id")=="voicePeer0");
        if(!setup&&party!=null&&voiceTarget==null&&location!=null){
            rows.Add(RepeatNode(SocialDoc,"nearby0",".runtime.room",ui,()=>OpenRoomVoice(location)));
            ui.Values["nearby0.runtime.room"]="Join "+location.Place+" voice";
        }
        int index=0;
        foreach(var member in members){
            var who=Display(member);
            if(string.IsNullOrWhiteSpace(who))continue;
            var current=voice!;
            var suffix=".runtime."+index++;
            int level=current.Mix.Level(member);
            var label=SafeName(who);
            if(label.Length>20)label=string.Concat(System.Globalization.StringInfo.ParseCombiningCharacters(label).Take(20).Select(i=>System.Globalization.StringInfo.GetNextTextElement(label,i)));
            ui.Values["voicePeer0"+suffix]=label+"   ·   "+(level==0?"Muted":level+"%");
            rows.Add(RepeatNode(SocialDoc,"voicePeer0",suffix,ui,()=>{
                if(current!=voice||!current.Live)return;
                current.Cycle(member);
                RenderSocial("Party voice");
            }));
        }
        if(index>0)ui.Values["social.voiceLevels"]="Tap a name for 50%, mute or full volume. Only you hear the change.";
        else ui.Hidden.Add("voiceLevelsBody");
        if(active){
            var original=voice;
            rows.Add(RepeatNode(SocialDoc,"nearby0",".runtime.mode",ui,()=>{
                if(voice!=original)return;
                if(automaticVoice)SetVoice("mode");
                else TradeQuestion("ui667",()=>{if(voice==original)SetVoice("mode");},title:"Voice activation",message:"Your microphone will transmit when you speak while the game is active.",doc:"AccountPrompts.editor.json",positive:"Enable");
            }));
            ui.Values["nearby0.runtime.mode"]=automaticVoice?"Switch to push to talk":"Enable voice activation";
        }
        ui.Collections["partyVoice"]=()=>rows;
    }
    string VoiceCaption()=>(voice is {Live:true} live?live.RosterLabel(voiceTarget?.Proximity==true)+"  |  ":"")+(voiceTarget?.Proximity==true?$"{indoor?.Place} voice - ":"")+(voice switch{
        {Waiting:true}=>"Checking the voice roster. Audio is paused.",
        {Live:false}=>"Connecting to Discord...",
        {Deaf:true}=>"Deafened • Voice is off in both directions.",
        {Muted:true}=>"Microphone muted.",
        {Live:true,AudioReady:false}=>"Audio paused. Rejoin if this continues.",
        {Live:true}=>automaticVoice?"Voice activation":"Hold V to speak",
        _ when !preview&&voiceTarget==null&&(!discord.Bool("linked")||!Eligible)=>discordStatus!=""?discordStatus:
            "Connect Discord to talk in your party or nearby room. Voice needs separate approval.",
        _=>voiceStatus!=""?voiceStatus:indoor is {Ready:true,Cottage:false}?
            (partyState.At("party")!=null?$"Choose your party or nearby players in the {indoor.Place}. Hold V to speak.":$"Join {indoor.Place} voice to talk to nearby adventurers. Hold V to speak."):partyState.At("party")==null?"Create or join a party to use voice.":"Join Discord voice to speak with your party. Text chat stays available."
    });
    void UpdateVoiceUi(){
        if(socialScene=="Party voice"&&panels.ContainsKey("Social"))RenderSocial("Party voice");
        if(voiceOverlay!=null)hud?.Children.Remove(voiceOverlay);voiceOverlay=null;
        if(voice==null||hud==null)return;
        voiceOverlay=new Button{Width=114,Height=45};
        SharedUi.StyleButton(voiceOverlay,catalog.Node(SocialDoc,"talk")!);WireTalk(voiceOverlay);
        hud.Children.Add(voiceOverlay);Panel.SetZIndex(voiceOverlay,5);PositionVoice();lastVoiceText="";
    }
    void PositionVoice(){
        if(voiceOverlay==null)return;
        Canvas.SetLeft(voiceOverlay,Math.Max(8,root.ActualWidth/2-350));Canvas.SetTop(voiceOverlay,Math.Max(4,root.ActualHeight-70));
    }
    void WireTalk(Button b){
        b.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(voice==null)return;
            if(voice.Deaf)SetVoice("deaf");else if(voice.Muted||automaticVoice)SetVoice("mute");
            else{b.CaptureMouse();SetVoice("hold");}
            e.Handled=true;
        };
        b.PreviewMouseLeftButtonUp+=(_,e)=>{SetVoice("release");b.ReleaseMouseCapture();e.Handled=true;};
        b.LostMouseCapture+=(_,_)=>SetVoice("release");
    }
    void SetVoice(string action){
        if(voice==null)return;
        voice.Hold(action=="hold",IsActive);
        if(action=="mute"&&!voice.Deaf)voice.Muted=!voice.Muted;
        if(action=="deaf")voice.Deaf=!voice.Deaf;
        if(action=="mode")voice.Automatic=automaticVoice=!automaticVoice;
        voice.Audio();
        if(action is "mode" or "deaf" or "mute")UpdateVoiceUi();
    }
    async Task JoinVoice(bool nearby=false,bool muted=false,bool deaf=false){
        if(preview){voiceStatus="Local preview. Sign in to join Discord voice.";UpdateVoiceUi();return;}
        if(voiceTarget!=null||worldLifetime==null||api==null||api.UserId==""||api.SessionId==""||api.BaseUri.Scheme!="https")return;
        var ct=worldLifetime.Token;
        if(!Eligible){voiceStatus="Confirm your age in Discord account to use voice.";UpdateVoiceUi();return;}
        if(nearby&&indoor is not {Ready:true,Cottage:false})return;
        var t=new VoiceTarget(api.UserId,api.SessionId,MyCharacterId,nearby?indoor!.Local.Id:partyState.At("party").Str("partyId"),Guid.NewGuid().ToString(),nearby?indoor!.Local.Revision:0,nearby?indoor!.Local.Zone:"interior");
        if(!t.Owns(api,MyCharacterId,partyState.At("party"),indoor))return;
        voiceTarget=t;voiceStatus="Connecting to Discord...";UpdateVoiceUi();
        bool Current()=>!ct.IsCancellationRequested&&voiceTarget==t&&t.Owns(api,MyCharacterId,partyState.At("party"),indoor);
        try{
            var response=await api.PostAsync(DiscordRoute+t.Endpoint+"/join",t.Body(),ct);
            if(!Current())return;
            if(response.Str("state")=="authorize"){
                voiceStatus="Approve voice access in Discord.";UpdateVoiceUi();
                var grant=await AuthorizeDiscord(true,ct);
                // The OAuth browser can still be in the foreground after the callback.
                for(int i=0;i<200&&!IsActive&&Current();i++)await Task.Delay(100,ct);
                if(!Current())return;
                if(!IsActive){voiceStatus="Return to the game and join again.";return;}
                grant["expectedUserId"]=t.User;var body=t.Body();body["grant"]=grant;
                response=await api.PostAsync(DiscordRoute+t.Endpoint+"/join",body,ct);
            }
            if(!Current())return;
            if(response.Str("state")!="connected"){
                voiceStatus=response.Str("state") switch{
                    "unlinked"=>"Link your Discord account first.","wrong_account"=>"Use the Discord account linked to this player.",
                    "changed"=>"The voice roster changed. Join again.","blocked"=>"Privacy settings prevent this call.",
                    "busy"=>"Previous call still closing. Try again shortly.","denied"=>"Discord denied microphone access.",_=>"Discord voice is unavailable."};
                return;
            }
            var room=new VoiceRoom(response,t,true);
            if(!IsActive){voiceStatus="Return to the game and join again.";return;}
            voice=new DiscordVoice(room,response.Str("accessToken")){Muted=muted,Deaf=deaf};nextVoiceRead=Environment.TickCount64+6000;
            voiceStatus="";UpdateVoiceUi();
        }catch(OperationCanceledException){if(Current())voiceStatus="Voice authorization cancelled.";}
        catch(Exception){if(Current())voiceStatus="Could not connect to Discord voice. Check your account and microphone permissions.";}
        finally{if(voiceTarget==t&&voice==null)await LeaveVoice(voiceStatus);}
    }
    async Task RefreshVoice(VoiceTarget target,CancellationToken ct){
        refreshingVoice=true;
        try{
            var response=await api!.PostAsync(DiscordRoute+target.Endpoint+"/refresh",target.Body(),ct);
            if(!ct.IsCancellationRequested&&target==voiceTarget&&voice!=null){
                if(response.Str("state")=="blocked"){await LeaveVoice("Voice stopped for privacy. Check your block settings.");return;}
                var room=new VoiceRoom(response,target,false);
                bool changed=!voice.Room.People.SequenceEqual(room.People);
                voice.Refresh(room);
                if(changed&&socialScene=="Party voice"&&panels.ContainsKey("Social"))RenderSocial("Party voice");
            }
        }catch(Exception){if(!ct.IsCancellationRequested&&target==voiceTarget)await LeaveVoice("Could not verify your room. Voice is off.");}
        finally{if(target==voiceTarget)refreshingVoice=false;}
    }
    async Task LeaveVoice(string message=""){
        var target=voiceTarget;voiceTarget=null;
        if(target!=null)authorization?.Cancel();
        voice?.Dispose();voice=null;automaticVoice=refreshingVoice=false;voiceStatus=message;UpdateVoiceUi();
        if(target==null||api?.SessionId!=target.Session||api.UserId!=target.User)return;
        try{using var timeout=new CancellationTokenSource(5000);await api.PostAsync(DiscordRoute+target.Endpoint+"/leave",target.Body(),timeout.Token);}catch{ /* The server expires abandoned leases. */ }
    }
    async Task StopDiscord(){
        EndSocial();ClearDiscordIssue();authorization?.Cancel();authorization=null;
        presence?.Dispose();presence=null;discord=null;discordStatus=presenceError="";discordBusy=sharing=false;
        settingsDiscord=null;presencePreview=null;nextPresence=0;
        await LeaveVoice();
    }
    string eventActivity="WORLD_EVENT",eventActivitySpawn="";
    internal static string EventActivity(JsonNode nearby,string spawn){
        foreach(var item in nearby.Rows("events")){
            if(item.Str("status").ToLowerInvariant() is not ("active" or "resolution_grace")||
               !item.Rows("creatures").Any(c=>!c.Str("status").Equals("defeated",StringComparison.OrdinalIgnoreCase)&&
                c.Str("creatureSpawnId").Equals(spawn,StringComparison.OrdinalIgnoreCase)))continue;
            return item.Str("eventDefinitionId").Trim().ToLowerInvariant() switch{
                "world_event.minor.slime_bloom.v1"=>"SLIME_BLOOM","world_event.minor.bone_rising.v1"=>"BONE_RISING",_=>"WORLD_EVENT"};
        }
        return "WORLD_EVENT";
    }
    async Task ReadEventActivity(string spawn,CancellationToken ct){
        try{
            var nearby=await api!.GetAsync("/api/game/world-events/nearby",ct);
            if(!ct.IsCancellationRequested&&combatSpawn==spawn&&eventActivitySpawn==spawn)eventActivity=EventActivity(nearby,spawn);
        }catch(Exception){/* The marker still identifies a world event. */}
    }
    string? ActivityScene(){
        if(map==null)return null;
        if(combatSnapshot!=null){
            if(combatSnapshot.Str("status") is "defeat" or "defeated")return "DEATH";
            if(CombatApi.Terminal(combatSnapshot))return null;
            if(encounterSource?.WorldEvent==true){
                if(eventActivitySpawn!=combatSpawn&&worldLifetime!=null){
                    eventActivitySpawn=combatSpawn;eventActivity="WORLD_EVENT";
                    var known=fieldEvents?.Activity(combatSpawn,Environment.TickCount64);
                if(known!=null)eventActivity=known;
                else _=ReadEventActivity(combatSpawn,worldLifetime.Token);
                }
                return eventActivity;
            }
            return "COMBAT";
        }
        eventActivitySpawn="";eventActivity="WORLD_EVENT";
        if(indoor!=null){
            if(!indoor.Ready||indoor.Local.Character!=MyCharacterId)return null;
            if(run!=null)return "DUNGEON";
            return indoor.Hall?(indoor.Local.Zone=="front_yard"?"COURTYARD":"GUILD_HALL"):"HOME";
        }
        if(villageWalk is {Paused:false}&&world?.Connected==true)return "VILLAGE";
        if(!preview&&(!presenceHealthy||world?.Connected!=true))return null;
        if(map.Spectral)return "DEATH";
        if(InProcedural)return "DUNGEON";
        var top=panels.Values.OrderByDescending(Panel.GetZIndex).FirstOrDefault()?.Tag as string;
        if(top is "Inventory" or "Character" or "Quests")return top=="Quests"?"JOURNAL":top.ToUpperInvariant();
        if(map.Village?.Boundary is {Length:>2} poly){
            var p=map.Position;bool inside=false;
            for(int i=0,j=poly.Length-1;i<poly.Length;j=i++){
                var a=poly[i];var b=poly[j];
                if((a.Latitude>p.Latitude)!=(b.Latitude>p.Latitude)&&p.Longitude<(b.Longitude-a.Longitude)*(p.Latitude-a.Latitude)/(b.Latitude-a.Latitude)+a.Longitude)inside=!inside;
            }
            if(inside)return "VILLAGE";
        }
        return map.IsWalking?"WALKING":"WORLD";
    }
    void DiscordTick(long now){
        if(preview||worldLifetime==null||now<nextDiscordTick)return;
        nextDiscordTick=now+40;UpdatePartySpeakers();PumpSocial(now);
        try{
            if(Eligible&&sharing&&!linkedActivity&&worldLifetime.IsCancellationRequested==false&&now>=nextPresence){
                // Window focus gates microphone and input. RPC belongs to the signed-in game session.
                try {
                    nextPresence=now+500;
                    if(ActivityScene() is {} scene){
                        var party=partyState.At("party");var members=party.Rows("members").Where(p=>p.Str("memberKind")!="party_assistant").ToArray();
                        int count=partyState==null?0:party==null?1:members.Any(p=>p.Str("characterId")==MyCharacterId)?members.Length:0;
                        (presence??=new()).Update(scene,combatSnapshot==null&&indoor==null?count:0);
                    }else{presence?.Dispose();presence=null;}
                    presenceError="";
                } catch(Exception ex) {
                    nextPresence=now+30000;
                    presenceError=ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException
                        ? "Discord SDK missing or incompatible. Repair the game installation."
                        : "Discord activity unavailable. Retrying automatically.";
                    presence?.Dispose();presence=null;
                }
                UpdateDiscordPreview();
            }
            if(voice!=null||presence!=null)DiscordNative.Discord_RunCallbacks();
            if(voiceTarget is not {} target||voice==null)return;
            var allowed=target.Proximity?voice.Room.People.Select(p=>p.Character).ToHashSet(StringComparer.OrdinalIgnoreCase):partyState.At("party").Rows("members").Where(m=>m.Str("memberKind")!="party_assistant").Select(m=>m.Str("characterId")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int volume=(int)Math.Round(audio.Level(0)*audio.Level(4)/100d);
            bool wasLive=voice.Live;
            int rosterRevision=voice.RosterRevision;
            if(!IsActive||!target.Owns(api,MyCharacterId,partyState.At("party"),indoor)||!voice.Pump(volume,allowed,target.Proximity?indoor:null)){
                var reason=voice.PrivacyStop?"Voice stopped for privacy. A Discord block applies in this call.":"Voice disconnected. Join again to reconnect.";
                _=LeaveVoice(reason);
                if(socialScene!="Party voice"||!panels.ContainsKey("Social"))ShowInteractionNotice(reason);
                return;
            }
            if((wasLive!=voice.Live||rosterRevision!=voice.RosterRevision)&&socialScene=="Party voice"&&panels.ContainsKey("Social"))RenderSocial("Party voice");
            if(!refreshingVoice&&now>=nextVoiceRead){nextVoiceRead=now+(voice.Waiting?3000:6000);_=RefreshVoice(target,worldLifetime.Token);}
            if(voice==null)return;
            var indicator=voice.Indicator(MyCharacterId);
            string label=!voice.Live?"Connecting...":voice.Deaf?"Deafened":voice.Muted?"Muted":!voice.AudioReady?"Audio paused":indicator==Speaker.Talking?(voice.PeerCount==0?"Mic input":"Speaking"):indicator==Speaker.Open?"Mic open":automaticVoice?"Tap to mute":"Hold V to talk";
            if(voiceOverlay!=null&&label!=lastVoiceText){
                lastVoiceText=label;voiceOverlay.Content=label;
                voiceOverlay.Background=indicator is Speaker.Talking or Speaker.Open
                    ? UiCatalog.Brush(null,"",indicator==Speaker.Talking?"#0F6A4C":"#765211") : WebsiteTheme.Control;
            }
            if(voiceText!=null)voiceText.Text=VoiceCaption();
        }catch(Exception){
            presence?.Dispose();presence=null;nextPresence=now+30000;
            presenceError="Discord could not start. Check the Windows SDK installation.";
            UpdateDiscordPreview();_=LeaveVoice("Discord could not start.");
            ShowInteractionNotice("Discord could not start. Check the Windows SDK installation.");
        }
    }
}
