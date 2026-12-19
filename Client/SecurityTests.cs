using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckMfaRejection(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants)
    {
        var previous=api;
        int calls=0;
        var fake=new SelfTest.FakeHandler { Handle=request=>{
            calls++;
            if(request.RequestUri!.AbsolutePath!="/api/auth/login/mfa") throw new InvalidOperationException("Unexpected MFA request");
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized));
        }};
        using var client=new GameApi("https://test.invalid",fake,"offline-mfa");
        try
        {
            api=client;
            ShowMfa("challenge","",null,"rowan@example.invalid",DateTimeOffset.UtcNow.AddMinutes(2));
            var field=descendants(root).OfType<PasswordBox>().Single(x=>x.Name=="MfaCode");
            var submit=descendants(root).OfType<Button>().Single(x=>x.Name=="MfaVerify");
            var status=descendants(root).OfType<TextBlock>().Single(x=>x.Name=="MfaStatus");
            submit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(calls!=0 || !status.Text.Contains("Enter")) throw new InvalidOperationException("Empty MFA submission");
            root.Measure(new Size(850,560));root.Arrange(new Rect(0,0,850,560));root.UpdateLayout();
            field.Password="111111";
            submit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            for(int i=0;i<100&&!submit.IsEnabled;i++) await Task.Delay(10);
            if(calls!=1 || !submit.IsEnabled || field.Password.Length!=0 || status.Text.Split("HTTP 401").Length!=2 ||
               !status.Text.Contains("fresh code") || !status.Text.Contains("Back to sign in"))
                throw new InvalidOperationException("Bare MFA rejection needs one status, a clear retry and an empty code field.");
            var scroll=descendants(root).OfType<ScrollViewer>().First();
            scroll.ScrollToEnd();
            render("smoke-mfa-rejected.png",850,560);
            var footer=descendants(root).OfType<TextBlock>().Single(x=>x.Text=="Desktop "+UpdateCheck.Current);
            var top=status.TranslatePoint(new Point(),root).Y;
            var versionY=footer.TranslatePoint(new Point(),root).Y;
            if(top<0 || status.ActualHeight<30 || top+status.ActualHeight>versionY || versionY+footer.ActualHeight>560.5)
                throw new InvalidOperationException($"MFA status or version clipped at minimum size ({top}, {status.ActualHeight}, {versionY}).");
        }
        finally { api=previous; }
    }

    async Task CheckSecurity(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string note){if(!ok)throw new InvalidOperationException("Account security / "+note);}
        var saved=(api,assistantSession,assistantAccess,dungeonStaffSession,watchedApi);
        const string uri="otpauth://totp/IRLMMO%3APreview?secret=JBSWY3DPEHPK3PXP&issuer=IRLMMO";
        var fake=new SelfTest.FakeHandler();
        using var client=new GameApi("https://test.invalid",fake,"offline-security");
        bool reject=true,fail=true,remote=true,enabled=false,staff=false,verified=false,empty=false,fallback=true;
        string sid="local",access="first",last="",body="";
        var gate=new TaskCompletionSource<bool>();
        object Bundle()=>new{accessToken=access,refreshToken="refresh",userId="a",sessionId=sid,accessTokenExpiresAt="2099-01-01T00:00:00Z"};
        object Me()=>new{currentSessionId=sid,userId="a",displayName="Rowan",email="rowan@example.invalid",
            emailConfirmed=true,authenticatorEnabled=enabled,isPrivileged=staff,currentSessionMfaSatisfied=verified,recoveryCodesRemaining=10};
        static HttpResponseMessage Ok(object value)=>SelfTest.Json(JsonSerializer.Serialize(value));
        int unexpected=0,requests=0;
        fake.Handle=async request=>{
            requests++;last=request.Method+" "+request.RequestUri!.AbsolutePath;
            body=request.Content==null?"":await request.Content.ReadAsStringAsync();
            if(last=="POST /api/auth/login")return Ok(Bundle());
            if(request.Headers.Authorization?.Parameter!=access)unexpected++;
            switch(last){
                case "GET /api/auth/me":
                    await gate.Task;
                    if(fail)throw new HttpRequestException("Offline");
                    return Ok(Me());
                case "GET /api/auth/sessions":
                    object Device(string sessionId,string deviceName,bool isRevoked=false)=>new{sessionId,deviceName,isRevoked,isCurrent=sessionId==sid,
                        lastUsedAt="2026-12-01T09:30:00Z",expiresAt="2027-01-01T09:30:00Z",mfaSatisfied=verified};
                    var rows=new List<object>();
                    if(!empty){
                        if(remote)rows.Add(Device("other","Android"));
                        rows.Add(Device(sid,"IRLMMO Windows"));
                        rows.Add(Device("old","Old phone",true));
                        for(int i=0;i<6;i++)rows.Add(Device("old-"+i,"Previous tablet "+(i+1),true));
                    }
                    return Ok(new{sessions=rows});
                case "DELETE /api/auth/sessions/other":remote=false;return Ok(new{});
                case "DELETE /api/auth/sessions/local":
                case "POST /api/auth/logout":
                case "POST /api/auth/logout-all":
                case "POST /api/auth/password/change":return Ok(new{});
                case "POST /api/auth/mfa/authenticator/setup":
                    return Ok(new{authenticatorUri=fallback?"":uri,sharedKey="JBSWY3DPEHPK3PXP",formattedSharedKey="JBSW Y3DP EHPK 3PXP"});
                case "POST /api/auth/mfa/authenticator/confirm":
                case "POST /api/auth/mfa/recovery-codes/regenerate":
                    if(!enabled){enabled=verified=true;access=sid="replaced";}
                    return Ok(new{replacementSession=Bundle(),message="Authenticator MFA enabled. Save the recovery codes now. They are only shown once.",recoveryCodes=Enumerable.Range(1,10).Select(i=>"DEMO-CODE-"+i)});
                case "POST /api/auth/mfa/step-up":
                    if(reject)return new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest){Content=new StringContent("""{"error":"invalid_authenticator_code"}""")};
                    verified=true;access="verified";return Ok(Bundle());
                case "POST /api/auth/mfa/authenticator/disable":return Ok(new{status="disabled"});
                default:unexpected++;throw new InvalidOperationException(last);
            }
        };
        IEnumerable<T> All<T>()=>descendants(root).OfType<T>();
        IEnumerable<Button> Buttons(string tag)=>All<Button>().Where(b=>Equals(b.Tag,tag));
        void Layout(){root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();}
        void Capture(string name)=>render("smoke-security-"+name+".png",1440,900);
        async Task Press(string tag,int index=0,bool wait=true){
            Layout();var button=Buttons(tag).ElementAtOrDefault(index);
            Check(button?.IsEnabled==true,"missing or disabled "+tag+" after "+last);
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,button));
            if(wait)await Ready();
        }
        async Task Ready(){
            for(int i=0;i<200&&security?.Busy==true;i++)await Task.Delay(10);
            Layout();Check(security?.Busy!=true,"request timed out");
        }
        Task Tap(string action,int index=0)=>Press("security."+action,index);
        Task Yes()=>Press("ui.positive");
        Task Cancel()=>Press("ui.negative");
        void Password(int i=0,string value="preview-password")=>All<PasswordBox>().ElementAt(i).Password=value;
        void Code()=>All<TextBox>().Single(t=>t.IsEnabled&&t.Visibility==Visibility.Visible&&System.Windows.Automation.AutomationProperties.GetName(t).Contains("code")).Text="123456";
        void SignedOut()=>Check(!client.SignedIn&&security==null&&All<Button>().Any(b=>b.Name=="LoginSubmit"),"return to manual sign in");
        async Task Home(bool wait=true){
            sid="local";await client.LoginAsync("fixture","fixture");
            ShowGameHome(JsonSerializer.SerializeToNode(Me())!,new JsonObject());
            await Press("account.do.security",wait:wait);
        }
        try{
            api=client;WatchSession(client);
            await Home(false);Capture("loading");gate.SetResult(true);await Ready();Capture("retry");
            fail=false;await Tap("Retry");Capture("account");
            int before=requests;
            Check(!Buttons("security.Revoke").Any()&&Buttons("security.Change").Any(),"separate security actions");
            await Tap("DevicesTab");Capture("devices");
            Check(Buttons("security.Revoke").Count()==2&&Equals(Buttons("security.Revoke").First().Content,"Revoke this session"),"current first");
            Check(!All<TextBlock>().Any(t=>t.Text=="Old phone"),"history initially collapsed");
            await Tap("History");
            Layout();Capture("history");
            var scroll=All<ScrollViewer>().First();
            Check(scroll.VerticalOffset>0&&Buttons("security.Back").Single().IsEnabled,"show history without losing navigation");
            Check(All<TextBlock>().Any(t=>t.Text=="Old phone")&&Buttons("security.Revoke").Count()==2,"revoked device must not have an action");
            await Tap("History");Check(requests==before,"switching views should not contact server");
            await Tap("Revoke",1);Capture("revoke");await Cancel();Check(remote,"cancel revoke");
            await Tap("Revoke",1);await Yes();Check(!remote&&Buttons("security.Revoke").Count()==1,"remote session refresh");
            empty=true;await Tap("Refresh");Capture("empty");empty=false;await Tap("Refresh");await Tap("SecurityTab");
            await Tap("Enable");await Yes();Capture("setup");Password();await Yes();Capture("manual");await Cancel();
            fallback=false;await Tap("Enable");Password();await Yes();Capture("enroll");
            Check(All<Image>().Any(i=>i.Source is System.Windows.Media.Imaging.BitmapSource b&&b.PixelWidth==248),"local QR");
            Password();Code();await Yes();Capture("codes");Check(client.SessionId=="replaced","MFA replacement session");
            await Yes();Capture("enabled");
            verified=false;await Tap("DevicesTab");await Tap("Refresh");await Tap("SecurityTab");await Tap("Verify");Capture("verify");Code();await Yes();
            Check(client.SignedIn&&All<TextBlock>().Any(t=>t.Text.Contains("not accepted")),"invalid code preserves the session");
            reject=false;await Tap("Retry");await Tap("Verify");Code();await Yes();
            Check(verified&&!Buttons("security.Verify").Any()&&client.SessionId=="replaced","session verification");
            await Tap("Regenerate");Capture("regenerate");Password();Code();await Yes();await Yes();
            staff=true;await Tap("DevicesTab");await Tap("Refresh");await Tap("SecurityTab");Capture("required");
            Check(!Buttons("security.Disable").Any()&&!Buttons("security.Verify").Any(),"privileged MFA restrictions");
            staff=false;await Tap("DevicesTab");await Tap("Refresh");await Tap("SecurityTab");await Tap("Back");await Press("account.do.security");
            await Tap("Disable");Capture("disable");Password();Code();await Yes();SignedOut();
            enabled=verified=false;await Home();await Tap("Change");Password();Password(1,"a-new-password");Password(2,"incorrect");
            await Yes();Capture("password");Check(client.SignedIn&&!last.Contains("/change"),"confirmation mismatch");
            Password(2,"a-new-password");await Yes();SignedOut();
            Check(last.EndsWith("/password/change")&&JsonNode.Parse(body).Str("newPassword")=="a-new-password","change password");
            await Home();await Tap("DevicesTab");await Tap("LogoutAll");Capture("logout-all");await Cancel();Check(client.SignedIn,"cancel logout");
            await Tap("LogoutAll");await Yes();SignedOut();Check(last.EndsWith("/logout-all"),"all sessions");
            await Home();await Tap("DevicesTab");await Tap("Revoke");await Yes();SignedOut();Check(last=="DELETE /api/auth/sessions/local","revoke local");
            await Home();await Tap("Logout");SignedOut();Check(last.EndsWith("/logout")&&unexpected==0,"sign out or unexpected token/request");
        }finally{
            security?.Close();client.SessionEnded-=NotifySessionEnded;
            (api,assistantSession,assistantAccess,dungeonStaffSession,_)=saved;
            watchedApi=null;if(saved.watchedApi!=null)WatchSession(saved.watchedApi);
        }
    }
}
