using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

internal static class SessionEndTests
{
    internal static void CheckCasts(Action<bool,string> check){
        var grouped=new CastFeedback();
        JsonNode Hit(string source,string action,string target,int amount)=>new JsonObject{
            ["eventType"]="damage_resolved",["actorParticipantId"]=source,["abilityId"]="fire",["targetParticipantId"]=target,
            ["payload"]=new JsonObject{["amount"]=amount,["actionId"]=action}};
        JsonNode[] batch=[Hit("a","one","t1",11),Hit("a","one","t2",21),Hit("b","one","t1",5),Hit("a","two","t1",13)];
        var results=batch.Select(e=>grouped.Present(e,batch)).Where(e=>e!=null).ToArray();
        check(results.Length==3&&results[0].At("payload").Int("amount")==32&&results[0].At("payload").Int("feedbackTargets")==2,
            "multi-target totals keep separate casters and actions");
        check(batch[0].At("payload").Int("amount")==11&&grouped.Present(batch[1],batch)==null,"grouping leaves damage events intact and rejects repeat text");
        var tick=batch[0].DeepClone();tick["eventType"]="periodic_damage";tick["occurredAt"]="time-one";
        var later=tick.DeepClone();later["occurredAt"]="time-two";
        check(grouped.Present(tick,[tick])!=null&&grouped.Present(later,[later])!=null,"independent periodic ticks remain visible");
    }
}

public sealed partial class MainWindow
{
    async Task CheckEndedSessionAsync(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants)
    {
        static void Check(bool ok,string name){if(!ok)throw new InvalidOperationException("Session end / "+name);}
        var saved=api;
        int logins=0;
        string reason="";
        var delayed=new TaskCompletionSource<HttpResponseMessage>();
        var status=HttpStatusCode.Unauthorized;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=request=>{
            var path=request.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login"){
                logins++;
                var token=SelfTest.Json("""{"accessToken":"test","refreshToken":"test","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}""");
                if(logins==3)token=SelfTest.Json("""{"accessToken":"test","refreshToken":"test","accessTokenExpiresAt":"2000-01-01T00:00:00Z","sessionId":"demo"}""");
                return Task.FromResult(token);
            }
            if(path=="/old")return delayed.Task;
            if(path=="/api/game/must-update")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("""{"error":"client_update_required"}""")});
            var error=new HttpResponseMessage(status){Content=new StringContent("{}")};
            if(reason!="")error.Headers.Add("X-IRLMMO-Session-End",reason);
            return Task.FromResult(error);
        }},"offline-end");
        async Task Request(string path){
            try{await client.GetAsync(path);}catch(ApiException){}
        }
        try{
            api=client;WatchSession(client);
            await client.LoginAsync("test@example.invalid","test");
            var old=Request("/old");
            await client.LoginAsync("test@example.invalid","test");
            delayed.SetResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            await old;
            foreach(var code in new[]{HttpStatusCode.Forbidden,HttpStatusCode.TooManyRequests,HttpStatusCode.ServiceUnavailable}){
                status=code;await Request("/api/game/characters");
            }
            Check(client.SignedIn&&sessionOverlay==null,"late failures and temporary errors");
            status=HttpStatusCode.Unauthorized;
            foreach(var test in new[]{("replaced_by_login_on_another_device","replacement"),("session_expired","timeout"),("","unknown")}){
                if(!client.SignedIn)await client.LoginAsync("test@example.invalid","test");
                int previous=logins;reason=test.Item1;
                AccountBackground();
                await Request("/api/auth/me");
                await Dispatcher.Yield(DispatcherPriority.Background);
                Check(!client.SignedIn&&sessionOverlay!=null&&!root.IsEnabled,"modal after "+test.Item2);
                render("smoke-session-"+test.Item2+".png",1440,900);
                var labels=descendants(sessionOverlay!).OfType<TextBlock>().Select(t=>t.Text);
                Check(labels.Contains("Session ended")&&labels.Contains(SessionEndMessage(reason)),"reason");
                var ok=descendants(sessionOverlay!).OfType<Button>().Single(b=>Equals(b.Tag,"ui.positive"));
                ok.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,ok));
                await Dispatcher.Yield(DispatcherPriority.Background);
                Check(root.IsEnabled&&sessionOverlay==null&&logins==previous&&descendants(root).OfType<Button>().Any(b=>b.Name=="LoginSubmit"),"manual login only");
            }
            render("smoke-session-login.png",1440,900);
            await client.LoginAsync("test@example.invalid","test");
            await Request("/api/game/must-update");
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(!client.SignedIn && sessionOverlay != null && !root.IsEnabled, "outdated session blocked");
            render("smoke-session-update.png",1440,900);
            var button = descendants(sessionOverlay!).OfType<Button>().Single(b=>Equals(b.Tag,"ui.positive"));
            Check(descendants(sessionOverlay!).OfType<TextBlock>().Any(t=>t.Text=="Update required")
                && (Equals(button.Content,"Exit") || descendants(button).OfType<TextBlock>().Any(t=>t.Text=="Exit")), "update exit only");
            await sessionCleanup;
            frame.Children.Remove(sessionOverlay!);
            sessionOverlay=null;
            root.IsEnabled=true;
        }finally{api=saved;if(saved!=null)WatchSession(saved);}
    }
}
