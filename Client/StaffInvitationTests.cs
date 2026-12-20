using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckStaffInvitation(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        var saved=(api,assistantSession,assistantAccess,watchedApi);
        void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException("Invitation: "+reason);}
        bool enrolled=false,loggedOut=false;
        int accepts=0,checks=0,rosters=0;
        var invitation=new{id="invite",role="administrator",roleDisplayName="Administrator"};
        object Bundle(string token)=>new{userId="owner",sessionId="session",accessToken=token,refreshToken="fixture",accessTokenExpiresAt="2099-01-01T00:00:00Z",mfaSatisfied=true};
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            var body=request.Content==null?null:JsonNode.Parse(await request.Content.ReadAsStringAsync());
            var path=request.RequestUri!.AbsolutePath;
            System.Net.Http.HttpResponseMessage Ok(object obj)=>SelfTest.Json(JsonSerializer.Serialize(obj));
            switch(path){
                case "/api/auth/login":return Ok(Bundle("before"));
                case "/api/auth/me":return Ok(new{emailConfirmed=true,staffInvitation=invitation,authenticatorEnabled=enrolled});
                case "/api/game/characters":rosters++;return Ok(new{characters=Array.Empty<object>()});
                case "/api/auth/staff-invite/check":
                    checks++;
                    Check(body.Str("inviteCode")=="fixture"&&body.Str("currentPassword")== (enrolled?"":"example"),"check credentials");
                    if(enrolled)return Ok(new{invitation});
                    return Ok(new{invitation,enrollmentTicket="ticket",setup=new{sharedKey="JBSWY3DPEHPK3PXP",formattedSharedKey="JBSW Y3DP EHPK 3PXP",
                        authenticatorUri="otpauth://totp/IRLMMO%3APreview?secret=JBSWY3DPEHPK3PXP&issuer=IRLMMO"}});
                case "/api/auth/staff-invite/accept":
                    accepts++;
                    Check(body.Str("mobileStaffLaunchKey").Length==64&&body.Str("inviteCode")=="fixture"&&
                        body.Str("enrollmentTicket")== (enrolled?"":"ticket")&&body.Str("currentPassword")== (enrolled?"":"example"),"accept contract");
                    if(body.Str("code")!="123456"){
                        var invalid=Ok(new{error="invalid_authenticator_code",message="Use a fresh code."});
                        invalid.StatusCode=System.Net.HttpStatusCode.BadRequest;
                        return invalid;
                    }
                    return Ok(new{replacementSession=Bundle("after"),authenticatorEnabled=true,recoveryCodes=enrolled?Array.Empty<string>():new[]{"fixture-alpha","fixture-beta"}});
                case "/api/auth/logout":loggedOut=request.Headers.Authorization?.Parameter=="after";return Ok(new{});
                default:throw new InvalidOperationException(path);
            }
        }},"offline-invitation");
        IEnumerable<T> All<T>()=>descendants(root).OfType<T>();
        void Capture(string name)=>render("smoke-staff-invite"+name+".png",1440,900);
        async Task Click(string tag="ui.positive"){
            root.UpdateLayout();
            var b=All<Button>().Single(x=>Equals(x.Tag,tag));
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
            for(int i=0;i<200&&security?.Busy==true;i++)await Task.Delay(10);
            root.UpdateLayout();
            Check(security?.Busy!=true,"timed out");
        }
        async Task Start(){
            await client.LoginAsync("fixture","fixture");
            await ShowGameHomeAsync(afterLogin:true);
            root.UpdateLayout();
            Check(security!=null,"login gate");
        }
        try{
            api=client;WatchSession(client);
            await Start();Capture("");
            await Click();Check(checks==0,"empty code");
            await Click("ui.negative");
            Check(security==null&&rosters==1&&accepts==0,"skip");
            await Start();
            All<TextBox>().Single(t=>t.IsEnabled&&System.Windows.Automation.AutomationProperties.GetName(t).Contains("code")).Text="fixture";
            All<PasswordBox>().Single().Password="example";
            await Click();Capture("-setup");
            var code=All<TextBox>().Single(t=>t.IsEnabled&&System.Windows.Automation.AutomationProperties.GetName(t).Contains("code"));
            code.Text="12";await Click();Check(accepts==0,"six digits");
            code.Text="000000";await Click();
            Check(accepts==1&&code.Text==""&&All<TextBlock>().Any(t=>t.Text=="Use a fresh code."),"bad OTP retry");
            code.Text="123456";await Click();Capture("-codes");
            Check(All<TextBlock>().Any(t=>t.Text.Contains("fixture-beta"))&&await client.TokenAsync()=="after","recovery and rotation");
            await Click();Check(loggedOut&&!client.SignedIn,"end temporary session");
            enrolled=true;
            await Start();
            Check(!All<PasswordBox>().Any(),"already enrolled");
            All<TextBox>().Single(t=>t.IsEnabled&&System.Windows.Automation.AutomationProperties.GetName(t).Contains("code")).Text="fixture";
            await Click();Capture("-verify");
            await Click("ui.negative");
            All<TextBox>().Single(t=>t.IsEnabled&&System.Windows.Automation.AutomationProperties.GetName(t).Contains("code")).Text="fixture";
            await Click();All<TextBox>().Single(t=>t.IsEnabled&&System.Windows.Automation.AutomationProperties.GetName(t).Contains("code")).Text="123456";
            await Click();Check(accepts==3&&checks==3&&!All<TextBlock>().Any(t=>t.Text.Contains("fixture-beta")),"existing authenticator");
            await Click();
        }finally{
            security?.Close();client.SessionEnded-=NotifySessionEnded;
            (api,assistantSession,assistantAccess,_)=saved;
            watchedApi=null;if(saved.watchedApi!=null)WatchSession(saved.watchedApi);
        }
    }
}
