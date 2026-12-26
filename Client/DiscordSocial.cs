using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using static IRLMMO.Desktop.DiscordNative;

namespace IRLMMO.Desktop;

// Independent from proximity voice and the player's device-specific activity preference.
internal sealed partial class DiscordSocial : IDisposable
{
    internal enum State { Connect, Busy, Ready, Retry, Reauthorize, Opening, OpenFailed }
    static readonly Result authorized=Authorized, opened=Opened;
    static DiscordSocial? active;
    static int sequence;
    int generation;
    nint client;
    ulong subject;
    string bearer="";
    long deadline,expires;
    bool failed,opening,openFailed;
    internal long RenewAt { get; private set; }
    internal static bool Valid(JsonNode result) =>
        result.Bool("enabled") && result.Str("applicationId")==AppId.ToString() &&
        result.Bool("social") && result.Bool("eligible") &&
        result.At("linked") is JsonValue linked && linked.TryGetValue<bool>(out var full) && full != result.Bool("provisional") &&
        ulong.TryParse(result.Str("subject"),out var user) && user>0 &&
        result.Int("expiresIn") is >=30 and <=31536000 &&
        result.Str("accessToken") is {Length:>0 and <=4096} value && value.All(c=>c>32&&c<127);

    internal void Accept(JsonNode result,long sent){
        if(!Valid(result))throw new InvalidOperationException("Invalid Discord session.");
        var token=result.Str("accessToken");var id=ulong.Parse(result.Str("subject"));
        var age=result.Int("expiresIn")*1000L;
        long until=sent+Math.Min(150000L,age);
        if(Environment.TickCount64>=until)throw new TimeoutException();
        if(client==0||bearer!=token||subject!=id){
            Dispose();subject=id;bearer=token;deadline=sent+30000;
            generation=++sequence;active=this;
            Discord_Client_Init(ref client);
            if(client==0)throw new InvalidOperationException();
            Discord_Client_SetApplicationId(ref client,AppId);
            WatchInvites();
            var bytes=Marshal.StringToCoTaskMemUTF8(token);
            try{Discord_Client_UpdateToken(ref client,1,new DiscordNative.Buffer{Data=bytes,Size=(nuint)token.Length},authorized,0,generation);}
            finally{Marshal.FreeCoTaskMem(bytes);}
        }
        expires=until;RenewAt=sent+Math.Min(90000L,age/2);
    }
    static bool Success(nint result){
        if(result==0)return false;
        try{return Discord_ClientResult_Successful(result)!=0;}
        finally{Discord_ClientResult_Drop(result);}
    }
    static void Authorized(nint result,nint tag){
        bool ok=Success(result);
        if(active is not {} current||current.generation!=tag)return;
        if(ok)Discord_Client_Connect(ref current.client);
        else current.failed=true;
    }
    static void Opened(nint result,nint tag){
        bool ok=Success(result);
        if(active is not {} current||current.generation!=tag)return;
        current.opening=false;current.openFailed=!ok;
    }
    internal State Poll(long now){
        if(failed)return State.Reauthorize;
        if(client==0||now>=expires)return State.Retry;
        if(opening)return now>=deadline?State.Retry:State.Opening;
        if(Discord_Client_GetStatus(ref client)!=3||Discord_Client_GetCurrentUserV2(ref client,out var handle)==0){
            if(deadline==0)deadline=now+30000;
            return now>=deadline?State.Retry:State.Busy;
        }
        var user=Discord_UserHandle_Id(ref handle);
        Discord_UserHandle_Drop(ref handle);
        if(user!=subject)return State.Reauthorize;
        deadline=0;
        return openFailed?State.OpenFailed:State.Ready;
    }
    internal void Open(){
        if(Poll(Environment.TickCount64) is not (State.Ready or State.OpenFailed))return;
        opening=true;deadline=Environment.TickCount64+20000;
        Discord_Client_OpenConnectedGamesSettingsInDiscord(ref client,opened,0,generation);
    }
    public void Dispose(){
        if(active==this)active=null;
        ClearInvites();
        bearer="";subject=0;failed=opening=openFailed=false;
        if(client==0)return;
        Discord_Client_Disconnect(ref client);
        Discord_Client_Drop(ref client);
        client=0;
    }
}
