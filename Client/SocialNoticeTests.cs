using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckNotices(Action<string,int,int> render){
        if(!preview)throw new InvalidOperationException("Offline only");
        var oldApi=api;var oldSocial=socialState;var oldGuild=guildState;var oldParty=partyState;
        var posts=new List<string>();
        using var mock=MockMerc((path,body)=>{posts.Add(path);return new JsonObject();});
        static void Check(bool ok,string message){
            if(!ok)throw new InvalidOperationException("Social notification / "+message);
        }
        void Capture(string name)=>render("smoke-notice-"+name+".png",1440,900);
        void Click(string tag){
            LayoutMerc();
            MercButtons(socialPopup!).Single(b=>Equals(b.Tag,"ui."+tag)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        JsonObject Notice(string id,string type)=>new(){["notificationId"]=id,["notificationType"]=type,
            ["actorDisplayName"]="Morgan",["expiresAt"]=DateTimeOffset.UtcNow.AddDays(90).ToString("O")};
        void Show(params JsonNode[] items){
            socialState=new JsonObject{["notifications"]=new JsonArray(items.Select(n=>n.DeepClone()).ToArray())};
            UpdateSocialNotice();LayoutMerc();
        }
        try{
            await mock.LoginAsync("fixture@example.invalid","fixture");api=mock;
            var stale=Notice("stale","party_leadership_transferred");stale["entityId"]="former";
            var read=Notice("read","friendship_accepted");read["isRead"]=true;
            var expired=Notice("expired","party_invite_received");expired["expiresAt"]="2020-01-01T00:00:00Z";
            Show(Notice("ended","party_disbanded"),Notice("bad",""),stale,read,expired);
            UpdateSocialNotice();
            Check(displayedNotice==null&&posts.Count==2&&posts.Contains("/api/game/social/notifications/ended/read")&&
                posts.Contains("/api/game/social/notifications/stale/dismiss"),"disband and obsolete leadership are silent once");
            var accepted=Notice("accepted","friendship_accepted");
            Show(accepted);Capture("friend");
            Check(displayedNotice?.Title=="Friendship accepted"&&displayedNotice.Message.Contains("Morgan")&&socialClock?.Text=="","wire fields and retention");
            Click("dismiss");Show(accepted);
            Check(displayedNotice==null&&posts.Last().EndsWith("/accepted/read"),"dismiss marks read without reappearing");
            var removed=Notice("removed","party_member_removed");
            Show(removed,Notice("safety","moderation_notice"));Capture("safety");
            Check(displayedNotice?.Title=="Moderation update","safety goes first");
            Click("dismiss");UpdateSocialNotice();Capture("party");
            Check(displayedNotice?.Title=="Removed from party"&&socialClock?.Text=="","party notice");
            Click("primary");Check(socialScene=="Party roster"&&posts.Last().EndsWith("/removed/read"),"view party route");ClosePanel("Social");
            var role=Notice("role","guild_role_changed");role["payload"]=new JsonObject{["role"]="officer"};
            Show(role);Capture("guild");Check(displayedNotice?.Title=="Officer","role payload");Click("dismiss");
            var other=Notice("other","server_announcement");other["payload"]=new JsonObject{["title"]="Town fair",["message"]="Meet at the Tavern."};
            Show(other);Capture("system");Check(displayedNotice?.Title=="Town fair"&&socialClock?.Text=="","system message");Click("dismiss");
            var offer=Notice("invite","party_invite_received");offer["payload"]=new JsonObject{["inviteId"]="group"};
            offer["expiresAt"]=DateTimeOffset.UtcNow.AddSeconds(100).ToString("O");
            Show(offer);Check(displayedNotice==null,"no stale invitation");
            partyState=new JsonObject{["incomingInvites"]=new JsonArray(new JsonObject{["inviteId"]="group",["inviterDisplayName"]="Morgan"})};
            Show(offer);Capture("invite");Check(socialClock!.Text.EndsWith("s REMAINING")&&displayedNotice?.Decline!=null,"timed invite");
            Click("dismiss");UpdateSocialNotice();Check(displayedNotice==null&&posts.Last().EndsWith("/invite/read"),"later keeps invite in roster");
            var guild=Notice("guild","guild_invite_received");guild["entityId"]="guild-offer";
            guild["expiresAt"]=DateTimeOffset.UtcNow.AddDays(6.5).ToString("O");
            guildState=new JsonObject{["incomingInvites"]=new JsonArray(new JsonObject{["inviteId"]="guild-offer",["guildTag"]="FOX",["guildName"]="Foxes",["inviterDisplayName"]="Morgan"})};
            Show(guild);Capture("guild-invite");Check(socialClock!.Text.StartsWith("6d ")&&displayedNotice?.Title=="[FOX] Foxes","long invitation deadline");
            Click("dismiss");Show(Notice("gone","guild_disbanded"));Capture("closed");Check(displayedNotice?.Primary=="","no misleading open action");Click("dismiss");
        }finally{
            ClearSocialNotice();dismissedNotices.Clear();api=oldApi;socialState=oldSocial;partyState=oldParty;guildState=oldGuild;
        }
    }
}
