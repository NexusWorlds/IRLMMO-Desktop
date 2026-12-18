using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    AccountSecurity? security;

    void OpenSecurity(JsonNode account,JsonNode roster){
        if(api is not {SignedIn:true}||security!=null)return;
        security=new AccountSecurity(this,api,account,roster);
        security.Load();
    }
    sealed partial class AccountSecurity(MainWindow host,GameApi api,JsonNode initial,JsonNode roster)
    {
        const string Doc="AccountPrompts.editor.json";
        readonly string owner=api.UserId;
        JsonNode account=initial;
        Action? dismiss;
        Action? clearFields;
        bool protectedWindow;
        internal bool Busy {get;private set;}
        bool Current=>host.security==this&&host.api==api&&api.SignedIn&&api.UserId==owner&&!host.closing;
        CancellationToken Token=>host.appLifetime.Token;
        SharedUi Screen(string id)=>new(host.catalog,Doc,"Phone",Node(id).Str("when"));
        JsonNode Node(string id)=>host.catalog.Node(Doc,id)!;
        [DllImport("user32.dll")]
        static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
        void Protect(bool value){
            if(protectedWindow==value||api.IsOfflineFixture)return;
            var handle=new WindowInteropHelper(host).Handle;
            if(handle!=IntPtr.Zero&&SetWindowDisplayAffinity(handle,value?0x11u:0u))protectedWindow=value;
        }
        void Clear(){
            clearFields?.Invoke();clearFields=null;dismiss=null;
            host.ClearView();
        }
        internal void Close(){
            if(host.security!=this)return;
            Clear();Protect(false);host.security=null;
        }
        void Back(){
            if(!Current||Busy)return;
            Close();
            host.ShowGameHome(account,roster);
        }
        internal void Escape(){if(!Busy)(dismiss??Back)();}
        void Login(string message){
            Close();api.ClearSession();
            host.assistantSession=host.dungeonStaffSession="";
            host.character=host.sheet=null;
            string notice=host.ForgetSavedSignIn();
            _=host.ShowLoginAsync(false,(message+" "+notice).Trim());
        }
        void Run(string message,Func<Task> action){
            if(!Current||Busy)return;
            Busy=true;Protect(true);Page(message);
            _=Execute();
            async Task Execute(){
                try{await action();}
                catch(Exception ex){
                    if(Current)Page(error:ex switch{
                        ApiException {Code:"invalid_authenticator_code"}=>"The code was not accepted. Return to account security and try again with a fresh code.",
                        ApiException {Status:System.Net.HttpStatusCode.Unauthorized}=>"Your credentials could not be verified. Check your current password and try again.",
                        ApiException {Code:"authenticator_already_enabled"}=>"An authenticator is already enabled. Reload your account to see its status.",
                        ApiException e=>e.Message,
                        _=>"The request could not be confirmed. Reload your account before trying again."
                    });
                }finally{Busy=false;}
            }
        }
        internal void Load(string? notice=null)=>Run("Loading account security.",()=>Read(notice));
        async Task Read(string? notice=null){
            var me=await api.GetAsync("/api/auth/me",Token);
            if(!Current)return;
            if(me.Str("currentSessionId")!=api.SessionId||me.Str("userId",owner)!=owner)
                throw new InvalidOperationException("Account changed.");
            var sessions=await api.GetAsync("/api/auth/sessions",Token);
            if(!Current)return;
            account=me;
            host.assistantSession=api.SessionId;host.assistantAccess=AssistantAccess.From(me,api.SessionId);
            host.dungeonStaffSession=VerifiedDungeonStaff(me,api.SessionId)?api.SessionId:"";
            Page(sessions:sessions,notice:notice);
        }
        bool devicesTab,showHistory;
        static string Date(JsonNode device,string key)=>DateTimeOffset.TryParse(device.Str(key),out var stamp)?stamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm"):"-";
        void Page(string? loading=null,string? error=null,JsonNode? sessions=null,string? notice=null,bool revealHistory=false){
            Clear();
            const string id="securityPage";
            var ui=Screen(id);
            var frame=ui.Box(Node(id),PhoneW,PhoneH)!.Value;
            var body=ui.Box(Node("secBody"),frame.Width,frame.Height)!.Value;
            var shown=new HashSet<string>{"secTitle","secBody"};
            void Add(string key,string? value=null,Action? action=null){
                shown.Add(key);
                if(value!=null)ui.Values[key]=value;
                if(action!=null)ui.Actions[key]=action;
            }
            void Select(bool devices){
                if(!Current||Busy||devicesTab==devices)return;
                devicesTab=devices;
                Page(sessions:sessions);
            }
            var all=sessions.Rows("sessions").ToArray();
            bool Local(JsonNode d)=>d.Bool("isCurrent")||d.Str("sessionId")==api.SessionId;
            var active=all.Where(d=>!d.Bool("isRevoked")).OrderByDescending(Local).ToArray();
            var history=all.Where(d=>d.Bool("isRevoked")).ToArray();
            if(loading==null)Add("secBack",action:Back);
            if(loading!=null)Add("secBusy",loading);
            else if(error!=null){
                Add("secError",error);Add("secRetry",action:()=>Load());
            }else{
                Add("secSecurityTab",action:()=>Select(false));
                Add("secDevicesTab",$"Devices ({active.Length})",()=>Select(true));
                ui.Selected.Add(devicesTab?"secDevicesTab":"secSecurityTab");
                if(!string.IsNullOrWhiteSpace(notice))Add("secNotice",notice);
                if(devicesTab){
                    Add("secDevicesHeading");
                    Add("secRefresh",action:()=>Load());
                    if(active.Length==0)Add("secEmpty");
                    if(history.Length>0)Add("secHistory",showHistory?"Hide revoked sessions":$"Show revoked sessions ({history.Length})",()=>{
                        showHistory=!showHistory;Page(sessions:sessions,revealHistory:true);
                    });
                    Add("secLogoutAll",action:()=>Confirm("ui733","Every refresh session will be revoked, including this device.",
                        ()=>Run("Revoking all sessions.",async()=>{
                            await api.PostAsync("/api/auth/logout-all",new{},Token);
                            if(Current)Login("All sessions were revoked.");
                        })));
                }else{
                    bool mfa=account.Bool("authenticatorEnabled"),privileged=account.Bool("isPrivileged"),verified=account.Bool("currentSessionMfaSatisfied");
                    Add("secProfile");Add("secIdentity",account.Str("displayName"));Add("secEmail",account.Str("email"));
                    Add("secEmailStatus",account.Bool("emailConfirmed")?"Email verified":"Unverified");
                    if(account.Bool("emailConfirmed"))ui.Selected.Add("secEmailStatus");
                    Add("secMfa");Add("secMfaStatus",mfa?"Enabled":"Off");
                    if(!mfa){
                        Add("secHelp",!account.Bool("emailConfirmed")?"Verify your email before setting up an authenticator.":
                            privileged?"Staff accounts require an authenticator to sign in.":null);
                        Add("secEnable",action:()=>Form("ui698"));
                    }else{
                        ui.Selected.Add("secMfaStatus");
                        Add("secState",$"{(verified?"Session verified":"Session unverified")}   ·   {account.Int("recoveryCodesRemaining")} recovery codes left");
                        if(!privileged&&!verified)Add("secVerify",action:()=>Form("ui799"));
                        Add("secRegenerate",action:()=>Form("ui710"));
                        if(privileged)Add("secRequired");
                        else Add("secDisable",action:()=>Form("ui684"));
                    }
                    Add("secDivider");Add("secPasswordHeading");
                    Add("secChange",action:()=>Form("ui608"));
                    Add("secLogout",action:()=>Run("Logging out.",async()=>{
                        string message="Logged out.";
                        try{await api.LogoutAsync();}catch{message="Signed out locally. The server could not confirm sign-out.";}
                        if(host.security==this&&host.api==api)Login(message);
                    }));
                }
            }
            var rows=new List<JsonNode>();
            bool Shown(JsonNode n)=>shown.Contains(n.Str("id"));
            foreach(var item in Node("secBody").Rows("children")){
                string key=item.Str("id");
                if(key=="secDevice"&&devicesTab&&sessions!=null){
                    foreach(var d in active)Device(d);
                }
                if(!Shown(item))continue;
                if(item.Str("kind")=="Text"&&!ui.Actions.ContainsKey(key))
                    ui.Heights[key]=Measure(item,ui.Values.GetValueOrDefault(key,item.Str("text")),body.Width);
                rows.Add(key=="secProfile"?FitCard(item,ui,"secIdentity","secEmail"):item);
                if(key=="secHistory"&&showHistory)foreach(var d in history)Device(d);
            }
            ui.Collections[id]=()=>Node(id).Rows("children").Where(Shown);
            ui.Collections["secBody"]=()=>rows;
            var background=host.catalog.Node("Account.editor.json","account45")!;
            var scene=new SharedUi(host.catalog,"Account.editor.json","Phone",background.Str("when"));
            var valley=scene.Render("account45",PhoneW,PhoneH);
            valley.Width=valley.Height=double.NaN;
            host.root.Children.Add(valley);
            host.MountAccountPage(ui.Render(id,frame.Width,frame.Height));
            if(revealHistory&&ui.Elements.TryGetValue("secHistory",out var toggle))
                ui.PageScroll?.ScrollToVerticalOffset(Canvas.GetTop(toggle));

            // Preserve editor spacing when long player or device names wrap.
            JsonNode FitCard(JsonNode original,SharedUi scope,string first,string second){
                var card=original.DeepClone();
                var b=ui.Box(card,body.Width,body.Height)!.Value;
                double extra=0;
                foreach(var child in card.Rows("children")){
                    var key=child.Str("id");
                    if(key!=first&&key!=second&&key!="secRevoke")continue;
                    child["y"]=child.Num("y")+extra;
                    if(key=="secRevoke")continue;
                    double height=Measure(child,scope.Values[key],b.Width);
                    extra+=height-child.Num("h");child["h"]=height;
                }
                card["h"]=b.Height+extra;
                return card;
            }
            void Device(JsonNode device){
                var row=Screen(id);
                bool revoked=device.Bool("isRevoked"),current=!revoked&&Local(device);
                var name=device.Str("deviceName");
                if(string.IsNullOrWhiteSpace(name))name="Unknown device";
                if(current){row.Selected.Add("secDevice");row.Selected.Add("secDeviceStatus");}
                row.Values["secDeviceName"]=name;
                row.Values["secDeviceStatus"]=revoked?"Revoked":current?"This device":"Active";
                row.Values["secDetails"]=$"Last used    {Date(device,"lastUsedAt")}\nExpires        {Date(device,"expiresAt")}\n"+(device.Bool("mfaSatisfied")?"MFA verified":"MFA unverified");
                var n=FitCard(Node("secDevice"),row,"secDeviceName","secDetails");
                if(revoked||string.IsNullOrWhiteSpace(device.Str("sessionId"))){
                    row.Hidden.Add("secRevoke");
                    n["h"]=n.Rows("children").Single(c=>c.Str("id")=="secRevoke").Num("y");
                }else{
                    row.Values["secRevoke"]=current?"Revoke this session":"Revoke session";
                    row.Actions["secRevoke"]=()=>Confirm("ui768",current?"This device will return to sign in.":name+" will need to sign in again.",
                        ()=>Run("Revoking session.",async()=>{
                            await api.SendAsync(HttpMethod.Delete,"/api/auth/sessions/"+Uri.EscapeDataString(device.Str("sessionId")),ct:Token);
                            if(!Current)return;
                            if(current)Login("This session was revoked.");else await Read("Session revoked.");
                        }));
                }
                ui.RowScopes[n]=row;rows.Add(n);
            }
        }
        static double Measure(JsonNode n,string text,double width){
            var label=SharedUi.Text(n,text);
            label.Measure(new Size(Math.Max(1,width+n.Num("w")),double.PositiveInfinity));
            return Math.Max(n.Num("h"),Math.Ceiling(label.DesiredSize.Height)+10);
        }
    }

}
