using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace IRLMMO.Desktop;

// Reuse the redirect URI registered for the game. Only handle a callback while
// the player has an outstanding request. Never replace another protocol owner.
internal sealed class DiscordAuthorization(bool voice)
{
    internal const string Scheme="discord-1578606018185924701";
    internal const string Redirect=Scheme+":/authorize/callback";
    private const string Key=@"Software\Classes\"+Scheme;
    private static string RandomValue()=>Base64(RandomNumberGenerator.GetBytes(32));
    static string Base64(byte[] data)=>Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');
    private readonly string verifier=RandomValue();
    internal readonly string State=RandomValue();
    private readonly long started=Environment.TickCount64;
    private bool used;
    internal string Url=>"https://discord.com/oauth2/authorize?client_id="+DiscordNative.AppId+
        "&response_type=code&scope=openid%20sdk.social_layer"+(voice?"":"_presence")+
        "&redirect_uri="+Uri.EscapeDataString(Redirect)+"&state="+State+"&code_challenge_method=S256&code_challenge="+Base64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    private static Dictionary<string,string>? Parse(string uri){
        if(uri.Length>4096||!uri.StartsWith(Redirect+"?",StringComparison.Ordinal)||uri.Contains('#'))return null;
        Dictionary<string,string> result=new();
        foreach(var part in uri[(Redirect.Length+1)..].Split('&')){
            var pair=part.Split('=',2);
            if(pair.Length!=2||pair[0].Length==0||!result.TryAdd(Uri.UnescapeDataString(pair[0]),Uri.UnescapeDataString(pair[1])))return null;
        }
        return result;
    }
    internal JsonObject? Accept(string uri){
        var p=Parse(uri);
        if(p==null||used||p.GetValueOrDefault("state")!=State||p.GetValueOrDefault("iss","https://discord.com")!="https://discord.com"||
            p.ContainsKey("error")==p.ContainsKey("code")||Environment.TickCount64-started>300000)return null;
        if(p.ContainsKey("error")){used=true;throw new InvalidOperationException("Discord authorization cancelled.");}
        var code=p["code"];if(string.IsNullOrWhiteSpace(code)||code.Any(char.IsControl))return null;
        used=true;return new(){["code"]=code,["codeVerifier"]=verifier,["redirectUri"]=Redirect};
    }
    internal static async Task Forward(string uri){
        try{
            var state=Parse(uri)?.GetValueOrDefault("state");
            if(state==null||state.Length!=43||state.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'&&c!='_'))return;
            using var pipe=new NamedPipeClientStream(".","IRLMMO-Discord-"+state,PipeDirection.Out,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(2000);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(uri));
        }catch{ /* An unsolicited or expired callback has no receiver. */ }
    }
    internal async Task<JsonObject> Run(CancellationToken token){
        var exe=Environment.ProcessPath;
        if(!string.Equals(Path.GetFileName(exe),"IRLMMO.Desktop.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Start the desktop launcher before linking Discord.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var ct=timeout.Token;var marker=Guid.NewGuid().ToString();
        using var pipe=new NamedPipeServerStream("IRLMMO-Discord-"+State,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        const string command=@"shell\open\command";
        string launch=$"\"{exe}\" --discord-callback \"%1\"";
        using(var existing=Registry.ClassesRoot.OpenSubKey(Scheme)){
            if(existing!=null)throw new InvalidOperationException("Another app is registered to handle this game's Discord sign-in.");
        }
        try{
            using(var registration=Registry.CurrentUser.CreateSubKey(Key,true,RegistryOptions.Volatile)){
                registration.SetValue("","URL:IRLMMO Discord authorization");registration.SetValue("URL Protocol","");registration.SetValue("Attempt",marker);
                using var cmd=registration.CreateSubKey(command,true,RegistryOptions.Volatile);cmd.SetValue("",launch);
            }
            Process.Start(new ProcessStartInfo(Url){UseShellExecute=true})?.Dispose();
            while(true){
                await pipe.WaitForConnectionAsync(ct);
                var data=new byte[4097];int size=0;
                while(size<data.Length){
                    int read=await pipe.ReadAsync(data.AsMemory(size),ct);if(read==0)break;size+=read;
                }
                pipe.Disconnect();
                if(size<=4096&&Accept(Encoding.UTF8.GetString(data,0,size)) is {} grant)return grant;
            }
        }finally{
            // Only remove our own transient registration and its empty parent keys.
            using var root=Registry.CurrentUser.OpenSubKey(Key,true);
            if(root?.GetValue("Attempt") as string==marker){
                using(var action=root.OpenSubKey(command,true)){
                    if(action?.GetValue("") as string==launch)action.DeleteValue("",false);
                }
                foreach(string path in new[]{command,@"shell\open","shell"}){
                    using var entry=root.OpenSubKey(path);
                    if(entry is {ValueCount:0,SubKeyCount:0})root.DeleteSubKey(path,false);
                }
                foreach(string name in new[]{"Attempt","URL Protocol",""})root.DeleteValue(name,false);
                if(root.SubKeyCount==0&&root.ValueCount==0)Registry.CurrentUser.DeleteSubKey(Key,false);
            }
        }
    }
}
