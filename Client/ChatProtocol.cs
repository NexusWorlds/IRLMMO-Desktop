using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

internal sealed record TellAddress(string Name,string? Conversation=null,string? Character=null,string? Code=null,string? Exact=null)
{
    internal static TellAddress From(JsonNode n)=>new(n.Str("counterpartDisplayName",n.Str("displayName")),n.Str("conversationId"),n.Str("counterpartCharacterId",n.Str("characterId")),n.Str("socialCode"));
    internal JsonObject Body(){
        static string? Clean(string? s)=>string.IsNullOrWhiteSpace(s)?null:s.Trim();
        var thread=Clean(Conversation);
        var id=thread==null?Clean(Character):null;
        var code=thread==null&&id==null?Clean(Code)?.ToUpperInvariant():null;
        var exact=thread==null&&id==null&&code==null?Clean(Exact):null;
        if(thread==null&&id==null&&code==null&&exact==null)throw new InvalidOperationException("Choose a Tell recipient.");
        return new(){["conversationId"]=thread,["targetCharacterId"]=id,["targetSocialCode"]=code,["targetExactName"]=exact};
    }
}
internal sealed record ChatPost(string Channel,string Text,TellAddress? Target)
{
    internal static ChatPost Parse(string raw,string channel,TellAddress? selected,TellAddress? reply){
        var text=raw.ReplaceLineEndings("\n").Trim();
        var parts=text.Split(' ',2);var remainder=parts.Length==2?parts[1].Trim():"";
        switch(parts[0].ToLowerInvariant()){
            case "/s":case "/say":case "/local":channel="local";text=remainder;break;
            case "/tavern":channel="tavern";text=remainder;break;
            case "/r":case "/reply":channel="tell";selected=reply??throw new InvalidOperationException("No Tell to reply to.");text=remainder;break;
            case "/tell":case "/w":case "/whisper":
                bool quoted=remainder.StartsWith('"');int end=quoted?remainder.IndexOf('"',1):remainder.IndexOf(' ');
                if(end<=(quoted?1:0))throw new InvalidOperationException("Use /tell \"Exact Name\" message or /tell SocialCode message.");
                var token=remainder[(quoted?1:0)..end].Trim();
                selected=Regex.IsMatch(token,"^[A-HJ-NP-Z2-9]{8}$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)?new(token,Code:token):new(token,Exact:token);
                channel="tell";text=remainder[(end+1)..].Trim();break;
            default:if(text.StartsWith('/'))throw new InvalidOperationException("Unknown command. Use /say, /tell or /reply.");break;
        }
        if(text.Length==0||text.Count(c=>c=='\n')>=4||text.EnumerateRunes().Count()>280)throw new InvalidOperationException("Enter a message of up to 280 characters and four lines.");
        if(channel=="tell"&&selected==null)throw new InvalidOperationException("Choose a Tell recipient or use /tell.");
        return new(channel,text,channel=="tell"?selected:null);
    }
    internal Task<JsonNode> Send(GameApi api,CancellationToken ct){
        var body=Target?.Body()??new JsonObject();
        body["clientMessageId"]=Guid.NewGuid().ToString();body["text"]=Text;
        if(Channel is not ("party" or "tell"))body["channel"]=Channel;
        return api.PostAsync(Channel switch{"party"=>"/api/game/party/chat","tell"=>"/api/game/chat/tell/messages",_=>"/api/game/chat/messages"},body,ct);
    }
}
internal sealed record ChatLine(string Channel,string Id,string Sender,string Name,string Text,DateTimeOffset At,DateTimeOffset? Expiry,string Conversation,bool Removed,bool Event)
{
    internal static ChatLine Read(JsonNode n,string channel)=>new(channel,n.Str("messageId"),n.Str("senderCharacterId"),n.Str("senderDisplayName"),n.Str("text"),
        Veilkeeper.Date(n,"createdAt")??DateTimeOffset.UtcNow,Veilkeeper.Date(n,"expiresAt"),n.Str("conversationId"),n.Str("status")=="removed",n.Str("presentation")=="guild_event");
}
internal static class ChatProtocol
{
    internal static readonly Dictionary<string,(string Title,string Ink)> Channels=new(){
        ["party"]=("Party","#74B9FF"),["local"]=("Local / Say","#F5F7FA"),["guild"]=("Guild","#7ED957"),["tavern"]=("Tavern","#EDBB7E"),
        ["regional"]=("Regional","#C7A6FF"),["global"]=("Global","#D58CFF"),["tell"]=("Tell","#58D6C7"),["system"]=("System / Status","#FFD166")};
    internal static JsonNode Accepted(JsonNode response,string channel){
        var data=channel=="tell"?response.At("result")??response:response;
        if(data.At("message") is not JsonObject accepted||accepted.Str("messageId")=="")
            throw new InvalidOperationException(response.Str("message","Message could not be confirmed."));
        return data;
    }
    internal static string[] Available(JsonNode? response,bool party){
        var caps=response.At("capabilities")??response;
        return Channels.Keys.Where(k=>k switch{
        "system"=>false,"party"=>party,"global"=>caps.Bool("globalAvailable")&&caps.Bool("globalOptedIn"),_=>caps.Bool(k+"Available",k is "local" or "regional")}).ToArray();
    }
    static readonly Regex words=new(@"(?<![\p{L}\p{N}])(?:fuck|shit|bitch|asshole|cunt)(?![\p{L}\p{N}])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string Filter(string text,bool enabled)=>enabled?words.Replace(text,m=>new string('•',m.Length)):text;
    internal static async Task<HubConnection> Connect(GameApi api,Action<string,JsonNode> receive,CancellationToken ct){
        var hub=new HubConnectionBuilder().WithUrl(api.Resolve("/realtime/chat"),o=>o.AccessTokenProvider=async()=>await api.TokenAsync()).Build();
        foreach(var key in new[]{"PartyStateChanged","PartyMessageReceived","PartyChatStateChanged","ChatMessageReceived","ChatMessageStateChanged","TellMessageReceived","TellUnreadChanged","ChatConnected"})
            hub.On<JsonNode>(key,n=>receive(key,n));
        try{await hub.StartAsync(ct);return hub;}catch{await hub.DisposeAsync();throw;}
    }
}
