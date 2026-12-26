using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static JsonNode ExampleTrade()=>JsonNode.Parse("""
        {"tradeSessionId":"swap","revision":12,"status":"open","counterpartDisplayName":"Morgan",
         "yourOffer":{"gold":50},"counterpartOffer":{"gold":10,"items":[{"itemName":"Copper Ore","quantity":2}]}}
        """)!;
    static JsonNode ExampleBag()=>JsonNode.Parse("""
        {"entries":[{"inventoryItemId":"stack","name":"Copper Ore","rowVersion":15,"isTradeable":true,"quantity":8,"eligibleQuantity":3},
         {"inventoryItemId":"herb","name":"Moonleaf","rowVersion":8,"isTradeable":true,"quantity":2}]}
        """)!;
    internal static void CheckExpansionContracts(Action<bool,string> check){
        bool Reject(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
        var idle=VoiceGates.For(true,false,false,false,false);
        var down=VoiceGates.For(true,false,false,true,false);
        var vad=VoiceGates.For(true,false,false,false,true);
        check(idle.Listen&&!idle.Send&&!idle.Ptt&&idle.Matches(false,true,false,true,2,false),"PTT release keeps playback");
        check(down.Ptt&&down.Matches(false,false,false,false,2,true)&&!down.Matches(true,true,false,false,2,true)
            &&!down.Matches(false,false,false,false,2,false),"Discord overrides and dropped PTT must trigger repair");
        check(vad.Send&&!vad.Ptt&&vad.Mode==1&&!vad.Matches(false,false,false,false,2,false),"Voice activation mode");
        foreach(bool automatic in new[]{false,true}){
            var closed=VoiceGates.For(false,false,false,true,automatic);
            var deaf=VoiceGates.For(true,true,false,true,automatic);
            var muted=VoiceGates.For(true,false,true,true,automatic);
            check(!closed.Listen&&!closed.Send&&!deaf.Listen&&!deaf.Send&&muted.Listen&&!muted.Send,"Voice privacy and mic gates");
        }
        var from=new GeoPoint(48,-123);var to=from.Offset(25,0);
        check(Math.Abs(from.Distance(PartyTravel.Limit(from,to,2))-2)<.01,"party camera prediction stays within two metres");
        var people=new NearbyPlayers("me");
        void Position(GeoPoint p,long now,int seq,double speed)=>people.Accept("PlayerAppeared",new JsonObject{["player"]=new JsonObject{
            ["characterId"]="peer",["latitude"]=p.Latitude,["longitude"]=p.Longitude,["sequence"]=seq,["movementState"]="walking",["speedMetersPerSecond"]=speed}},from,now);
        Position(from,100,1,0);Position(from.Offset(2,0),1100,2,2);
        var walker=people.Actors(from,1600).Single();
        check(walker.Moving&&!walker.Running&&Math.Abs(from.Distance(walker.Point)-1)<.02&&people.Actors(from,2300).Single().Moving&&!people.Actors(from,2700).Single().Moving,"remote walk interpolation and transition back to idle");
        var draft=new TradeDraft();var offer=ExampleTrade();var stack=ExampleBag().Rows("entries").First();
        check(draft.Apply(offer)&&draft.CanConfirm&&Reject(()=>draft.Set(stack,4)),"trade respects eligible quantity");
        draft.Set(stack,2);draft.Gold="8";
        check(Reject(()=>draft.Command("confirm",12))&&draft.Command("offer",12).Body!=null,"trade update required before confirmation");
        var next=offer.DeepClone();next["revision"]=13;
        check(draft.Apply(next)&&draft.Dirty&&draft.Lines["stack"].expectedItemRowVersion==15&&Reject(()=>draft.Command("offer",12))&&!draft.Apply(offer),"trade preserves draft and rejects stale revisions");
        next["status"]="completed";next["receipt"]=new JsonObject();
        check(draft.Apply(next)&&draft.Completed&&!draft.Open&&Reject(()=>draft.Command("confirm",13)),"trade receipts cannot be reconfirmed");
        var events=JsonNode.Parse("""{"events":[{"eventDefinitionId":"world_event.minor.slime_bloom.v1","status":"active","creatures":[{"creatureSpawnId":"slime"}]},{"eventDefinitionId":"world_event.minor.bone_rising.v1","status":"resolution_grace","creatures":[{"creatureSpawnId":"bone"}]}]}""")!;
        check(EventActivity(events,"slime")=="SLIME_BLOOM"&&EventActivity(events,"bone")=="BONE_RISING"&&EventActivity(events,"unknown")=="WORLD_EVENT","Discord world event presence follows the matching spawn");
        check(!DiscordPresence.Due(4999,5000,0,120000,false)
            && !DiscordPresence.Due(15000,5000,16000,120000,false)
            && !DiscordPresence.Due(119999,5000,0,120000,true)
            && DiscordPresence.Due(120000,5000,0,120000,true)
            && DiscordPresence.Due(5000,5000,0,120000,false)
            && !DiscordPresence.Due(30000,90000,0,120000,false),"Discord coalescing, in-flight guard, retry delay and idle renewal");
        check(DiscordPresence.Failure(9,0).Contains("desktop app")&&DiscordPresence.Failure(6,42).Contains("6/42"),"Discord RPC diagnostics exclude raw SDK payloads");
        var auth=new DiscordAuthorization(true);
        var socialAuth=new DiscordAuthorization(false);
        check(auth.CheckArguments()&&socialAuth.CheckArguments(),"Discord SDK client, social and voice scopes, state and S256 arguments");
        check(auth.CheckReturn()&&socialAuth.CheckReturn(),"Discord callback state, PKCE and single use");
        check(DiscordAuthorization.DesktopRedirect(DiscordAuthorization.Redirect)&&
            !new[]{"https://127.0.0.1/callback","http://localhost/callback","http://127.0.0.1:0/callback",
                "http://127.0.0.1:65536/callback","http://127.0.0.1:80@other/callback","http://127.0.0.1/callback?code=fake",
                "http://127.0.0.1:42/other","discord-1578606018185924701:/authorize/callback"}.Any(DiscordAuthorization.DesktopRedirect),
            "Discord desktop only accepts exact IPv4 loopback callbacks");
        var room=JsonNode.Parse("""
            {"state":"connected","applicationId":"1578606018185924701","callId":"test","characterId":"me","partyId":"group","lobbyId":"1","discordId":"2",
             "accessToken":"fixture","members":[{"characterId":"me","discordId":"2","muted":false},{"characterId":"other","discordId":"3","muted":true}]}
            """)!;
        var target=new VoiceTarget("user","session","me","group","test");
        check(new VoiceRoom(room,target,true).People.Last().Muted&&Reject(()=>new VoiceRoom(room,target,false))&&Reject(()=>new VoiceRoom(room,target with{GroupId="other"},true)),"Discord room, scope and mute validation");
        var hall=target with{ZoneRevision=3};
        var visit=hall.Body();visit["lobbyId"]="1";visit["state"]="connected";visit["applicationId"]=DiscordNative.AppId.ToString();visit["discordId"]="2";visit["members"]=room["members"]!.DeepClone();
        check(hall.Endpoint=="/hall-voice"&&visit.At("partyId")==null&&new VoiceRoom(visit,hall,false).People.Count==2&&Reject(()=>new VoiceRoom(visit,hall with{ZoneRevision=4},false))&&Reject(()=>new VoiceRoom(visit,target,false)),"Tavern voice only accepts the current visit and zone");
        var mix=new VoiceMix();
        var member=new VoiceMember(3,"other",false);
        mix.Cycle(member);
        check(mix.Apply(member,50)==25&&mix.Apply(member,0)==0&&mix.Apply(member,125)==50&&mix.Apply(member with{Muted=true},100)==0,"Personal volume respects master, distance and game mutes");
        mix.Cycle(member);
        check(mix.Level(member)==0&&mix.Level(member with{Discord=4})==100&&mix.Level(member with{Character="replacement"})==100,"Voice levels belong to both identities");
        mix.Retain([]);
        check(mix.Level(member)==100,"A departed speaker loses the previous volume setting");
        room["members"]![1]!["discordId"]="2";
        check(Reject(()=>new VoiceRoom(room,target,true)),"Discord rejects ambiguous speaker identity");
        check(DiscordPresence.Lines.Count==19&&DiscordPresence.Lines.Values.All(a=>a.Length>0&&a.All(s=>System.Text.Encoding.UTF8.GetByteCount(s)<=128))&&DiscordPresence.PartyText(0)=="","Android Discord scenes and anonymous party size");
    }
    void CheckExpansionScreens(Action<string> capture,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        var savedParty=partyState;partyState=null;
        map!.RefreshActorPositions(Environment.TickCount64);
        var other=map.FindActor("player","preview-visitor")??throw new InvalidOperationException("Missing nearby player.");
        map.SelectActor(other);
        bool Offers(WorldActor target)=>RemoteActions(target).Any(a=>a.Id=="party_invite"&&a.Enabled);
        var unknown=other with{PartyInvite=null};
        if(!Offers(unknown)||Offers(other with{PartyInvite=false}))throw new InvalidOperationException("Missing and denied presence permissions must differ.");
        remotePolicy=(other.Id,other.AppearanceVersion,other.EquipmentVersion,InspectionFallback(new ApiException(System.Net.HttpStatusCode.Forbidden,"","")));
        if(Offers(unknown))throw new InvalidOperationException("Forbidden inspection offered an invitation.");
        remotePolicy=(other.Id,other.AppearanceVersion,other.EquipmentVersion,JsonNode.Parse("""{"canInviteToParty":false}"""));
        if(Offers(other with{PartyInvite=true}))throw new InvalidOperationException("Explicit inspection denial ignored.");
        remotePolicy=(other.Id,other.AppearanceVersion,other.EquipmentVersion,InspectionFallback(new ApiException(System.Net.HttpStatusCode.InternalServerError,"","")));
        if(!Offers(other)||RemoteActions(other).Any(a=>a.Id=="trade"))throw new InvalidOperationException("Inspection 500 must leave party invites available without granting trade.");
        foreach(var state in new[]{
            """{"party":{"canInvite":false}}""",
            """{"party":{"canInvite":true,"maximumMembers":1,"members":[{"characterId":"leader"}]}}""",
            """{"party":{"canInvite":true,"members":[{"characterId":"PREVIEW-VISITOR"}]}}""",
            """{"outgoingInvites":[{"recipientCharacterId":"preview-visitor"}]}"""
        }){
            partyState=JsonNode.Parse(state);
            if(Offers(other))throw new InvalidOperationException("Invalid party invite for "+state);
        }
        partyState=JsonNode.Parse("""{"party":{"canInvite":true,"maximumMembers":1,"members":[{"memberKind":"party_assistant"}]}}""");
        if(!Offers(other))throw new InvalidOperationException("Assistant incorrectly used a human slot.");
        partyState=null;
        var savedSocial=socialState;
        socialState=JsonNode.Parse("""{"blocks":[{"characterId":"preview-visitor"}]}""");
        if(Offers(other))throw new InvalidOperationException("Blocked player offered an invite.");
        socialState=savedSocial;
        var failedActions=RemoteActions(other).ToList();
        if(failedActions[1].Id!="party_invite"||failedActions[1].Label!="Invite to Party")throw new InvalidOperationException("Invite needs a direct wedge beside Inspect.");
        capture("player-radial-inspection-500");
        var center=map.RadialScreenCenter(other);
        var actions=failedActions;
        socialStatus="";Click("party_invite");
        if(!socialStatus.StartsWith("Local preview")||panels.ContainsKey("Social"))throw new InvalidOperationException("HTTP 500 radial invite must send directly.");
        map.SelectActor(other);
        remotePolicy=(other.Id,other.AppearanceVersion,other.EquipmentVersion,JsonNode.Parse("""{"canInviteToParty":true,"canTradeNow":true}"""));
        actions=RemoteActions(other).ToList();
        capture("player-radial");
        center=map.RadialScreenCenter(other);
        void Click(string action){
            int index=actions.FindIndex(a=>a.Id==action&&a.Enabled);
            double radians=-Math.PI/2+2*Math.PI*index/actions.Count;
            var p=center+new Vector(100*Math.Cos(radians),100*Math.Sin(radians));
            if(index<0||!map.PressAt(p))throw new InvalidOperationException("Missing "+action);
            map.ReleaseAt(p);
        }
        socialStatus="";Click("party_invite");
        if(!socialStatus.StartsWith("Local preview"))throw new InvalidOperationException("Radial party invite did not reach the social action.");
        partyState=savedParty;remotePolicy=null;socialStatus="";
        if(!actions.Any(a=>a.Id=="trade"&&a.Enabled))throw new InvalidOperationException("Trade missing from player radial.");
        OpenSocial("Party voice");capture("voice");ClosePanel("Social");
        void DiscordButton(string caption){
            panelHosts["Social"].UpdateLayout();
            var buttons=descendants(panelHosts["Social"]).OfType<System.Windows.Controls.Button>().ToArray();
            static string? Caption(System.Windows.Controls.Button b)=>b.Content is System.Windows.Controls.TextBlock text?text.Text:b.Content as string;
            var button=buttons.SingleOrDefault(b=>Caption(b)==caption)??throw new InvalidOperationException("Discord action missing "+caption+" among "+string.Join(", ",buttons.Select(Caption)));
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        var demoVoice=new VoiceTarget("user","session","me","group","test");
        var demoRoom=JsonNode.Parse("""
            {"state":"connected","applicationId":"1578606018185924701","callId":"test","characterId":"me","partyId":"group","lobbyId":"1","discordId":"2",
             "accessToken":"fixture","members":[{"characterId":"me","discordId":"2","muted":false},{"characterId":"other","discordId":"3","muted":false},{"characterId":"second","discordId":"4","muted":false}]}
            """)!;
        partyState=JsonNode.Parse("""
            {"party":{"partyId":"group","members":[{"characterId":"me","displayName":"Hero"},{"characterId":"other","displayName":"Mira"},{"characterId":"second","displayName":"Beck"}]}}
            """)!;
        voiceTarget=demoVoice;
        var demoCall=new VoiceRoom(demoRoom,demoVoice,true);
        voice=new DiscordVoice(demoCall,waitingForPeers:true);
        OpenSocial("Party voice");capture("voice-waiting");
        if(voice.Indicator("other")!=Speaker.Hidden||voice.PeerCount!=0||!VoiceCaption().Contains("Waiting for Discord"))
            throw new InvalidOperationException("Unconfirmed participant shown.");
        voice.Dispose();
        voice=new DiscordVoice(demoCall);
        RenderSocial("Party voice");capture("voice-levels");
        if(voice.Indicator("other")!=Speaker.Connected||voice.Indicator("stranger")!=Speaker.Hidden||!VoiceCaption().Contains("with 2 players"))
            throw new InvalidOperationException("Wrong confirmed voice roster.");
        DiscordButton("Mira   ·   100%");DiscordButton("Mira   ·   50%");
        if(voice.Indicator("other")!=Speaker.Hidden||voice.Mix.Level(voice.Room.People[1])!=0||voice.Mix.Level(voice.Room.People[2])!=100)throw new InvalidOperationException("Wrong speaker muted.");
        capture("voice-personal-mute");
        DiscordButton("Mira   ·   Muted");
        voice.Hold(true,false);
        if(voice.Held)throw new InvalidOperationException("Talk opened outside the game.");
        voice.Hold(true,true);
        if(!voice.Held)throw new InvalidOperationException("Talk did not open.");
        DiscordButton("Deafen");
        if(voice.Indicator("me")!=Speaker.Deafened||voice.Indicator("other")!=Speaker.Hidden||voice.Held||!voice.Deaf)throw new InvalidOperationException("Deafen did not close the mic.");
        capture("voice-deaf");
        DiscordButton("Undeafen");DiscordButton("Mute");
        if(voice.Indicator("me")!=Speaker.Muted||!voice.Muted||voice.Held)throw new InvalidOperationException("Mute did not close the mic.");
        DiscordButton("Unmute");voice.Hold(true,true);
        voice.PauseForRoster();RenderSocial("Party voice");capture("voice-checking");
        if(voice.Live||voice.Held)throw new InvalidOperationException("Audio active during verification.");
        voice.StopForBlock();
        if(!voice.PrivacyStop||voice.Live||voice.Held)throw new InvalidOperationException("Voice failed to stop for privacy.");
        _=LeaveVoice("Voice stopped for privacy. A Discord block applies in this call.");
        capture("voice-privacy");ClosePanel("Social");
        voiceStatus="";partyState=savedParty;
        discord=new JsonObject{["enabled"]=true,["social"]=true,["linked"]=false,["guestAvailable"]=true};
        discord["guestAvailable"]=false;
        OpenSocial("Friends");capture("discord-shortcut");
        DiscordButton("Link Discord for invites");
        if(tradePrompt==null)throw new InvalidOperationException("Friends link shortcut missed consent.");
        capture("discord-direct-consent");CloseTradePrompt();
        discord["guestAvailable"]=true;
        OpenSocial("Friends");DiscordButton("Discord friends & invites");capture("discord-account-needed");
        DiscordButton("Link Discord");capture("discord-quick-link");CloseTradePrompt();
        DiscordButton("Use Discord as guest");capture("discord-guest-consent");CloseTradePrompt();
        if(Eligible||Guest||discord.Bool("linked"))throw new InvalidOperationException("Cancelled Discord setup changed account.");
        discord["eligible"]=true;discord["provisional"]=true;discord["hasGuest"]=true;
        socialConnection=DiscordSocial.State.Ready;
        discordPeers=[new(23,3,3,false,0,"erin","Erin"),new(24,1,0,false,0,"reed","Reed")];
        ShowDiscordFriends();capture("discord-guest");
        DiscordButton("Link Discord");capture("discord-merge");CloseTradePrompt();
        DiscordButton("Stop guest access");
        if(!Guest)throw new InvalidOperationException("Preview attempted account change.");
        discord=new JsonObject{["enabled"]=true,["social"]=true,["linked"]=true,["displayName"]="Morgan"};
        socialConnection=DiscordSocial.State.Connect;
        OpenSocial("Friends");DiscordButton("Resume Discord");
        if(tradePrompt==null)throw new InvalidOperationException("Resume shortcut missed consent.");
        CloseTradePrompt();ShowDiscordFriends();capture("discord-resume");
        DiscordButton("Resume Discord");capture("discord-resume-consent");CloseTradePrompt();
        if(Eligible||!discord.Bool("linked"))throw new InvalidOperationException("Resume cancellation changed the link.");
        discord["eligible"]=true;
        socialConnection=DiscordSocial.State.Ready;
        discordPeers=[new(21,1,0,true,5,"mira","Mira"),new(22,1,0,true,1,"beck","Beck"),new(23,3,3,false,0,"erin","Erin"),new(24,2,1,false,0,"reed","Reed"),new(25,1,5,false,0,"fern","Fern")];
        var savedPeers=discordPeers;
        RenderSocial("Friends");capture("discord-combined");
        ShowDiscordFriends();DiscordButton("Find or add a friend");
        System.Windows.Controls.TextBox DiscordQuery()=>descendants(panelHosts["Social"]).OfType<System.Windows.Controls.TextBox>().Single();
        DiscordQuery().Text="mir";capture("discord-find");
        DiscordButton("Add friend");
        DiscordQuery().Text="bad..name";
        var requestButton=descendants(panelHosts["Social"]).OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,"Send Discord friend request"));
        if(requestButton.IsEnabled)throw new InvalidOperationException("Invalid Discord username accepted.");
        DiscordQuery().Text="@Nova.45";
        if(!requestButton.IsEnabled||DiscordUsername("@Nova.45")!="nova.45")throw new InvalidOperationException("Discord request unavailable.");
        capture("discord-add");DiscordButton("Back to Discord");
        pickedDiscord=21;ShowDiscordFriends();DiscordButton("Remove Discord friend");capture("discord-remove");DiscordButton("Cancel");
        if(discordPeers!=savedPeers)throw new InvalidOperationException("Cancelled removal changed friends.");
        var prefs=new DiscordPreferences();
        prefs.Apply(JsonNode.Parse("""{"partyVersion":3,"ignored":["892844d3277d41ad46633d54884673f158bdd8e79ead52369f2ac0d5aabafd07"],"invitation":{"host":"333","seconds":35}}""")!,111,100);
        var muted=prefs.Present(new(222,1,0,true,1,"sol","Sol"),102);
        var suggested=prefs.Present(new(333,1,0,true,0,"lin","Lin"),102);
        if(!muted.Muted||muted.Playing||muted.Invite!=0||muted.Label!="Ignored"||suggested.Invite!=12||
            prefs.Present(suggested with {Invite=0},35100).Invite!=0)
            throw new InvalidOperationException("Discord ignore or return hint expired incorrectly.");
        discordPeers=[muted,suggested,new(444,4,1,false,0,"jules","Jules")];
        pickedDiscord=222;ShowDiscordFriends();capture("discord-ignored");
        pickedDiscord=333;ShowDiscordFriends();capture("discord-return");
        pickedDiscord=444;ShowDiscordFriends();capture("discord-outgoing");
        pickedDiscord=0;discordRoom=new(new string('e',48),new string('c',32),3,5,Environment.TickCount64+20000);
        linkedActivity=true;ShowDiscordFriends();capture("discord-live-size");
        discordRoom=null;linkedActivity=false;discordPeers=savedPeers;
        ShowDiscordFriends();capture("discord-friends");
        DiscordButton("Mira  ·  Wants to join");capture("discord-request");
        DiscordButton("Approve join request");capture("discord-host");DiscordButton("Cancel");
        if(linkedActivity||discordRoom!=null)throw new InvalidOperationException("Cancelled host changed activity.");
        DiscordButton("All Discord friends");DiscordButton("Beck  ·  Party invite");capture("discord-invited");
        DiscordButton("Block on Discord");capture("discord-block");DiscordButton("Cancel");
        pickedDiscord=25;ShowDiscordFriends();capture("discord-download");
        DiscordButton("Invite new player");capture("discord-welcome");DiscordButton("Cancel");
        DiscordButton("Recover party invite");capture("discord-recover");DiscordButton("Cancel");
        DiscordButton("Copy download link");capture("discord-copied");
        if(discordRoom!=null||linkedActivity||partyRequest||!discordFeedback.Contains(DiscordNative.DownloadUrl)||
            DiscordNative.DownloadUrl!="https://irlmmo.nexusworlds.com/"||!DiscordNative.WelcomeText.Contains(DiscordNative.DownloadUrl))
            throw new InvalidOperationException("Download and cancellation must not host or join.");
        discordFeedback="";
        pickedDiscord=23;ShowDiscordFriends();capture("discord-friend-request");
        pickedDiscord=24;ShowDiscordFriends();capture("discord-blocked");
        pickedDiscord=0;pendingDiscordJoin=new string('b',48);ShowDiscordFriends();capture("discord-join");
        var sampleRoom=new JsonObject{["room"]=new string('c',32),["secret"]=new string('a',48),["count"]=2,["max"]=5};
        if(DiscordRoom.Parse(sampleRoom,1)?.Until!=295001||discordPeers.Last().Label!="Offline")
            throw new InvalidOperationException("Invite lifetime or invisible state.");
        sampleRoom["lifetime"]=1800;
        if(DiscordRoom.Parse(sampleRoom,1)?.Until!=1795001)throw new InvalidOperationException("New player invite lifetime");
        sampleRoom["lifetime"]=1801;
        if(DiscordRoom.Parse(sampleRoom,1)!=null)throw new InvalidOperationException("Unsupported host duration");
        sampleRoom["lifetime"]=300;
        sampleRoom["count"]=5;
        if(DiscordRoom.Parse(sampleRoom,1)!=null)throw new InvalidOperationException("Accepted full party.");
        ResetDiscordFriends();socialConnection=DiscordSocial.State.Connect;ClosePanel("Social");
        discord=new JsonObject{["enabled"]=true,["linked"]=false};
        OpenPanel("Settings");capture("settings");
        var plateSettings=map?.Plates??throw new InvalidOperationException("Missing nameplate preferences.");
        System.Windows.Controls.CheckBox SwitchFor(string caption)=>
            descendants(panelHosts["Settings"]).OfType<System.Windows.Controls.CheckBox>().Single(c=>Equals(c.Content,caption));
        void CheckSwitch(string caption,bool value){
            var toggle=SwitchFor(caption);
            toggle.ApplyTemplate();
            if(toggle.Template.FindName("PlateRow",toggle) is not System.Windows.Controls.Border row ||
               toggle.Template.FindName("SwitchThumb",toggle) is not System.Windows.Shapes.Ellipse thumb ||
               toggle.Template.FindName("SwitchTrack",toggle) is not System.Windows.Controls.Border track ||
               row.Background==null||row.BorderBrush==null||row.CornerRadius.TopLeft<=0||
               row.ActualWidth<250||row.ActualHeight<40||track.ActualWidth<30||
               thumb.HorizontalAlignment!=(value?HorizontalAlignment.Right:HorizontalAlignment.Left)||
               toggle.IsChecked!=value)
                throw new InvalidOperationException(caption+" switch style or state");
        }
        foreach(var caption in new[]{"Show my name","Show my title","Show my guild tag"})CheckSwitch(caption,true);
        var nameSwitch=SwitchFor("Show my name");
        var generalView=descendants(panelHosts["Settings"]).OfType<System.Windows.Controls.ScrollViewer>()
            .Single(view=>view.Content is System.Windows.Controls.StackPanel && view.IsAncestorOf(nameSwitch));
        if(generalView.VerticalScrollBarVisibility!=System.Windows.Controls.ScrollBarVisibility.Hidden || generalView.ScrollableHeight<=0)
            throw new InvalidOperationException("Expected overflowing General settings with hidden scrollbar");
        nameSwitch.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,-120){
            RoutedEvent=System.Windows.Input.Mouse.MouseWheelEvent});
        generalView.UpdateLayout();
        if(generalView.VerticalOffset<=0)throw new InvalidOperationException("Wheel over nameplate did not scroll General");
        generalView.ScrollToEnd();
        generalView.UpdateLayout();
        if(Math.Abs(generalView.VerticalOffset-generalView.ScrollableHeight)>1)
            throw new InvalidOperationException("General settings bottom unreachable");
        generalView.ScrollToTop();
        generalView.UpdateLayout();
        var titleToggle=SwitchFor("Show my title");
        var tagToggle=SwitchFor("Show my guild tag");
        titleToggle.IsEnabled=tagToggle.IsEnabled=false;
        capture("nameplate-sync");
        if(!SwitchFor("Show my name").IsEnabled)throw new InvalidOperationException("Local setting disabled during sync");
        titleToggle.IsEnabled=tagToggle.IsEnabled=true;
        void TogglePlate(string caption,bool value){
            var toggle=SwitchFor(caption);
            if(!toggle.IsEnabled || toggle.IsChecked==value)throw new InvalidOperationException(caption+" state");
            toggle.IsChecked=value;
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            CheckSwitch(caption,value);
        }
        TogglePlate("Show my name",false);
        TogglePlate("Show my title",false);
        if(plateSettings.Visible("") || !plateSettings.Visible("preview-visitor") || plateSettings.ShowTitle ||
            !plateSettings.ShowTag)throw new InvalidOperationException("Nameplate toggle scope");
        TogglePlate("Brighter nights",true);
        TogglePlate("Reduce lamp intensity",true);
        TogglePlate("Disable flicker",true);
        TogglePlate("Lantern only at night",true);
        if(!WorldLight.Enabled("autoLight"))throw new InvalidOperationException("Automatic lantern");
        TogglePlate("Use lantern from bag",false);
        if(!SceneSun.Bright||!SceneSun.Subtle||!SceneSun.Steady||WorldLight.Enabled("carryLight"))throw new InvalidOperationException("Local light controls");
        capture("nameplate-settings");
        TogglePlate("Brighter nights",false);
        TogglePlate("Reduce lamp intensity",false);
        TogglePlate("Disable flicker",false);
        TogglePlate("Use lantern from bag",true);
        TogglePlate("Lantern only at night",false);
        TogglePlate("Show my guild tag",false);
        if(plateSettings.Get("")!=PlateInfo.Empty)throw new InvalidOperationException("Hidden decorations");
        TogglePlate("Show my guild tag",true);
        TogglePlate("Show my title",true);
        TogglePlate("Show my name",true);
        var rows=settingsDiscord??throw new InvalidOperationException("Missing inline Discord settings.");
        void Press(string caption){
            var button=descendants(panelHosts["Settings"]).OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,caption));
            if(!button.IsEnabled)throw new InvalidOperationException(caption+" unexpectedly disabled.");
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(tradePrompt==null||panels.ContainsKey("Social"))throw new InvalidOperationException(caption+" did not prompt inline.");
        }
        if(rows.Social.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Social settings shown before linking.");
        Press("Link Discord");capture("discord-link");CloseTradePrompt();
        if(discord.Bool("linked"))throw new InvalidOperationException("Link changed on cancellation.");
        discord["linked"]=true;discord["displayName"]="Morgan";RefreshDiscordViews();
        if(rows.Account.Text!="Linked to Morgan")throw new InvalidOperationException("Missing linked account label.");
        if(rows.Social.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Unsupported server exposes social settings.");
        capture("discord-linked");
        discord["social"]=true;discord["eligible"]=true;RefreshDiscordViews();
        Press("Connect Discord Social");capture("discord-connect");CloseTradePrompt();
        ApiException ReviewError(string value)=>new(System.Net.HttpStatusCode.Forbidden,"discord_review_"+value,"private");
        if(ReviewMask(ReviewError("0"))!=0||ReviewMask(ReviewError("64"))!=0||ReviewMask(ReviewError("1x"))!=0||
            ReviewMask(ReviewError("16"))!=0||ReviewMask(ReviewError("1"))!=1||ReviewText(1).Contains("DM")||
            !ReviewText(4).Contains("read DMs")||ReviewText(4).Contains("send DMs"))
            throw new InvalidOperationException("Discord permission mask or disclosure incorrect.");
        ReportApproval(ReviewError("127"),false);RefreshDiscordViews();
        if(!Equals(rows.Social.Content,ReviewCaption)||!rows.Account.Text.Contains("Review")||browserRetry)
            throw new InvalidOperationException("Missing Discord review.");
        Press(ReviewCaption);capture("discord-review");CloseTradePrompt();
        if(discordReview!=127||discordBusy||!discord.Bool("linked"))throw new InvalidOperationException("Review cancelled incorrectly.");
        discord["linked"]=false;ReportApproval(ReviewError("1"),false);RefreshDiscordViews();
        if(SocialCaption()!=""||LinkCaption()!=ReviewCaption)throw new InvalidOperationException("Unexpected Social action before link.");
        Press(ReviewCaption);capture("discord-review-link");CloseTradePrompt();
        ClearDiscordIssue();discord["linked"]=true;RefreshDiscordViews();
        using(var testAttempt=new CancellationTokenSource()){
            authorization=testAttempt;discordBusy=true;discordStatus=DiscordAuthorization.Waiting;RefreshDiscordViews();
            if(!Equals(rows.Link.Content,"Cancel linking")||rows.Social.Visibility!=Visibility.Collapsed)
                throw new InvalidOperationException("Discord cancel or wait state missing.");
            capture("discord-waiting");
            rows.Link.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(!testAttempt.IsCancellationRequested)throw new InvalidOperationException("Discord cancel did not stop the attempt.");
            authorization=null;
        }
        discordStatus=DiscordAuthorization.Checking;RefreshDiscordViews();
        if(rows.Link.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Authorization can be repeated while saving.");
        capture("discord-checking");
        discordBusy=false;discordStatus=DiscordAuthorization.Expired;RefreshDiscordViews();
        capture("discord-expired");Press("Connect Discord Social");CloseTradePrompt();discordStatus="";
        DiscordIssue(DiscordFailure(new ApiException(System.Net.HttpStatusCode.Conflict,"private","private"),"Approval"),true);
        discordStatus="Checking Discord account…";RefreshDiscordViews();
        discordStatus="";RefreshDiscordViews();
        if(!rows.Account.Text.Contains("409")||rows.Account.Text.Contains("private")||!Equals(rows.Social.Content,"Retry in browser"))
            throw new InvalidOperationException("Account refresh lost or exposed the Discord failure.");
        capture("discord-approval-error");Press("Retry in browser");capture("discord-browser-prompt");CloseTradePrompt();
        if(!rows.Account.Text.Contains("409"))throw new InvalidOperationException("Dismissed retry lost the error.");
        ClearDiscordIssue();
        socialConnection=DiscordSocial.State.Retry;ReportDiscordState(socialConnection);RefreshDiscordViews();
        if(!Equals(rows.Social.Content,"Retry Discord connection")||!rows.Account.Text.Contains("SDK"))
            throw new InvalidOperationException("Missing SDK retry information.");
        capture("discord-sdk-retry");
        ClearDiscordIssue();awaitingDiscordReady=true;
        socialConnection=DiscordSocial.State.Busy;RefreshDiscordViews();
        capture("discord-verifying");
        if(rows.Social.IsEnabled)throw new InvalidOperationException("Double social request possible.");
        socialConnection=DiscordSocial.State.Ready;ReportDiscordState(socialConnection);RefreshDiscordViews();
        if(!rows.Account.Text.Contains("Connected")||!rows.Account.Text.Contains("Morgan")||!Equals(rows.Social.Content,"Discord Social Experience")||!rows.Social.IsEnabled)
            throw new InvalidOperationException("Connected settings not accessible.");
        capture("discord-ready");
        socialConnection=DiscordSocial.State.OpenFailed;RefreshDiscordViews();
        if(!Equals(rows.Social.Content,"Retry opening Discord settings"))throw new InvalidOperationException("Missing settings recovery.");
        capture("discord-open-retry");
        socialConnection=DiscordSocial.State.Reauthorize;RefreshDiscordViews();
        Press("Reconnect Discord Social");CloseTradePrompt();
        socialConnection=DiscordSocial.State.Ready;RefreshDiscordViews();
        var tokenFixture=new JsonObject{["enabled"]=true,["eligible"]=true,["social"]=true,["linked"]=true,["subject"]="123",["applicationId"]=DiscordNative.AppId.ToString(),["accessToken"]="mock",["expiresIn"]=300};
        if(!DiscordSocial.Valid(tokenFixture))throw new InvalidOperationException("Valid social session rejected.");
        var provisional=tokenFixture.DeepClone();provisional["provisional"]=true;
        if(DiscordSocial.Valid(provisional))throw new InvalidOperationException("Ambiguous Discord identity.");
        provisional["linked"]=false;
        if(!DiscordSocial.Valid(provisional))throw new InvalidOperationException("Guest session rejected.");
        foreach(var invalid in new[]{"subject","applicationId","accessToken","linked","social","expiresIn","eligible"}){
            var broken=tokenFixture.DeepClone();broken.AsObject().Remove(invalid);
            if(DiscordSocial.Valid(broken))throw new InvalidOperationException("Invalid social session accepted.");
        }
        using(var sent=new DiscordPresence{Status="Sent to Discord\n"+DiscordPresence.Lines["WORLD"][0]}){
            sharing=true;presence=sent;RefreshDiscordViews();
            if(!Equals(rows.Share.Content,"Turn off Rich Presence")||rows.Preview.Text!=sent.Status)
                throw new InvalidOperationException("Sharing preview stale.");
            capture("discord-active");
            OnGameFocusLost();
            if(presence!=sent||rows.Preview.Text!=sent.Status)throw new InvalidOperationException("Deactivation lost the activity.");
            audio.Active(IsActive);presence=null;sharing=false;RefreshDiscordViews();
        }
        Press("Unlink Discord");capture("discord-unlink");CloseTradePrompt();
        Press("Turn on Rich Presence");capture("discord-share");CloseTradePrompt();
        if(sharing||!discord.Bool("linked"))throw new InvalidOperationException("Confirmation changed a preference before consent.");
        discordBusy=true;discordStatus="Checking Discord account…";RefreshDiscordViews();
        if(rows.Link.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Duplicate request allowed.");
        EndSocial();discordBusy=false;discord=null;discordStatus="Discord linking is unavailable on this server.";RefreshDiscordViews();
        if(!Equals(rows.Link.Content,"Check again"))throw new InvalidOperationException("Missing retry action.");
        capture("discord-retry");discordStatus="";
        OpenDiscord();
        if(socialScene!="Discord")throw new InvalidOperationException("Discord account route missing.");
        capture("discord");ClosePanel("Social");ClosePanel("Settings");
        trade.Apply(ExampleTrade());tradeBag=ExampleBag();trade.Set(tradeBag.Rows("entries").First(),2);
        OpenTrade();capture("trade");CloseTrade();
        var resume=TradeNotices().Single();
        if(resume.Dismissible||resume.Primary!="Resume"||resume.Secondary!="Cancel"||resume.Decline==null)
            throw new InvalidOperationException("Trade resume options changed.");
        resume.Accept();
        if(!panels.ContainsKey("Trade")||TradeNotices().Any())throw new InvalidOperationException("Trade did not resume.");
        CloseTrade();ResetTrade();
        map!.SpeakerFor=id=>id==""?Speaker.Open:Speaker.Talking;map.InvalidateVisual();capture("speakers");InitializeDiscord();
    }
}
