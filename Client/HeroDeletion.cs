using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Persist only a retry UUID scoped by server, user and character. Never store the typed name.
internal sealed class HeroDeletion(GameApi client,string? testDirectory=null)
{
    readonly string scope=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(client.BaseUri.AbsoluteUri+"\n"+client.UserId)));
    readonly string directory=testDirectory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop","CharacterDeletion");
    static string Key(string id)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id.ToLowerInvariant())));
    string FileFor(string id)=>Path.Combine(directory,scope+"-"+Key(id)+".action");
    internal string Acquire(string id){
        var path=FileFor(id);
        Directory.CreateDirectory(directory);
        if(File.Exists(path))return Guid.Parse(File.ReadAllText(path)).ToString();
        string action=Guid.NewGuid().ToString();
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(Encoding.ASCII.GetBytes(action));stream.Flush(true);
        return action;
    }
    internal void Reconcile(JsonNode roster){
        if(roster.At("characters") is not JsonArray||!Directory.Exists(directory))return;
        var owned=roster.Rows("characters").Select(c=>FileFor(c.Str("characterId"))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A locked retry file can be cleaned up on the next roster fetch.
        try{
            foreach(var path in Directory.EnumerateFiles(directory,scope+"-*.action")){
                if(!owned.Contains(path))File.Delete(path);
            }
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
    }
}
