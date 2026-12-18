using System.IO;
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
    void InitializeDiscord(){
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
        nextPresence=0;RenderDiscord();
    }
    bool discordFromSettings;
    void OpenDiscordFromSettings(){OpenDiscord();discordFromSettings=true;}
    void OpenDiscord(){
        discordFromSettings=false;
        if(!panels.ContainsKey("Social"))OpenPanel("Social");
        else BringFront(panels["Social"]);
        RenderDiscord();if(!preview&&discord==null)_=DiscordRequest("");
    }
    void RenderDiscord(){
        if(!panels.ContainsKey("Social"))return;
        socialScene="Discord";var ui=SocialUi("Player actions","Discord","Account and activity");
        ui.Values["social.back"]="Back";ui.Actions["social.back"]=()=>{if(discordFromSettings)ClosePanel("Social");else RenderSocial("Safety");};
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
        var linked=discord.Bool("linked");
        TextRow(discordStatus!=""?discordStatus:preview?"Local preview. No Discord connection.":linked?"Linked to "+discord.Str("displayName","Discord"):"Link Discord to use Party voice.");
        if(discordBusy){if(authorization!=null)Choice("Cancel authorization",()=>authorization.Cancel());}
        else if(discord==null||!discord.Bool("enabled"))Choice("Check Discord account",()=>_=DiscordRequest(""));
        else if(linked)Choice("Unlink Discord",()=>TradeQuestion("ui787",()=>_=DiscordRequest("/unlink"),message:"Turn off Rich Presence and unlink your account? Your characters and Discord account will stay intact.",doc:"AccountPrompts.editor.json"));
        else Choice("Link Discord",()=>TradeQuestion("ui667",()=>_=DiscordRequest("/link"),message:"Confirm you're at least 13 and meet Discord's minimum age where you live. Discord will ask you to approve the connection.",doc:"AccountPrompts.editor.json"));
        TextRow("Rich Presence shares your current activity and party size with Discord. It never includes map coordinates, chat or character names.");
        Choice(sharing?"Turn off Rich Presence":"Turn on Rich Presence",()=>SharePresence(!sharing));
        TextRow(presence?.Status??(sharing?"Waiting for activity.":"Activity sharing is off."),true);
        Choice(indoor is null or {Cottage:true}?"Party voice":$"Party and {indoor.Place} voice",()=>RenderSocial("Party voice"));
        ui.Collections["playerActions"]=()=>rows;ShowSharedPanel("Social",ui);
    }
    async Task<JsonObject> AuthorizeDiscord(bool communication,CancellationToken ct){
        if(authorization!=null)throw new InvalidOperationException("Finish the current Discord request first.");
        using var attempt=CancellationTokenSource.CreateLinkedTokenSource(ct);authorization=attempt;
        if(!communication)RenderDiscord();
        try{return await new DiscordAuthorization(communication).Run(attempt.Token);}
        finally{if(authorization==attempt)authorization=null;}
    }
    async Task DiscordRequest(string suffix){
        if(preview||discordBusy||api==null||worldLifetime==null)return;
        var ct=worldLifetime.Token;var user=api.UserId;var session=api.SessionId;
        bool Same()=>!ct.IsCancellationRequested&&api.UserId==user&&api.SessionId==session;
        if(user==""||session==""||api.BaseUri.Scheme!="https"){discordStatus="Sign in again before using Discord.";RenderDiscord();return;}
        discordBusy=true;discordStatus=suffix=="/link"?"Finish authorization in Discord.":"Checking Discord account...";RenderDiscord();
        try{
            if(suffix=="/unlink"){SharePresence(false);await LeaveVoice();}
            var data=suffix=="/link"?await AuthorizeDiscord(false,ct):new JsonObject();
            if(!Same())return;
            data["expectedUserId"]=user;
            var result=suffix==""?await api.GetAsync(DiscordRoute,ct):await api.PostAsync(DiscordRoute+suffix,data,ct);
            if(!Same())return;
            if(result.At("linked") is not JsonValue linked||!linked.TryGetValue<bool>(out _)||!result.Bool("enabled")||result.Str("applicationId")!=DiscordNative.AppId.ToString()){discord=null;discordStatus="Discord linking is unavailable on this server.";}
            else{discord=result;discordStatus="";}
        }catch(OperationCanceledException){if(Same())discordStatus="Discord authorization cancelled or expired.";}
        catch(Exception ex){if(Same())discordStatus=ex is ApiException?"The server could not complete the Discord request.":ex is InvalidOperationException?ex.Message:"Could not open Discord authorization.";}
        finally{if(!ct.IsCancellationRequested){discordBusy=false;if(socialScene=="Discord")RenderDiscord();}}
    }
    string RoomVoiceLabel(IndoorView view){
        var place=view.Hall?"Hall":"Tavern";
        if(voiceTarget?.Proximity!=true)return "Join "+place+" Voice";
        if(voice?.Live!=true)return place+" Voice…";
        if(voice.Deaf)return place+" • Deafened";
        if(voice.Muted)return place+" • Muted";
        return place+" Voice • "+voice.Room.People.Count(p=>p.Character!=MyCharacterId)+" connected";
    }
    void OpenRoomVoice(IndoorView view){
        if(indoor!=view||!view.Ready||changingFloor)return;
        if(voiceTarget!=null){OpenSocial("Party voice");return;}
        TradeQuestion("ui667",()=>{if(indoor==view&&view.Ready&&!changingFloor)_=JoinVoice(true);},
            title:$"Join {view.Place} voice?",message:"Discord carries the audio. Players in this room can see your Discord identity. Voices fade between 3 and 12 metres. Hold V to speak.",doc:"AccountPrompts.editor.json",positive:"Join voice");
    }
    private void RenderVoice(SharedUi ui){
        var party=partyState.At("party");
        var active=voice!=null;
        voiceText=Label(VoiceCaption(),13,cream);voiceText.TextWrapping=TextWrapping.Wrap;ui.Controls["voiceStateBody"]=voiceText;
        ui.Heights["voiceStateBody"]=82;
        void Action(string key,string caption,Action execute,bool show=true){
            if(!show){ui.Hidden.Add(key);return;}
            EnableAction(ui,"social."+key,caption,true,execute);
        }
        Action("joinVoice","Join voice",()=>TradeQuestion("ui667",()=>_=JoinVoice(),title:"Join Party voice?",message:"Discord carries the audio. Party members can see your Discord identity. Push to talk uses V or the microphone button.",doc:"AccountPrompts.editor.json",positive:"Join voice"),!active&&voiceTarget==null&&party!=null);
        Action("muteVoice",voice?.Muted==true?"Unmute":"Mute",()=>SetVoice("mute"),active);
        Action("deafen",voice?.Deaf==true?"Undeafen":"Deafen",()=>SetVoice("deaf"),active);
        Action("leaveVoice",active?"Leave voice":"Cancel",()=>_=LeaveVoice(),voiceTarget!=null);
        if(active&&!automaticVoice){
            var hold=new Button{Content="Hold to talk  •  V"};WireTalk(hold);ui.Controls["social.talk"]=hold;
        }else ui.Hidden.Add("talk");
        var rows=catalog.Node(SocialDoc,"partyVoice")!.Rows("children").ToList();
        if(active){
            rows.Add(RepeatNode(SocialDoc,"nearby0",".mode",ui,()=>{
                if(automaticVoice)SetVoice("mode");
                else TradeQuestion("ui667",()=>SetVoice("mode"),title:"Voice activation",message:"Your microphone will transmit when you speak while the game is active.",doc:"AccountPrompts.editor.json",positive:"Enable");
            }));
            ui.Values["nearby0.mode"]=automaticVoice?"Switch to push to talk":"Enable voice activation";
        }
        ui.Collections["partyVoice"]=()=>rows;
    }
    string VoiceCaption()=>(voiceTarget?.Proximity==true?$"{indoor?.Place} voice - ":"")+(voice switch{
        {Waiting:true}=>"Checking the voice roster. Audio is paused.",
        {Live:false}=>"Connecting to Discord...",
        {Deaf:true}=>"Deafened • Voice is off in both directions.",
        {Muted:true}=>"Microphone muted.",
        {Live:true}=>automaticVoice?"Voice activation • Speak to light up your speaker icon.":"Connected • Hold V to speak.",
        _=>voiceStatus!=""?voiceStatus:indoor is {Cottage:false}?$"Join {indoor.Place} voice to talk to nearby adventurers. Hold V to speak.":partyState.At("party")==null?"Create or join a party to use voice.":"Join Discord voice to speak with your party. Text chat stays available."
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
        voice.Held=action=="hold"&&voice.Live&&IsActive&&!voice.Muted&&!voice.Deaf&&!automaticVoice;
        if(action=="mute")voice.Muted=!voice.Muted;
        if(action=="deaf")voice.Deaf=!voice.Deaf;
        if(action=="mode")voice.Automatic=automaticVoice=!automaticVoice;
        voice.Audio();
        if(action is "mode" or "deaf" or "mute")UpdateVoiceUi();
    }
    async Task JoinVoice(bool nearby=false,bool muted=false,bool deaf=false){
        if(preview){voiceStatus="Local preview. Sign in to join Discord voice.";UpdateVoiceUi();return;}
        if(voiceTarget!=null||worldLifetime==null||api==null||api.UserId==""||api.SessionId==""||api.BaseUri.Scheme!="https")return;
        var ct=worldLifetime.Token;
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
            if(!ct.IsCancellationRequested&&target==voiceTarget)voice?.Refresh(new VoiceRoom(response,target,false));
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
        authorization?.Cancel();authorization=null;
        presence?.Dispose();presence=null;discord=null;discordStatus="";discordBusy=sharing=false;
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
        if(indoor!=null)return indoor.Ready&&indoor.Local.Character==MyCharacterId?(indoor.Hall?(indoor.Local.Zone=="front_yard"?"COURTYARD":"GUILD_HALL"):"HOME"):null;
        if(!preview&&(!presenceHealthy||world?.Connected!=true))return null;
        if(map.Spectral)return "DEATH";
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
        nextDiscordTick=now+40;UpdatePartySpeakers();
        try{
            if(sharing&&IsActive&&now>=nextPresence){
                nextPresence=now+500;
                if(ActivityScene() is {} scene){
                    var party=partyState.At("party");var members=party.Rows("members").Where(p=>p.Str("memberKind")!="party_assistant").ToArray();
                    int count=partyState==null?0:party==null?1:members.Any(p=>p.Str("characterId")==MyCharacterId)?members.Length:0;
                    (presence??=new()).Update(scene,combatSnapshot==null&&indoor==null?count:0);
                }else{presence?.Dispose();presence=null;}
                if(presencePreview!=null)presencePreview.Text=presence?.Status??"Waiting for activity.";
            }
            if(voice!=null||presence!=null)DiscordNative.Discord_RunCallbacks();
            if(voiceTarget is not {} target||voice==null)return;
            var allowed=target.Proximity?voice.Room.People.Select(p=>p.Character).ToHashSet(StringComparer.OrdinalIgnoreCase):partyState.At("party").Rows("members").Where(m=>m.Str("memberKind")!="party_assistant").Select(m=>m.Str("characterId")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int volume=(int)Math.Round(audio.Level(0)*audio.Level(4)/100d);
            if(!IsActive||!target.Owns(api,MyCharacterId,partyState.At("party"),indoor)||!voice.Pump(volume,allowed,target.Proximity?indoor:null)){_=LeaveVoice("Voice disconnected. Join again to reconnect.");return;}
            if(!refreshingVoice&&now>=nextVoiceRead){nextVoiceRead=now+(voice.Waiting?3000:6000);_=RefreshVoice(target,worldLifetime.Token);}
            if(voice==null)return;
            var indicator=voice.Indicator(MyCharacterId);
            string label=!voice.Live?"Connecting...":voice.Deaf?"Deafened":voice.Muted?"Muted":indicator==Speaker.Talking?"Speaking":indicator==Speaker.Open?"Mic open":automaticVoice?"Tap to mute":"Hold V to talk";
            if(voiceOverlay!=null&&label!=lastVoiceText){
                lastVoiceText=label;voiceOverlay.Content=label;
                voiceOverlay.Background=UiCatalog.Brush(null,"",indicator==Speaker.Talking?"#0F6A4C":indicator==Speaker.Open?"#765211":"#32291F");
            }
            if(voiceText!=null)voiceText.Text=VoiceCaption();
        }catch(Exception){
            sharing=false;presence?.Dispose();presence=null;_=LeaveVoice("Discord could not start.");
            ShowInteractionNotice("Discord could not start. Check the Windows SDK installation.");
        }
    }
}
