using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

// Run the actual staged Windows assembly's verifier and cache against local files only.
string root=Path.GetFullPath(args.Single());
string baseline=Path.Combine(root,"Windows");
Environment.SetEnvironmentVariable("IRLMMO_BASE_INSTALL",baseline);
var client=Assembly.LoadFrom(Path.Combine(baseline,"IRLMMO.Desktop.dll"));
const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
Type Class(string name)=>client.GetType("IRLMMO.Desktop."+name,true)!;
var check=Class("UpdateCheck");
var pin=check.GetMethod("PublicKey",flags)!.Invoke(null,null);
var activate=Class("EffectUpdates").GetMethod("Prepare",flags)!;
var installed=Class("CombatEffectPack").GetProperty("Installed",flags)!;
var builtIn=installed.GetValue(null);
int opens=0;
string cache=Path.Combine(root,"cache-"+Guid.NewGuid().ToString("N"));
foreach(string scene in new[]{"active","active","rollback"}){
    var manifest=JsonNode.Parse(File.ReadAllBytes(Path.Combine(root,"Feed",scene,"windows.json")));
    var info=check.GetMethod("Verify",flags)!.Invoke(null,[manifest,pin])!;
    object? Get(string field)=>info.GetType().GetProperty(field)!.GetValue(info);
    if(!Equals(Get("Version"),client.GetName().Version!.ToString(3)) ||
        !Equals(Get("Sha256"),Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(client.Location)))))
        throw new InvalidDataException("Manifest does not match staging binary");
    var effects=Get("Effects");
    Func<CancellationToken,Task<Stream>> open=_=>{
        opens++;
        var hash=effects!.GetType().GetProperty("Sha256")!.GetValue(effects);
        return Task.FromResult<Stream>(File.OpenRead(Path.Combine(root,"Feed","packs",hash+".irlpak")));
    };
    Action<object> progress=_=>{};
    var task=(Task<string>)activate.Invoke(null,[cache,effects,open,progress,CancellationToken.None])!;
    var result=await task;
    if((installed.GetValue(null)==builtIn)!=(scene=="rollback") || opens!=1) throw new IOException("Unexpected pack choice: "+result);
    Console.WriteLine("PASS "+scene+" transfers="+opens+" "+result);
}
