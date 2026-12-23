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
        var auth=new DiscordAuthorization(true);
        string callback=DiscordAuthorization.Redirect+"?code=local&state="+auth.State;
        check(auth.Url.Contains("code_challenge_method=S256")&&auth.Accept(callback+"wrong")==null&&auth.Accept(callback+"&code=again")==null&&auth.Accept(callback).Str("codeVerifier").Length==43&&auth.Accept(callback)==null,"Discord callback state, PKCE and single use");
        var room=JsonNode.Parse("""
            {"state":"connected","applicationId":"1578606018185924701","callId":"test","characterId":"me","partyId":"group","lobbyId":"1","discordId":"2",
             "accessToken":"fixture","members":[{"characterId":"me","discordId":"2","muted":false},{"characterId":"other","discordId":"3","muted":true}]}
            """)!;
        var target=new VoiceTarget("user","session","me","group","test");
        check(new VoiceRoom(room,target,true).People.Last().Muted&&Reject(()=>new VoiceRoom(room,target,false))&&Reject(()=>new VoiceRoom(room,target with{GroupId="other"},true)),"Discord room, scope and mute validation");
        var hall=target with{ZoneRevision=3};
        var visit=hall.Body();visit["lobbyId"]="1";visit["state"]="connected";visit["applicationId"]=DiscordNative.AppId.ToString();visit["discordId"]="2";visit["members"]=room["members"]!.DeepClone();
        check(hall.Endpoint=="/hall-voice"&&visit.At("partyId")==null&&new VoiceRoom(visit,hall,false).People.Count==2&&Reject(()=>new VoiceRoom(visit,hall with{ZoneRevision=4},false))&&Reject(()=>new VoiceRoom(visit,target,false)),"Tavern voice only accepts the current visit and zone");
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
        OpenPanel("Settings");capture("settings");
        var link=descendants(panelHosts["Settings"]).OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,"Discord account"));
        link.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(socialScene!="Discord"||!discordFromSettings)throw new InvalidOperationException("Settings did not open Discord.");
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
