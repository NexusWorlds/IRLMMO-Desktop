using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    DiscordPeer[] discordPeers=[];
    DiscordPreferences discordPrefs=new();
    long nextPartySize,nextLinkedLine;
    bool sizePending;
    int sizeMisses;
    string linkedLine="";
    const string HostingLine="Hosting a party · Ask to Join";
    string CurrentLinkedLine()=>ActivityScene() is {} scene && DiscordPresence.Lines.TryGetValue(scene,out var lines)
        ?lines[0]:"Adventuring in IRLMMO";
    async Task SyncDiscordSize(DiscordRoom room){
        int seq=partyOperation;
        sizePending=true;
        var response=await SendPartyCommand("size",room.Secret,0);
        if(seq!=partyOperation)return;
        sizePending=false;
        if(!DiscordReady||socialClient==null||room!=discordRoom)return;
        int count=response.Int("count");
        if(!response.Bool("ok")||count<1||count>=room.Max||response.Int("max")!=room.Max){
            if(response.Bool("closed")||++sizeMisses>=2){
                StopLinked();DiscordFeedback("Hosting ended. Check party space and leadership.");
            }
            return;
        }
        sizeMisses=0;
        if(!DiscordWorking&&count!=room.Count){
            discordRoom=new DiscordRoom(room.Secret,room.Room,count,room.Max,room.Until);
            socialClient.Publish(discordRoom,linkedStarted,HostingLine);
            RefreshDiscordFriends();
        }
    }
    void RefreshLinkedActivity(long now,DiscordSocial connection){
        if(!linkedActivity||DiscordWorking||sizePending)return;
        if(discordRoom!=null){
            if(discordPrefs.Sync && now>=nextPartySize){
                nextPartySize=now+20000;_=SyncDiscordSize(discordRoom);
            }
        }else if(now>=nextLinkedLine){
            nextLinkedLine=now+15000;
            string line=CurrentLinkedLine();
            if(linkedLine!=line){linkedLine=line;connection.Publish(null,linkedStarted,line);}
        }
    }
    int discordPage,partyOperation;
    ulong pickedDiscord,linkedStarted;
    bool linkedActivity,partyRequest;
    long nextPeople,operationDeadline;
    DiscordRoom? discordRoom;
    string discordFeedback="";
    string? pendingDiscordJoin;
    Action<bool>? sdkResult;
    bool DiscordReady=>socialConnection is DiscordSocial.State.Ready or DiscordSocial.State.OpenFailed;
    bool DiscordWorking=>partyRequest||sdkResult!=null;
    void RefreshDiscordFriends(){
        if(!panels.ContainsKey("Social"))return;
        if(socialScene=="Discord friends"||socialScene=="Discord search"&&!DiscordReady)ShowDiscordFriends();
        else if(socialScene=="Friends"&&!preview)RenderSocial("Friends");
    }
    void DiscordFeedback(string text){
        discordFeedback=text;
        if(socialScene!="Discord friends"||!panels.ContainsKey("Social"))ShowInteractionNotice(text);
        RefreshDiscordFriends();
    }
    void ResetDiscordFriends(){
        if(discordRoom!=null)_=SendPartyCommand("stop",discordRoom.Secret,0);
        ++partyOperation;sdkResult=null;partyRequest=false;nextPeople=0;
        discordRoom=null;linkedActivity=false;pendingDiscordJoin=null;discordFeedback="";
        pickedDiscord=0;discordPage=0;discordPeers=[];discordPrefs=new();sizePending=false;
    }
    void StopLinked(){
        ++partyOperation;sdkResult=null;partyRequest=false;
        if(discordRoom!=null)_=SendPartyCommand("stop",discordRoom.Secret,0);
        discordRoom=null;linkedActivity=false;sizePending=false;socialClient?.ClearActivity();nextPresence=0;
        discordFeedback="Linked sharing stopped.";UpdateDiscordPreview();RefreshDiscordFriends();
    }
    void PumpDiscordFriends(long now,DiscordSocial connection){
        if(sdkResult!=null&&(connection.Outcome!=0||now>=operationDeadline)){
            var cb=sdkResult;sdkResult=null;cb(connection.Outcome==1);nextPeople=0;RefreshDiscordFriends();
        }
        if(discordRoom!=null&&now>=discordRoom.Until){StopLinked();DiscordFeedback("Discord hosting ended.");}
        if(now<nextPeople)return;
        nextPeople=now+4000;
        if(!Guest&&connection.Pending is {} key&&key!=pendingDiscordJoin){
            pendingDiscordJoin=key;DiscordFeedback("Join invitation in Friends → Discord.");
        }
        RefreshLinkedActivity(now,connection);
        var list=connection.People(discordPrefs,now);
        if(Guest)list=list.Select(p=>p with {Invite=0}).ToArray();
        if(!list.SequenceEqual(discordPeers)){
            bool alert=list.Any(p=>p.Invite!=0&&!discordPeers.Any(q=>q.Id==p.Id&&q.Invite==p.Invite));
            discordPeers=list;
            if(alert)DiscordFeedback("New Discord invitation in Friends.");
            else RefreshDiscordFriends();
        }
    }
    async Task<JsonNode?> SendPartyCommand(string command,string? secret,ulong target){
        if(Guest||preview||api==null||worldLifetime==null||socialClient==null||api.BaseUri.Scheme!="https"||
            socialOwner!=api.UserId||socialSession!=api.SessionId)return null;
        var ct=worldLifetime.Token;
        int generation=socialClient.Generation;
        var body=new JsonObject{["expectedUserId"]=socialOwner,["subject"]=socialClient.Subject.ToString(),
            ["secret"]=secret,["target"]=target.ToString(),["action"]=command};
        try{
            var result=await api.PostAsync(DiscordRoute+"/party",body,ct);
            if(!ct.IsCancellationRequested&&socialClient?.Generation==generation&&api.UserId==socialOwner&&api.SessionId==socialSession)return result;
        }catch(Exception){ /* Never surface request bodies or Discord credentials. */ }
        return null;
    }
    async Task PartyCommand(string command,string? code,ulong id,Action<JsonNode?> done){
        if(DiscordWorking||!DiscordReady)return;
        int seq=++partyOperation;partyRequest=true;discordFeedback="Checking party…";RefreshDiscordFriends();
        var reply=await SendPartyCommand(command,code,id);
        if(seq!=partyOperation)return;
        partyRequest=false;done(reply);RefreshDiscordFriends();
    }
    void WaitDiscord(Action<bool> done){
        sdkResult=done;operationDeadline=Environment.TickCount64+15000;
        discordFeedback="Waiting for Discord…";RefreshDiscordFriends();
    }
    void ShareLinked(bool host,Action? after=null,bool welcome=false){
        if(DiscordWorking||!DiscordReady||socialClient==null)return;
        void Publish(DiscordRoom? room){
            if(!DiscordReady||socialClient==null)return;
            if(!linkedActivity)linkedStarted=(ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            presence?.Dispose();presence=null;linkedActivity=true;discordRoom=room;
            sizeMisses=0;nextPartySize=Environment.TickCount64+20000;
            linkedLine=room==null?CurrentLinkedLine():HostingLine;
            socialClient.Publish(room,linkedStarted,linkedLine);UpdateDiscordPreview();
            WaitDiscord(ok=>{
                if(!ok){StopLinked();DiscordFeedback("Discord could not publish your activity.");return;}
                discordFeedback=welcome?"Hosting for 30 minutes.":host?"Hosting for five minutes.":"Sharing on your linked Discord account.";
                after?.Invoke();
            });
        }
        if(!host){Publish(null);return;}
        long start=Environment.TickCount64;
        _=PartyCommand(welcome?"welcome":"host",null,0,reply=>{
            if(DiscordRoom.Parse(reply,start) is not {} room){DiscordFeedback(welcome?"Check Server 797 and party space. You can still copy the link.":"Cannot host. Check Server 793, leadership and space.");return;}
            RequestPartySync();Publish(room);
        });
    }
    void CopyDiscordDownload(){
        if(preview){DiscordFeedback("Preview · "+DiscordNative.DownloadUrl);return;}
        try{
            System.Windows.Clipboard.SetText(DiscordNative.DownloadUrl);
            DiscordFeedback("Download link copied. Paste it in Discord.");
        }catch(System.Runtime.InteropServices.ExternalException){DiscordFeedback(DiscordNative.DownloadUrl);}
    }
    void DiscordAction(ulong id,int kind){
        if(DiscordWorking||!DiscordReady||socialClient==null)return;
        if(Guest && kind is not (6 or 7 or 8 or 9))return;
        if(kind==6&&voice?.Room.People.Any(p=>p.Discord==id)==true){
            voice.StopForBlock();
            _=LeaveVoice("Voice stopped for privacy.");
        }
        if(discordPrefs.Ignores(id)&&kind is 1 or 2 or 3 or 4 or 11 or 12)return;
        if(kind is 4 or 5 or 12)discordPrefs.Dismissed=id;
        if(kind==12){
            if(discordPrefs.Ignores(id))return;
            _=PartyCommand("recover",null,id,reply=>{
                if(reply.Bool("ok")){RequestPartySync();DiscordFeedback("Joined the party.");}
                else DiscordFeedback("No available invite. Ask for a new one.");
            });
            return;
        }
        if(kind==10){
            bool muted=discordPrefs.Ignores(id);
            _=PartyCommand(muted?"listen":"ignore",null,id,reply=>{
                if(!reply.Bool("ok")){DiscordFeedback("Couldn’t save Ignore. Check Server 799 and retry.");return;}
                discordPrefs.ReadKeys(reply);
                if(!muted){socialClient?.Act(5,id);discordPrefs.Dismissed=id;}
                nextPeople=0;DiscordFeedback(muted?"Discord activity and invites restored.":"Activity and invites hidden in IRLMMO.");
            });return;
        }
        void Send(){
            if(socialClient==null||!DiscordReady)return;
            socialClient.Act(kind,id);
            WaitDiscord(ok=>{
                if(ok&&kind is 3 or 4)socialClient?.Act(5,id);
                if(ok&&kind==4){
                    if(socialClient?.AcceptedKey is {} key){socialClient.AcceptedKey=null;JoinDiscord(true,key);}
                    else DiscordFeedback("Invite expired. Try Recover party invite.");
                    return;
                }
                if(ok&&kind is 6 or 14)socialClient?.Act(5,id);
                if(discordRoom!=null&&(ok&&kind is 6 or 14||!ok&&kind is 1 or 3 or 11))_=SendPartyCommand("deny",discordRoom.Secret,id);
                DiscordFeedback(!ok?"Discord could not complete that action.":kind switch{
                    13=>"Friend request cancelled.",14=>"Removed from Discord friends.",
                    11=>"Invite sent. Copy the link if Discord omits it.",
                    1 or 3=>"Invitation sent.",2=>"Join request sent.",4=>"Check the party invitation.",
                    5=>"Invitation dismissed.",6=>"Blocked on Discord.",7=>"Unblocked on Discord.",_=>"Friend request updated."});
            });
        }
        if(kind is not (1 or 3 or 11)){Send();return;}
        if(discordRoom==null){
            ShareLinked(true,()=>{if(discordPeers.Any(p=>p.Id==id&&p.Kind==1))DiscordAction(id,kind);},kind==11);
            return;
        }
        _=PartyCommand("allow",discordRoom.Secret,id,reply=>{
            if(reply.Bool("ok"))Send();else DiscordFeedback("Party unavailable. Check leadership and space.");
        });
    }
    void JoinDiscord(bool accept,string? accepted=null){
        if((accepted??pendingDiscordJoin) is not {} key||socialClient==null||DiscordWorking||!DiscordReady)return;
        socialClient.Consumed=key;
        if(socialClient.Pending==key)socialClient.Pending=null;
        if(pendingDiscordJoin==key)pendingDiscordJoin=null;
        if(!accept){DiscordFeedback("Join cancelled.");return;}
        _=PartyCommand("join",key,0,reply=>{
            if(reply.Bool("ok")){RequestPartySync();DiscordFeedback("Joined the party.");}
            else DiscordFeedback("Party unavailable or invitation expired.");
        });
    }
    void ConfirmDiscord(string label,string question,Action confirm){
        socialScene="Confirm action";var ui=SocialUi(socialScene,label,"Please confirm");
        ui.Values["social.warning"]=question;ui.Values["social.confirm"]=label;
        ui.Actions["social.confirm"]=()=>{ShowDiscordFriends();confirm();};
        ui.Values["social.back"]="Cancel";ui.Actions["social.back"]=ShowDiscordFriends;
        ShowSharedPanel("Social",ui);
    }
    internal static string? DiscordUsername(string raw){
        var name=raw.Trim();
        if(name.StartsWith('@'))name=name[1..];
        name=name.ToLowerInvariant();
        return name.Length is >=2 and <=32 && !name.Contains("..") &&
            name.All(ch=>char.IsAsciiLetterOrDigit(ch)||ch is '_' or '.')?name:null;
    }
    void ShowDiscordFriends(){
        if(!panels.ContainsKey("Social"))return;
        socialScene="Discord friends";
        var peer=DiscordReady?discordPeers.FirstOrDefault(p=>p.Id==pickedDiscord):null;
        var ui=SocialUi(socialScene,peer==null?"Discord friends":SafeName(peer.Name),
            peer!=null?"@"+peer.Handle+" · "+peer.Label:Guest?"Discord guest":DiscordReady?$"Linked account · {discordPeers.Count(p=>p.Kind==1)} friends":"Account and invitations");
        ui.Values["social.back"]=peer==null?"Back to friends":"All Discord friends";
        ui.Actions["social.back"]=()=>{if(peer==null)RenderSocial("Friends");else{pickedDiscord=0;ShowDiscordFriends();}};
        string note=DiscordWorking?discordFeedback:peer!=null?peer.Invite switch{
            5=>"Wants to join your party.",1 or 12=>"Invited you to a party.",
            _ when !Guest&&peer.Kind==1&&!peer.Muted=>"Download link for new players · Invites expire",_=>peer.Muted?"Activity and party invites hidden in IRLMMO.":"Discord account actions"}:
            pendingDiscordJoin!=null?"A Discord invitation is ready. Join with this character?":
            discordRoom!=null?$"Hosting · {discordRoom.Count}/{discordRoom.Max} players · Invite only":linkedActivity?"Sharing on your linked Discord account.":
            "Choose a friend to invite, request a spot or manage invitations.";
        var rows=new List<JsonNode>{catalog.Node(SocialDoc,"discordNoteBody")!};
        void Row(string text,Action run){
            int index=rows.Count-1;
            var template="discordOption"+Math.Min(3,index);
            string suffix=".runtime."+index;
            rows.Add(RepeatNode(SocialDoc,template,suffix,ui,()=>{if(!DiscordWorking)run();}));
            ui.Values[template+suffix]=text;
        }
        const string host="Create a party if needed and share it on your linked Discord account for five minutes? Only people you invite or approve can join.";
        bool options=!DiscordReady||Guest&&peer==null;
        if(options){
            note=AccountCaption();
            if(SocialCaption()!="" && socialConnection is not (DiscordSocial.State.Busy or DiscordSocial.State.Opening))
                Row(SocialCaption(),SocialAction);
            if(LinkCaption()!="")Row(LinkCaption(),AccountAction);
            if(!discordBusy && !discord.Bool("linked") && discordReview==0){
                if(Guest){
                    if(!DiscordReady&&socialConnection!=DiscordSocial.State.Busy)
                        Row("Retry guest connection",()=>{ClearDiscordIssue();_=RestoreSocial();});
                    Row("Stop guest access",GuestAction);
                }else if(discord.Bool("guestAvailable"))Row("Use Discord as guest",GuestAction);
            }
        }
        if(DiscordReady && peer!=null){
            ulong id=peer.Id;
            void Act(int cmd){if(discordPeers.Any(p=>p.Id==id&&p.Kind==peer.Kind))DiscordAction(id,cmd);}
            void Offer(int cmd){if(discordRoom!=null)Act(cmd);else ConfirmDiscord(cmd==1?"Host & invite":"Host & approve",host,()=>Act(cmd));}
            if(peer.Kind==1&&!Guest&&!peer.Muted){
                if(peer.Invite==12)Row("Join party",()=>Act(12));
                if(peer.Invite==1)Row("Join party",()=>Act(4));
                if(peer.Invite==5)Row("Approve join request",()=>Offer(3));
                if(peer.Invite!=0)Row("Dismiss invitation",()=>Act(5));
                if(peer.Invite==0){
                    Row("Invite to party",()=>Offer(1));
                    if(discordRoom==null)Row("Invite new player",()=>ConfirmDiscord("Host & send link","Host for 30 minutes and invite this friend? Discord may include the download link. Stay online while they install. Only approved players can join.",()=>Act(11)));
                    Row("Copy download link",CopyDiscordDownload);
                    if(peer.Playing)Row("Ask to Join",()=>Act(2));
                    Row("Recover party invite",()=>ConfirmDiscord("Join party","Join this friend’s party with your current character? You need an active invitation sent to your linked Discord account.",()=>Act(12)));
                }
            }
            if(!Guest&&peer.Kind==1){
                Row(peer.Muted?"Unignore in IRLMMO":"Ignore in IRLMMO",()=>Act(10));
                Row("Remove Discord friend",()=>ConfirmDiscord("Remove friend","Remove @"+peer.Handle+" from your Discord friends, including in this game? Your IRLMMO friends list stays unchanged.",()=>Act(14)));
            }
            if(!Guest&&peer.Kind==4)Row("Cancel friend request",()=>Act(13));
            if(peer.Kind==3){Row("Accept friend request",()=>Act(8));Row("Decline friend request",()=>Act(9));}
            if(peer.Kind==2)Row("Unblock on Discord",()=>ConfirmDiscord("Unblock","Unblock @"+peer.Handle+" on Discord?",()=>Act(7)));
            else Row("Block on Discord",()=>ConfirmDiscord("Block","Block @"+peer.Handle+" on Discord? This affects your Discord account."+(voice?.Room.People.Any(p=>p.Discord==id)==true?" You’ll leave this call.":""),()=>Act(6)));
        }else if(DiscordReady && (!Guest || !discordBusy && discordReview==0)){
            if(!Guest&&pendingDiscordJoin!=null){Row("Join party",()=>JoinDiscord(true));Row("Decline",()=>JoinDiscord(false));}
            if(!Guest)Row("Find or add a friend",()=>RenderFindPlayer(discordSearch:true));
            if(!Guest&&linkedActivity)Row("Stop linked sharing",StopLinked);
            else if(!Guest)Row("Share linked activity",()=>ConfirmDiscord("Share","Show your current game activity and elapsed time on Discord this session? No names or GPS. Local sharing will pause.",()=>ShareLinked(false)));
            if(!Guest&&discordRoom==null)Row("Host a party on Discord",()=>ConfirmDiscord("Host party",host,()=>ShareLinked(true)));
            if(discordPeers.Length==0)Row("Refresh friends",()=>{nextPeople=0;DiscordFeedback("Refreshing Discord friends.");});
            discordPage=Math.Clamp(discordPage,0,Math.Max(0,(discordPeers.Length-1)/20));
            if(discordPage>0)Row("Previous page",()=>{discordPage--;ShowDiscordFriends();});
            foreach(var person in discordPeers.Skip(discordPage*20).Take(20)){
                string state=person.Summary;
                Row(SafeName(person.Name[..Math.Min(20,person.Name.Length)])+"  ·  "+state,()=>{pickedDiscord=person.Id;ShowDiscordFriends();});
            }
            if(discordPeers.Length>(discordPage+1)*20)Row("Next page",()=>{discordPage++;ShowDiscordFriends();});
        }
        ui.Values["social.discordNote"]=note;
        ui.Values["social.status"]=DiscordReady&&discordPeers.Length==0&&!DiscordWorking&&discordFeedback==""?"No Discord friends or requests yet.":discordFeedback;
        ui.Collections["discordList"]=()=>rows;
        ShowSharedPanel("Social",ui);
    }
}
