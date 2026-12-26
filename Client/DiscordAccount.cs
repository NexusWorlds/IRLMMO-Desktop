using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static IRLMMO.Desktop.DiscordNative;
using NativeText = IRLMMO.Desktop.DiscordNative.Buffer;

namespace IRLMMO.Desktop;

// The desktop SDK owns the overlay/browser, loopback listener and OAuth state comparison.
// The verifier never leaves the game until the authenticated GameServer exchange.
internal sealed partial class DiscordAuthorization(bool voice)
{
    internal const string Waiting="Approve in Discord or your browser. Return here when done.";
    internal const string Checking="Approval received. Checking your Discord account…";
    internal const string Expired="No reply from Discord. Close the old tab and try again.";
    internal const string Redirect="http://127.0.0.1/callback";
    private static string RandomValue()=>Base64(RandomNumberGenerator.GetBytes(32));
    static string Base64(byte[] data)=>Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');
    readonly string verifier=RandomValue(),state=RandomValue();
    string Challenge=>Base64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    string Scopes=>voice?"openid sdk.social_layer":"openid sdk.social_layer_presence";
    static readonly AuthorizationCallback callback=Returned;
    static DiscordAuthorization? pending;
    static int sequence;
    readonly nint attempt=Interlocked.Increment(ref sequence);
    readonly TaskCompletionSource<JsonObject> reply=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly long started=Environment.TickCount64;

    internal static bool DesktopRedirect(string? value){
        if(value==Redirect)return true;
        const string prefix="http://127.0.0.1:",suffix="/callback";
        if(value==null||value.Length<=prefix.Length+suffix.Length||!value.StartsWith(prefix,StringComparison.Ordinal)||
           !value.EndsWith(suffix,StringComparison.Ordinal))return false;
        var port=value[prefix.Length..^suffix.Length];
        return port.Length<=5&&port[0]!='0'&&port.All(char.IsAsciiDigit)&&ushort.TryParse(port,out _);
    }
    static void Text(string value,Action<NativeText> use){
        var text=new NativeText{Data=Marshal.StringToCoTaskMemUTF8(value),Size=(nuint)Encoding.UTF8.GetByteCount(value)};
        try{use(text);}finally{Marshal.FreeCoTaskMem(text.Data);}
    }
    static string Read(NativeText value){
        if(value.Data==0)return "";
        try{return value.Size>4096?"":Marshal.PtrToStringUTF8(value.Data,(int)value.Size)??"";}
        finally{Discord_Free(value.Data);}
    }

    // Exercise the real SDK arguments in offline tests without opening an authorization session.
    void Arguments(Action<nint> use){
        nint args=0,proof=0;
        try{
            Discord_AuthorizationArgs_Init(ref args);
            Discord_AuthorizationArgs_SetClientId(ref args,AppId);
            Text(Scopes,t=>Discord_AuthorizationArgs_SetScopes(ref args,t));
            Text(state,t=>Discord_AuthorizationArgs_SetState(ref args,ref t));
            Discord_AuthorizationCodeChallenge_Init(ref proof);
            Discord_AuthorizationCodeChallenge_SetMethod(ref proof,0); // S256
            Text(Challenge,t=>Discord_AuthorizationCodeChallenge_SetChallenge(ref proof,t));
            Discord_AuthorizationArgs_SetCodeChallenge(ref args,ref proof);
            use(args);
        }finally{
            if(proof!=0)Discord_AuthorizationCodeChallenge_Drop(ref proof);
            if(args!=0)Discord_AuthorizationArgs_Drop(ref args);
        }
    }
    internal bool CheckArguments(){
        bool ok=false;
        Arguments(args=>{
            Discord_AuthorizationArgs_Scopes(ref args,out var scope);
            if(Read(scope)!=Scopes||Discord_AuthorizationArgs_ClientId(ref args)!=AppId||
               Discord_AuthorizationArgs_State(ref args,out var saved)==0||Read(saved)!=state||state.Length!=43||
               Discord_AuthorizationArgs_CodeChallenge(ref args,out var proof)==0)return;
            try{
                Discord_AuthorizationCodeChallenge_Challenge(ref proof,out var value);
                ok=Read(value)==Challenge&&Discord_AuthorizationCodeChallenge_Method(ref proof)==0;
            }finally{Discord_AuthorizationCodeChallenge_Drop(ref proof);}
        });
        return ok;
    }

    static void Returned(nint result,NativeText code,NativeText uri,nint tag){
        try{
            string value=Read(code),redirect=Read(uri);
            bool success=result!=0&&Discord_ClientResult_Successful(result)!=0;
            int error=result==0?-1:Discord_ClientResult_Type(result);
            pending?.Complete(tag,success,error,value,redirect);
        }finally{if(result!=0)Discord_ClientResult_Drop(result);}
    }
    void Complete(nint tag,bool success,int error,string code,string redirect){
        if(tag!=attempt||reply.Task.IsCompleted)return;
        if(Environment.TickCount64-started>=300000)reply.TrySetException(new InvalidOperationException(Expired));
        else if(!success)reply.TrySetException(new InvalidOperationException(error==7?"Discord authorization cancelled.":
            $"Discord did not approve sign-in (SDK {error}). Try again."));
        else if(!DesktopRedirect(redirect)||code.Length is 0 or >2048||code.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c)))
            reply.TrySetException(new InvalidOperationException("Unexpected Discord reply. Start a new sign-in."));
        else reply.TrySetResult(new JsonObject{["code"]=code,["codeVerifier"]=verifier,["redirectUri"]=redirect});
    }
    internal bool CheckReturn(){
        const string local="http://127.0.0.1:54321/callback";
        Complete(attempt+1,true,0,"stale",local);
        if(reply.Task.IsCompleted)return false;
        Complete(attempt,true,0,"fixture",local);
        Complete(attempt,true,0,"replay",Redirect);
        if(!reply.Task.IsCompletedSuccessfully)return false;
        var result=reply.Task.Result;
        return result.Str("code")=="fixture"&&result.Str("codeVerifier")==verifier&&verifier.Length==43&&
            result.Str("redirectUri")==local&&result.Count==3;
    }
    internal async Task<JsonObject> Run(CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(pending!=null)throw new InvalidOperationException("Finish the current Discord request first.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        nint client=0;
        pending=this;
        try{
            Discord_Client_Init(ref client);
            if(client==0)throw new InvalidOperationException("Could not start Discord sign-in.");
            Discord_Client_SetApplicationId(ref client,AppId);
            Arguments(args=>Discord_Client_Authorize(ref client,ref args,callback,0,attempt));
            // The game may have no active social client yet and can be behind a browser.
            while(!reply.Task.IsCompleted){
                await Task.Delay(50,timeout.Token);
                Discord_RunCallbacks();
            }
            timeout.Token.ThrowIfCancellationRequested();
            return await reply.Task;
        }catch(OperationCanceledException) when(!token.IsCancellationRequested){
            throw new InvalidOperationException(Expired);
        }finally{
            pending=null;
            if(client!=0){
                if(!reply.Task.IsCompleted)Discord_Client_AbortAuthorize(ref client);
                Discord_Client_Drop(ref client);
            }
        }
    }
}
