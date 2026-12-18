using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Save the exact receipt request before its first send. No credentials or reward data.
internal sealed record GatherRequest(string Spawn,string ActionId,string SessionId,JsonObject Evidence)
{
    internal object Body()=>new{clientActionId=ActionId,interactionSessionId=SessionId,interactionEvidence=Evidence};
    internal static bool Definitive(string code)=>code is "invalid_request" or "client_action_conflict" or "character_not_found"
        or "character_not_owned" or "character_inactive" or "resource_spawn_unavailable" or "resource_definition_unavailable"
        or "resource_suppressed_by_accessibility" or "presence_missing" or "presence_stale" or "presence_accuracy_rejected"
        or "presence_speed_rejected" or "presence_movement_rejected" or "resource_out_of_range" or "resource_cooldown_active"
        or "interaction_expired" or "interaction_conflict" or "interaction_evidence_conflict" or "invalid_interaction_evidence"
        or "herbalism_interaction_required" or "mining_interaction_required" or "interaction_profile_mismatch";
}

internal sealed class GatherJournal(Uri server,string user,string character,string? folder=null)
{
    readonly byte[] scope=SHA256.HashData(Encoding.UTF8.GetBytes($"{server.AbsoluteUri}\n{user}\n{character}"));
    string PathName=>Path.Combine(folder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IRLMMO.Desktop","Gathering"),Convert.ToHexString(scope)+".bin");
    internal GatherRequest[] Read(){
        if(!File.Exists(PathName))return [];
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(PathName),scope,DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<GatherRequest[]>(bytes)??throw new InvalidDataException();
    }
    internal void Save(GatherRequest data){
        var current=Read();
        if(current.Any(r=>r.Spawn==data.Spawn))throw new IOException("Gather already pending.");
        Write([..current,data]);
    }
    internal void Remove(GatherRequest data){
        var remaining=Read().Where(r=>r.ActionId!=data.ActionId).ToArray();
        if(remaining.Length==0)File.Delete(PathName);
        else Write(remaining);
    }
    void Write(GatherRequest[] data){
        var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(data),scope,DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        var temp=PathName+"."+Guid.NewGuid().ToString("N");
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                stream.Write(bytes);stream.Flush(true);
            }
            File.Move(temp,PathName,true);
        }finally{File.Delete(temp);}
    }
}
