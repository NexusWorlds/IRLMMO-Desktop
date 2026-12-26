using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// A new, explicitly selected browser attempt uses its own loopback port, state and PKCE proof.
// No registry handler, persistent listener, client secret or callback URL in diagnostics.
internal sealed partial class DiscordAuthorization
{
    internal const string BrowserWaiting="Approve in your browser, then return to the game.";
    static string? ParseGet(string header,string authority,string expectedState,out bool denied){
        denied=false;
        var lines=header.Split("\r\n");
        var parts=lines[0].Split(' ');
        var hosts=lines.Where(x=>x.StartsWith("Host:",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(hosts.Length!=1||hosts[0][5..].Trim()!=authority||parts.Length!=3||parts[0]!="GET"||
           parts[2]!="HTTP/1.1"||!parts[1].StartsWith("/callback?",StringComparison.Ordinal)||
           parts[1].Contains('#')||parts[1].Length>4096)return null;
        var fields=new Dictionary<string,string>();
        foreach(var pair in parts[1][10..].Split('&')){
            int index=pair.IndexOf('=');
            if(index<=0||!fields.TryAdd(WebUtility.UrlDecode(pair[..index]),WebUtility.UrlDecode(pair[(index+1)..])))return null;
        }
        if(fields.GetValueOrDefault("state")!=expectedState||fields.GetValueOrDefault("iss","https://discord.com")!="https://discord.com"||
            fields.ContainsKey("code")==fields.ContainsKey("error"))return null;
        if(fields.ContainsKey("error")){denied=true;return null;}
        var code=fields["code"];
        return code.Length is >0 and <=2048&&!code.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c))?code:null;
    }

    async Task<JsonObject> BrowserAttempt(CancellationToken ct,Action<string> launch){
        ct.ThrowIfCancellationRequested();
        using var listener=new TcpListener(IPAddress.Loopback,0){ExclusiveAddressUse=true};
        listener.Start(6);
        string host=listener.LocalEndpoint.ToString()!,uri="http://"+host+"/callback";
        if(!DesktopRedirect(uri))throw new InvalidOperationException("Could not open a local sign-in window.");
        launch("https://discord.com/oauth2/authorize?client_id="+DiscordNative.AppId+"&response_type=code&scope="+Uri.EscapeDataString(Scopes)+
            "&redirect_uri="+Uri.EscapeDataString(uri)+"&state="+state+"&code_challenge_method=S256&code_challenge="+Challenge);
        var data=new byte[16384];
        while(true){
            using var connection=await listener.AcceptTcpClientAsync(ct);
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            using var stream=connection.GetStream();
            string? code=null;bool denied=false;
            try{
                int size=0;
                while(size<data.Length){
                    int n=await stream.ReadAsync(data.AsMemory(size),limit.Token);
                    if(n==0)break;
                    size+=n;
                    var end=data.AsSpan(0,size).IndexOf("\r\n\r\n"u8);
                    if(end<0)continue;
                    code=ParseGet(Encoding.ASCII.GetString(data,0,end),host,state,out denied);
                    break;
                }
                string status=code!=null||denied?"200 OK":"400 Bad Request";
                string message=code!=null?"Approval received. Return to IRLMMO to check your connection.":
                    denied?"Sign-in cancelled. Return to IRLMMO.":"This sign-in is invalid or expired. Start again in IRLMMO.";
                string response=$"HTTP/1.1 {status}\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; frame-ancestors 'none'\r\nConnection: close\r\nContent-Length: {message.Length}\r\n\r\n{message}";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response),limit.Token);
            }catch(IOException){ /* The browser can close its socket before reading the reply. */ }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){}
            ct.ThrowIfCancellationRequested();
            if(denied)throw new InvalidOperationException("Browser authorization cancelled.");
            if(code==null)continue;
            Complete(attempt,true,0,code,uri);
            return await reply.Task;
        }
    }
    internal async Task<JsonObject> RunBrowser(CancellationToken token){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try{return await BrowserAttempt(timeout.Token,url=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true})?.Dispose());}
        catch(OperationCanceledException) when(!token.IsCancellationRequested){throw new InvalidOperationException(Expired);}
        catch(SocketException){throw new InvalidOperationException("Could not open local Discord sign-in. Retry in Discord.");}
    }

    internal static async Task CheckBrowser(Action<bool,string> check){
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        using var http=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{UseProxy=false,AllowAutoRedirect=false});
        var test=new DiscordAuthorization(false);
        string url="";
        var running=test.BrowserAttempt(timeout.Token,x=>url=x);
        const string prefix="https://discord.com/oauth2/authorize?";
        var q=url[prefix.Length..].Split('&').Select(x=>x.Split('=',2)).ToDictionary(x=>x[0],x=>Uri.UnescapeDataString(x[1]));
        var redirect=q["redirect_uri"];
        check(url.StartsWith(prefix,StringComparison.Ordinal)&&DesktopRedirect(redirect)&&q["state"]==test.state&&
            q["code_challenge_method"]=="S256"&&q["code_challenge"]==test.Challenge&&q["scope"]=="openid sdk.social_layer_presence",
            "Discord browser retry uses fresh proof and a local callback");
        var valid="?code=fixture&state="+test.state;
        foreach(string bad in new[]{"?state=stale&code=fixture",valid+"&code=again",valid+"&error=denied",valid+"&iss=invalid"}){
            using var response=await http.GetAsync(redirect+bad,timeout.Token);
            check(response.StatusCode==HttpStatusCode.BadRequest&&!running.IsCompleted,"Invalid browser reply leaves the real attempt pending");
        }
        check(ParseGet("GET /callback"+valid+" HTTP/1.1\r\nHost: other","127.0.0.1",test.state,out _)==null,"Discord browser rejects a foreign host");
        var body=await http.GetStringAsync(redirect+valid,timeout.Token);
        var grant=await running;
        check(grant.Str("code")=="fixture"&&grant.Str("codeVerifier")==test.verifier&&grant.Str("redirectUri")==redirect&&
            !body.Contains("fixture")&&!body.Contains(test.state),"Discord browser returns the exact grant without echoing private data");
        using var cancel=new CancellationTokenSource();
        var stopped=new DiscordAuthorization(false).BrowserAttempt(cancel.Token,_=>{});
        cancel.Cancel();
        try{await stopped;check(false,"Discord browser should cancel");}
        catch(OperationCanceledException){check(true,"Discord browser cancels and releases its listener");}
    }
}
