using System.Net.Http;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;
namespace IRLMMO.Desktop;

internal static class SocialApi
{
    internal static JsonNode Snapshot(JsonNode response)=>response.At("snapshot")??response;
    internal static JsonObject Target(string? code,string? characterId){
        if(string.IsNullOrWhiteSpace(code)&&string.IsNullOrWhiteSpace(characterId))throw new InvalidOperationException("Select a player or enter a social code.");
        return new(){["targetSocialCode"]=string.IsNullOrWhiteSpace(code)?null:code.Trim().ToUpperInvariant(),["targetCharacterId"]=string.IsNullOrWhiteSpace(characterId)?null:characterId,["clientActionId"]=Guid.NewGuid().ToString()};
    }
    internal static GameplayRequest Invite(string? code,string? characterId)=>new(HttpMethod.Post,"/api/game/party/invites",Target(code,characterId));
    internal static GameplayRequest Friend(string? code,string? characterId)=>new(HttpMethod.Post,"/api/game/social/friend-requests",Target(code,characterId));
    internal static GameplayRequest Party(string action,string? id=null)=>action switch{
        "create"=>new(HttpMethod.Post,"/api/game/party",new{clientActionId=Guid.NewGuid().ToString()}),
        "leave" or "disband"=>new(HttpMethod.Post,"/api/game/party/"+action,new{}),
        "accept" or "decline" or "cancel"=>new(HttpMethod.Post,"/api/game/party/invites/"+Escape(id)+"/"+action,new{}),
        "kick" or "promote"=>new(HttpMethod.Post,"/api/game/party/members/"+Escape(id)+"/"+action,new{}),
        _=>throw new ArgumentException("Unknown party action")};
    internal static GameplayRequest FriendRequest(string action,string id)=>action is "accept" or "decline"?new(HttpMethod.Post,"/api/game/social/friend-requests/"+Escape(id)+"/"+action,new{}):throw new ArgumentException("Unknown friend request action");
    internal static GameplayRequest RemoveFriend(string code)=>new(HttpMethod.Delete,"/api/game/social/friends/"+Escape(code.Trim().ToUpperInvariant()),new{});
    private static string Escape(string? value)=>string.IsNullOrWhiteSpace(value)?throw new InvalidOperationException("Missing server identity."):Uri.EscapeDataString(value);
    internal static async Task<HubConnection> Connect(GameApi api,Action<string,JsonNode> changed,CancellationToken ct){
        var hub=new HubConnectionBuilder().WithUrl(api.Resolve("/realtime/social"),o=>o.AccessTokenProvider=async()=>await api.TokenAsync()).Build();
        foreach(var name in new[]{"SocialStateChanged","SocialNotificationCreated","SocialConnected","PartyStateChanged","GuildStateChanged","TradeInvitationReceived","TradeSessionUpdated","TradeSessionClosed","TradeCapabilityChanged","WorldBossLobbyChanged","WorldBossReadyCheck","DungeonEntranceReadinessChanged","DungeonAdmissionStarted","DungeonProgressionChanged"})hub.On<JsonNode>(name,n=>changed(name,n));
        try{await hub.StartAsync(ct);return hub;}catch{await hub.DisposeAsync();throw;}
    }
}

