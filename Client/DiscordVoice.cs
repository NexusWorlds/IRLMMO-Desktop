using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using static IRLMMO.Desktop.DiscordNative;

namespace IRLMMO.Desktop;

internal sealed record VoiceTarget(string User,string Session,string Character,string GroupId,string Call,long ZoneRevision=0,string Zone="interior"){
    internal bool Proximity=>ZoneRevision>0;
    internal string Endpoint=>Proximity?"/hall-voice":"/party-voice";
    internal JsonObject Body(){
        JsonObject body=new(){["expectedUserId"]=User,["characterId"]=Character,["callId"]=Call};
        if(Proximity){
            body["instanceId"]=GroupId;body["zoneKey"]=Zone;body["floorId"]=Zone;body["zoneRevision"]=ZoneRevision;
        }else body["partyId"]=GroupId;
        return body;
    }
    internal bool Owns(GameApi? api,string character,JsonNode? party,IndoorView? room)=>api?.UserId==User&&api.SessionId==Session&&character==Character&&
        (Proximity?room is {Ready:true}&&room.Local.Id==GroupId&&room.Local.Character==Character&&room.Local.Revision==ZoneRevision&&room.Local.Zone==Zone:
        party.Str("partyId")==GroupId&&party.Rows("members").Any(m=>m.Str("characterId")==Character&&m.Str("memberKind")!="party_assistant"));
}
internal sealed record VoiceMember(ulong Discord,string Character,bool Muted);
internal sealed class VoiceMix
{
    readonly Dictionary<(string,ulong),int> levels=new();
    internal int Level(VoiceMember p)=>p.Muted?0:levels.GetValueOrDefault((p.Character,p.Discord),100);
    internal void Cycle(VoiceMember p){
        if(!p.Muted)levels[(p.Character,p.Discord)]=Level(p) switch{100=>50,50=>0,_=>100};
    }
    internal int Apply(VoiceMember p,int gain)=>(Math.Clamp(gain,0,100)*Level(p)+50)/100;
    internal void Retain(List<VoiceMember> members){
        foreach(var key in levels.Keys.Where(k=>!members.Any(p=>p.Character==k.Item1&&p.Discord==k.Item2)).ToArray())levels.Remove(key);
    }
}

internal enum Speaker { Hidden, Connected, Open, Talking, Muted, Deafened }

internal readonly record struct VoiceGates(bool Listen,bool Send,bool Automatic) {
    internal int Mode=>Automatic?1:2;
    internal bool Ptt=>Send&&!Automatic;
    internal static VoiceGates For(bool live,bool deaf,bool muted,bool held,bool automatic){
        bool listen=live&&!deaf;
        return new(listen,listen&&!muted&&(held||automatic),automatic);
    }
    internal bool Matches(bool globalDeaf,bool globalMute,bool deaf,bool mute,int mode,bool ptt)=>
        globalDeaf==!Listen&&globalMute==!Send&&deaf==!Listen&&mute==!Send&&mode==Mode&&(Automatic||ptt==Ptt);
}
internal sealed class VoiceRoom
{
    internal readonly ulong Lobby,Self;
    internal readonly List<VoiceMember> People=[];
    internal VoiceRoom(JsonNode response,VoiceTarget expected,bool joining){
        static void Require(bool ok){if(!ok)throw new InvalidOperationException("Discord party verification failed.");}
        static ulong Id(JsonNode n,string key){
            if(n.At(key) is not JsonValue v||!v.TryGetValue<string>(out var s)||!ulong.TryParse(s,out ulong id)||id==0||id.ToString()!=s)
                throw new InvalidOperationException("Invalid Discord identity.");
            return id;
        }
        Require(response.Str("state")=="connected"&&Id(response,"applicationId")==AppId&&response.Str("callId")==expected.Call&&
            response.Str("characterId")==expected.Character&&(expected.Proximity?
                response.At("partyId")==null&&response.Str("instanceId")==expected.GroupId&&response.Str("zoneKey")==expected.Zone&&response.Str("floorId")==expected.Zone&&
                response.Long("zoneRevision")==expected.ZoneRevision:
                response.Str("partyId")==expected.GroupId&&response.At("instanceId")==null));
        Lobby=Id(response,"lobbyId");Self=Id(response,"discordId");
        Require(response.At("members") is JsonArray a&&a.Count is >=1 and <=64&&a.All(x=>x is JsonObject));
        foreach(var m in response.Rows("members")){
            Require(!string.IsNullOrWhiteSpace(m.Str("characterId"))&&m.At("muted") is JsonValue v&&v.TryGetValue<bool>(out _));
            People.Add(new(Id(m,"discordId"),m.Str("characterId"),m.Bool("muted")));
        }
        Require(People.Count is >=1 and <=64&&People.DistinctBy(m=>m.Discord).Count()==People.Count&&People.DistinctBy(m=>m.Character,StringComparer.OrdinalIgnoreCase).Count()==People.Count&&
            People.Any(m=>m.Discord==Self&&m.Character==expected.Character&&!m.Muted));
        var token=response.Str("accessToken");
        Require(joining?response.At("accessToken") is JsonValue tv&&tv.TryGetValue<string>(out _)&&token.Length is >=1 and <=8192&&token.All(c=>c is >= '!' and <= '~'):response.At("accessToken")==null);
    }
}

