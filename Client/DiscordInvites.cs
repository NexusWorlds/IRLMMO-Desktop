using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using static IRLMMO.Desktop.DiscordNative;
using NativeText = IRLMMO.Desktop.DiscordNative.Buffer;

namespace IRLMMO.Desktop;

internal sealed record DiscordPeer(ulong Id,int Kind,int Status,bool Playing,int Invite,string Handle,string Name,bool Muted=false)
{
    internal string Summary=>Invite switch{1 or 12=>"Party invite",5=>"Wants to join",_=>Label};
    internal string Label=>Muted?"Ignored":Kind switch {
        2=>"Blocked",3=>"Friend request",4=>"Request sent",_=>Status switch{
            not (0 or 3 or 4 or 6)=>"Offline",_ when Playing=>"Playing IRLMMO",0=>"Online",3=>"Idle",4=>"Do not disturb",6=>"Streaming"}
    };
    internal int Rank=>Invite!=0?0:Muted?6:Kind==3?1:Kind!=1?5:Label=="Offline"?4:Playing?2:3;
}
internal sealed class DiscordPreferences {
    internal static string Key(ulong owner,ulong target)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        Encoding.ASCII.GetBytes($"irlmmo:discord-ignore:{owner}:{target}"))).ToLowerInvariant();
    internal readonly HashSet<string> Keys=new(StringComparer.Ordinal);
    internal bool Sync;
    internal ulong Owner,Host,Dismissed;
    internal long Until;
    internal void ReadKeys(JsonNode? result){
        Keys.Clear();
        if(result.At("ignored") is JsonArray keys)
            foreach(var k in keys.Take(256))if(k?.ToString() is {Length:64} value)Keys.Add(value);
    }
    internal void Apply(JsonNode result,ulong owner,long sent){
        Owner=owner;Sync=result.Int("partyVersion")>=3;ReadKeys(result);
        var hint=result.At("invitation");int seconds=hint.Int("seconds");
        Host=seconds is >0 and <=1800 && ulong.TryParse(hint.Str("host"),out var id)&&id!=owner?id:0;
        Until=sent+seconds*1000L;
        if(Host==0)Dismissed=0;
    }
    internal bool Ignores(ulong id)=>Keys.Count>0&&Keys.Contains(Key(Owner,id));
    internal DiscordPeer Present(DiscordPeer p,long now){
        if(p.Kind!=1)return p;
        if(Ignores(p.Id))return p with{Invite=0,Playing=false,Status=1,Muted=true};
        return p.Invite==0&&Host==p.Id&&Dismissed!=Host&&now<Until?p with{Invite=12}:p;
    }
}
internal sealed class DiscordRoom(string secret,string room,int count,int max,long until)
{
    internal readonly string Secret=secret,Room=room;
    internal readonly int Count=count,Max=max;
    internal readonly long Until=until;
    internal static bool Key(string text,int length)=>text.Length==length&&text.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal static DiscordRoom? Parse(JsonNode? data,long now){
        string code=data.Str("secret"),room=data.Str("room");
        int size=data.Int("count"),max=data.Int("max");
        var lifetime=data?.At("lifetime")==null?300:data.Int("lifetime");
        if(lifetime is not (300 or 1800))return null;
        return Key(code,48)&&Key(room,32)&&max is >=2 and <=64&&size>=1&&size<max?new(code,room,size,max,now+lifetime*1000L-5000):null;
    }
}
internal sealed partial class DiscordSocial
{
    static readonly InviteCallback received=Receive;
    static readonly JoinCallback joined=Joined;
    static readonly AcceptCallback accepted=Accepted;
    static readonly Result completed=Completed;
    readonly Dictionary<ulong,nint> invites=new();
    internal ulong Subject=>subject;
    internal int Generation=>generation;
    internal string? Pending,AcceptedKey;
    internal string? Consumed;
    internal int Outcome;
    int operation;
    static int nextOperation;
    static void WithText(string s,Action<NativeText> use){
        var text=new NativeText{Data=Marshal.StringToCoTaskMemUTF8(s),Size=(nuint)Encoding.UTF8.GetByteCount(s)};
        try{use(text);}finally{Marshal.FreeCoTaskMem(text.Data);}
    }
    static string Read(NativeText text){
        if(text.Data==0)return "";
        try{return text.Size>2048?"":Marshal.PtrToStringUTF8(text.Data,(int)text.Size)??"";}
        finally{Discord_Free(text.Data);}
    }
    void WatchInvites(){
        Discord_Client_SetActivityJoinCallback(ref client,joined,0,generation);
        Discord_Client_SetActivityInviteCreatedCallback(ref client,received,0,generation);
        Discord_Client_SetActivityInviteUpdatedCallback(ref client,received,0,generation);
        if(Environment.ProcessPath is {} path && System.IO.Path.GetFileName(path).Equals("IRLMMO.Desktop.exe",StringComparison.OrdinalIgnoreCase))
            WithText("\""+path+"\"",v=>Discord_Client_RegisterLaunchCommand(ref client,AppId,v));
    }
    void Forget(ulong id){if(invites.Remove(id,out var old))Discord_ActivityInvite_Drop(ref old);}
    void ClearInvites(){
        foreach(var id in invites.Keys.ToArray())Forget(id);
        Consumed=Pending=AcceptedKey=null;operation=0;
    }
    static void Receive(nint ptr,nint tag){
        if(ptr==0)return;
        var v=Marshal.ReadIntPtr(ptr);
        if(v==0)return;
        try{
            if(active is not {} s||tag!=s.generation||Discord_ActivityInvite_ApplicationId(ref v)!=AppId)return;
            var id=Discord_ActivityInvite_SenderId(ref v);
            if(id==0||id==s.subject)return;
            if(s.invites.TryGetValue(id,out var old)&&Discord_ActivityInvite_MessageId(ref old)==Discord_ActivityInvite_MessageId(ref v))s.Forget(id);
            if(Discord_ActivityInvite_IsValid(ref v)==0||Discord_ActivityInvite_Type(ref v) is not (1 or 5))return;
            s.Forget(id);
            if(s.invites.Count>=32)s.Forget(s.invites.Keys.First());
            Discord_ActivityInvite_Clone(out var copy,ref v);
            if(copy!=0)s.invites[id]=copy;
        }finally{Discord_ActivityInvite_Drop(ref v);}
    }
    static void Joined(NativeText secret,nint tag){
        var text=Read(secret);
        if(active is {} s&&tag==s.generation&&DiscordRoom.Key(text,48)&&text!=s.Consumed)s.Pending=text;
    }
    static void Accepted(nint result,NativeText secret,nint tag){
        bool ok=Success(result);
        if(active is {} s&&s.operation==tag){
            s.Outcome=ok?1:-1;
            if(ok){
                var key=Read(secret);
                if(DiscordRoom.Key(key,48))s.AcceptedKey=key;
                return;
            }
        }
        Read(secret);
    }
    static void Completed(nint result,nint tag){
        bool ok=Success(result);
        if(active is {} s&&s.operation==tag)s.Outcome=ok?1:-1;
    }
    static string Clean(string input)=>new(input.Where(c=>!char.IsControl(c)&&c is not (>= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069')).Take(64).ToArray());
    internal DiscordPeer[] People(DiscordPreferences preferences,long now){
        var list=new List<DiscordPeer>();
        Discord_Client_GetRelationships(ref client,out var span);
        try{
            for(int i=0;i<(int)span.Size;i++){
                var relation=Marshal.ReadIntPtr(span.Data,i*IntPtr.Size);
                try{
                    int kind=Discord_RelationshipHandle_DiscordRelationshipType(ref relation);
                    if(kind is <1 or >4 || Discord_RelationshipHandle_User(ref relation,out var user)==0)continue;
                    try{
                        ulong id=Discord_RelationshipHandle_Id(ref relation);
                        Discord_UserHandle_DisplayName(ref user,out var title);
                        Discord_UserHandle_Username(ref user,out var name);
                        string display=Clean(Read(title)),handle=Clean(Read(name));
                        int status=Discord_UserHandle_Status(ref user);
                        bool playing=Discord_UserHandle_GameActivity(ref user,out var game)!=0;
                        if(playing)Discord_Activity_Drop(ref game);
                        int type=0;
                        if(invites.TryGetValue(id,out var invite)){
                            if(kind!=1||Discord_ActivityInvite_IsValid(ref invite)==0)Forget(id);
                            else type=Discord_ActivityInvite_Type(ref invite);
                        }
                        list.Add(preferences.Present(new(id,kind,status,kind==1&&playing&&status is 0 or 3 or 4 or 6,
                            type,handle,display==""?handle:display),now));
                    }finally{Discord_UserHandle_Drop(ref user);}
                }finally{Discord_RelationshipHandle_Drop(ref relation);}
            }
        }finally{if(span.Data!=0)Discord_Free(span.Data);}
        return list.OrderBy(p=>p.Rank).ThenBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ThenBy(p=>p.Id).ToArray();
    }
    internal void AddFriend(string username){
        Outcome=0;operation=++nextOperation;
        WithText(username,v=>Discord_Client_SendDiscordFriendRequest(ref client,v,completed,0,operation));
    }
    internal void Act(int kind,ulong id){
        Outcome=0;operation=++nextOperation;
        switch(kind){
            case 11:case 1:WithText(kind==11?WelcomeText:"",v=>Discord_Client_SendActivityInvite(ref client,id,v,completed,0,operation));break;
            case 2:Discord_Client_SendActivityJoinRequest(ref client,id,completed,0,operation);break;
            case 3:case 4:
                AcceptedKey=null;
                if(!invites.TryGetValue(id,out var invite)||Discord_ActivityInvite_IsValid(ref invite)==0||
                    Discord_ActivityInvite_Type(ref invite)!=(kind==3?5:1)){Outcome=-1;break;}
                if(kind==3)Discord_Client_SendActivityJoinRequestReply(ref client,ref invite,completed,0,operation);
                else Discord_Client_AcceptActivityInvite(ref client,ref invite,accepted,0,operation);
                break;
            case 5:Forget(id);Outcome=1;break;
            case 6:Discord_Client_BlockUser(ref client,id,completed,0,operation);break;
            case 7:Discord_Client_UnblockUser(ref client,id,completed,0,operation);break;
            case 8:Discord_Client_AcceptDiscordFriendRequest(ref client,id,completed,0,operation);break;
            case 13:Discord_Client_CancelDiscordFriendRequest(ref client,id,completed,0,operation);break;
            case 14:Discord_Client_RemoveDiscordAndGameFriend(ref client,id,completed,0,operation);break;
            case 9:Discord_Client_RejectDiscordFriendRequest(ref client,id,completed,0,operation);break;
            default:Outcome=-1;break;
        }
    }
    internal void ClearActivity(){
        operation=++nextOperation;
        if(client!=0)Discord_Client_ClearRichPresence(ref client);
    }
    internal void Publish(DiscordRoom? room,ulong started,string details){
        operation=++nextOperation;Outcome=0;
        nint a=0,time=0,party=0,secret=0;
        try{
            Discord_Activity_Init(ref a);Discord_Activity_SetType(ref a,0);Artwork(ref a);
            WithText(details,v=>Discord_Activity_SetDetails(ref a,ref v));
            Discord_ActivityTimestamps_Init(ref time);
            Discord_ActivityTimestamps_SetStart(ref time,started);Discord_Activity_SetTimestamps(ref a,ref time);
            if(room!=null){
                Discord_ActivityParty_Init(ref party);
                WithText(room.Room,v=>Discord_ActivityParty_SetId(ref party,v));
                Discord_ActivityParty_SetPrivacy(ref party,0);
                Discord_ActivityParty_SetCurrentSize(ref party,room.Count);Discord_ActivityParty_SetMaxSize(ref party,room.Max);
                Discord_Activity_SetParty(ref a,ref party);
                Discord_ActivitySecrets_Init(ref secret);
                WithText(room.Secret,v=>Discord_ActivitySecrets_SetJoin(ref secret,v));
                Discord_Activity_SetSecrets(ref a,ref secret);
                Discord_Activity_SetSupportedPlatforms(ref a,17);
            }
            Discord_Client_UpdateRichPresence(ref client,ref a,completed,0,operation);
        }finally{
            if(party!=0)Discord_ActivityParty_Drop(ref party);
            if(secret!=0)Discord_ActivitySecrets_Drop(ref secret);
            if(time!=0)Discord_ActivityTimestamps_Drop(ref time);
            if(a!=0)Discord_Activity_Drop(ref a);
        }
    }
}
