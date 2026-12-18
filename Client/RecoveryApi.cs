using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal static class RecoveryApi
{
    internal static Task<JsonNode> ActAsync(GameApi api,string action,string id,CancellationToken ct){
        var path=action switch{
            "call"=>"/api/game/veilkeepers/call",
            "lantern_offer" or "class_offer" when id.Length>0=>"/api/game/revival/offer/"+Uri.EscapeDataString(id),
            "self"=>"/api/game/revival/self",
            "return" when id.Length>0=>Veilkeeper.Path(id,"return-to-life"),
            "accept" or "decline" or "cancel" when id.Length>0=>"/api/game/revival/offers/"+Uri.EscapeDataString(id)+"/"+action,
            _=>throw new ArgumentException("Unknown recovery action or missing target.",nameof(action))
        };
        var body=new JsonObject{["clientActionId"]=Guid.NewGuid().ToString()};
        if(action=="class_offer")body["method"]="class_ability";
        return api.PostAsync(path,body,ct);
    }
    internal static Task<JsonNode> LanternAsync(GameApi api,string id,string action,CancellationToken ct)=>
        api.PostAsync(Veilkeeper.Path(id,"lantern"),new{action},ct);
}