// Pump on the UI dispatcher. Only the short-lived level meter runs on the SDK audio thread.
internal sealed class DiscordVoice : IDisposable
{
    private nint client,call;
    private static int nonce;
    private readonly int generation=Interlocked.Increment(ref nonce);
    private static volatile DiscordVoice? active;
    private static readonly Result authorized=Authorized;
    private static readonly Change participant=Participant,speaking=Speaking;
    private static readonly Capture capture=Captured;
    internal VoiceRoom Room {get;private set;}
    private readonly HashSet<ulong> voices=[],silenced=[];
    private bool ready,failed,connected,verified,disposed;
    private long meterUntil,verifyAt;
    private volatile bool meter;
    private int lastVolume=-1;
    private VoiceGates? lastAudio;
    private long recheckAudio;
    private readonly HashSet<ulong> present=[];
    internal int RosterRevision {get;private set;}
    internal bool AudioReady {get;private set;}=true;
    internal bool PendingPeer {get;private set;}
    internal bool InCall(VoiceMember member)=>Live&&!member.Muted&&(member.Discord==Room.Self||present.Contains(member.Discord));
    internal int PeerCount=>Live?present.Count:0;
    internal string RosterLabel(bool nearby)=>PendingPeer?"Waiting for Discord":
        PeerCount==0?(nearby?"No one nearby":"Only you in voice"):$"In voice with {PeerCount} player{(PeerCount==1?"":"s")}";
    void SetPeers(HashSet<ulong> peers,bool pending){
        PendingPeer=pending;
        if(present.SetEquals(peers))return;
        present.Clear();present.UnionWith(peers);
        voices.RemoveWhere(id=>id!=Room.Self&&!present.Contains(id));
        RosterRevision++;
    }
    internal bool Muted,Deaf,Held,Automatic;
    internal readonly VoiceMix Mix=new();
    internal bool PrivacyStop {get;private set;}
    internal void Cycle(VoiceMember p){
        if(!InCall(p)||p.Discord==Room.Self||!Room.People.Contains(p))return;
        Mix.Cycle(p);
        verifyAt=0;
        if(Mix.Level(p)==0){silenced.Add(p.Discord);voices.Remove(p.Discord);}
        else if(call==0)silenced.Remove(p.Discord);
    }
    internal void Hold(bool pressed,bool focused){
        Held=pressed&&Live&&focused&&!Muted&&!Deaf&&!Automatic;
    }
    internal void PauseForRoster(){
        Held=false;verified=false;voices.Clear();Audio();
    }
    internal void StopForBlock(){
        PrivacyStop=true;PauseForRoster();
    }
    // The offline fixture does not start an SDK client or register a callback.
    internal DiscordVoice(VoiceRoom previewRoom,bool waitingForPeers=false){
        Room=previewRoom;connected=verified=true;
        SetPeers(waitingForPeers?[]:Room.People.Where(m=>m.Discord!=Room.Self&&!m.Muted).Select(m=>m.Discord).ToHashSet(),waitingForPeers);
    }
    internal bool Live=>connected&&verified&&!disposed&&!PrivacyStop;
    internal bool Waiting=>connected&&!verified;
    internal readonly long Started=Environment.TickCount64;
    internal long VerifiedAt=Environment.TickCount64;
    internal DiscordVoice(VoiceRoom room,string token){
        Room=room;active=this;
        try{
            Discord_Client_Init(ref client);
            if(client==0)throw new InvalidOperationException();
            Discord_Client_SetApplicationId(ref client,AppId);
            nint bytes=Marshal.StringToCoTaskMemUTF8(token);
            try{Discord_Client_UpdateToken(ref client,1,new DiscordNative.Buffer{Data=bytes,Size=(nuint)token.Length},authorized,0,generation);}
            finally{Marshal.ZeroFreeCoTaskMemUTF8(bytes);}
        }catch{Dispose();throw;}
    }
    static void Authorized(nint result,nint tag){
        bool ok=result!=0&&Discord_ClientResult_Successful(result)!=0;
        if(result!=0)Discord_ClientResult_Drop(result);
        if(active is not {} v||tag!=v.generation)return;
        v.failed=!ok;v.ready=ok;
        if(ok)Discord_Client_Connect(ref v.client);
    }
    static void Participant(ulong id,byte added,nint tag){
        if(active is not {} v||tag!=v.generation)return;
        v.verifyAt=0;
        if(added==0)v.voices.Remove(id);
        else v.PauseForRoster();
    }
    static void Speaking(ulong id,byte talking,nint tag){
        if(active is not {} v||tag!=v.generation)return;
        if(talking==0)v.voices.Remove(id);else v.voices.Add(id);
    }
    static void Captured(nint samples,ulong frames,int rate,ulong channels,nint tag){
        if(active is not {} v||tag!=v.generation||!v.meter||samples==0||rate<=0||frames==0||frames>(ulong)rate||channels is 0 or >8)return;
        long energy=0;int count=(int)(frames*channels);
        for(int i=0;i<count;i++){int s=Marshal.ReadInt16(samples,i*2);energy+=(long)s*s;}
        if(energy>107584L*count)Interlocked.Exchange(ref v.meterUntil,Environment.TickCount64+200);
    }
    internal Speaker Indicator(string character){
        var peer=Room.People.FirstOrDefault(m=>m.Character==character);
        if(peer==null||!InCall(peer)||silenced.Contains(peer.Discord))return Speaker.Hidden;
        bool self=peer.Discord==Room.Self;
        if(Deaf)return self?Speaker.Deafened:Speaker.Hidden;
        if(self&&Muted)return Speaker.Muted;
        if(self&&!AudioReady)return Speaker.Hidden;
        if(self&&!Held&&!Automatic)return Speaker.Connected;
        if(voices.Contains(peer.Discord)||self&&meter&&Environment.TickCount64<Interlocked.Read(ref meterUntil))return Speaker.Talking;
        return self&&Held?Speaker.Open:Speaker.Connected;
    }
    bool Matches(VoiceGates gates)=>gates.Matches(
        Discord_Client_GetSelfDeafAll(ref client)!=0, Discord_Client_GetSelfMuteAll(ref client)!=0,
        Discord_Call_GetSelfDeaf(ref call)!=0, Discord_Call_GetSelfMute(ref call)!=0,
        Discord_Call_GetAudioMode(ref call), Discord_Call_GetPTTActive(ref call)!=0);

    internal void Audio(){
        if(call==0)return;
        var gates=VoiceGates.For(Live,Deaf,Muted,Held,Automatic);
        meter=gates.Send&&Room.People.Count==1;
        if(!gates.Send){voices.Remove(Room.Self);Interlocked.Exchange(ref meterUntil,0);}
        long now=Environment.TickCount64;
        if(lastAudio==gates&&now<recheckAudio)return;
        recheckAudio=now+800;
        if(lastAudio==gates&&Matches(gates)){AudioReady=true;return;}
        // The SDK's client overrides survive per-call changes. Close the mic
        // before changing mode and only release the override after configuring PTT.
        Discord_Client_SetSelfMuteAll(ref client,1);
        Discord_Call_SetSelfMute(ref call,1);
        Discord_Call_SetPTTActive(ref call,0);
        if(!gates.Listen)Discord_Client_SetSelfDeafAll(ref client,1);
        if(Discord_Call_GetAudioMode(ref call)!=gates.Mode)Discord_Call_SetAudioMode(ref call,gates.Mode);
        Discord_Call_SetSelfDeaf(ref call,(byte)(gates.Listen?0:1));
        if(gates.Listen)Discord_Client_SetSelfDeafAll(ref client,0);
        if(gates.Ptt)Discord_Call_SetPTTActive(ref call,1);
        if(gates.Send){
            Discord_Call_SetSelfMute(ref call,0);
            Discord_Client_SetSelfMuteAll(ref client,0);
        }
        lastAudio=gates;
        AudioReady=Matches(gates);
    }
    internal void Refresh(VoiceRoom room){
        if(room.Self!=Room.Self||room.Lobby!=Room.Lobby)throw new InvalidOperationException();
        Mix.Retain(room.People);Room=room;VerifiedAt=Environment.TickCount64;verifyAt=0;
    }
    void Verify(int volume,HashSet<string> allowed,IndoorView? proximity){
        Discord_Call_GetParticipants(ref call,out var peers);
        bool ok=true;silenced.Clear();
        HashSet<ulong> confirmed=[];
        try{
            if(peers.Size>64)throw new InvalidOperationException();
            for(int i=0;i<(int)peers.Size;i++){
                ulong id=(ulong)Marshal.ReadInt64(peers.Data,i*8);
                if(id==Room.Self)continue;
                var member=Room.People.FirstOrDefault(p=>p.Discord==id);
                if(member==null||!allowed.Contains(member.Character)){
                    PauseForRoster();ok=false;continue;
                }
                int level=proximity==null?volume:(int)Math.Round(proximity.Hearing(member.Character)*volume/100d,MidpointRounding.AwayFromZero);
                if(!member.Muted&&(proximity==null||level>0))confirmed.Add(id);
                level=Mix.Apply(member,level);
                bool mute=level==0;
                Discord_Client_GetRelationshipHandle(ref client,id,out var relationship);
                if(relationship!=0){
                    bool blocked=Discord_RelationshipHandle_DiscordRelationshipType(ref relationship)==2||Discord_RelationshipHandle_GameRelationshipType(ref relationship)==2;
                    Discord_RelationshipHandle_Drop(ref relationship);
                    if(blocked){StopForBlock();return;}
                }
                if(mute)silenced.Add(id);
                Discord_Call_SetLocalMute(ref call,id,(byte)(mute?1:0));
                Discord_Call_SetParticipantVolume(ref call,id,mute?0:level);
            }
        }finally{if(peers.Data!=0)Discord_Free(peers.Data);}
        SetPeers(confirmed,proximity==null&&Room.People.Any(m=>!m.Muted&&m.Discord!=Room.Self&&!confirmed.Contains(m.Discord)));
        verified=ok;verifyAt=Environment.TickCount64+(proximity==null?800:120);lastVolume=volume;
    }
    internal bool Pump(int volume,HashSet<string> allowed,IndoorView? proximity){
        long now=Environment.TickCount64;
        if(PrivacyStop||failed||disposed||now-VerifiedAt>=15000||!connected&&now-Started>25000)return false;
        if(!ready)return true;
        int state=Discord_Client_GetStatus(ref client);
        if(state!=3)return !connected&&state!=5;
        if(call==0){
            if(Discord_Client_GetCurrentUserV2(ref client,out var user)==0)return true;
            var self=Discord_UserHandle_Id(ref user);Discord_UserHandle_Drop(ref user);
            if(self!=Room.Self)return false;
            if(Discord_Client_GetLobbyHandle(ref client,Room.Lobby,out var lobby)==0)return true;
            Discord_LobbyHandle_Drop(ref lobby);
            Discord_Client_SetSelfMuteAll(ref client,1);Discord_Client_SetSelfDeafAll(ref client,1);
            if(Discord_Client_StartCallWithAudioCallbacks(ref client,Room.Lobby,0,0,0,capture,0,generation,out call)==0||call==0)return false;
            Audio();Discord_Call_SetPTTReleaseDelay(ref call,0);
            Discord_Call_SetParticipantChangedCallback(ref call,participant,0,generation);
            Discord_Call_SetSpeakingStatusChangedCallback(ref call,speaking,0,generation);return true;
        }
        var status=Discord_Call_GetStatus(ref call);
        if(status!=4)return !connected&&status!=6;
        if(now>=verifyAt||volume!=lastVolume||Room.People.Any(p=>!allowed.Contains(p.Character)))Verify(volume,allowed,proximity);
        if(PrivacyStop)return false;
        if(!connected)lastAudio=null;
        connected=true;Audio();return true;
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;meter=false;if(active==this)active=null;
        if(call!=0){
            Audio();Discord_Client_EndCall(ref client,Room.Lobby,0,0,0);Discord_Call_Drop(ref call);
        }
        if(client!=0){Discord_Client_Disconnect(ref client);Discord_Client_Drop(ref client);}
    }
}
