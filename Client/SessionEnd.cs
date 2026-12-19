using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    readonly Grid frame=new();
    readonly DispatcherTimer sessionTimer=new(){Interval=TimeSpan.FromSeconds(15)};
    Grid? sessionOverlay;
    bool checkingSession,acknowledging;
    Task sessionCleanup=Task.CompletedTask;
    GameApi? watchedApi;

    static string SessionEndMessage(string reason)=>reason switch{
        "client_update_required"=>"Close IRLMMO and reopen it from the launcher to install the required update.",
        "replaced_by_new_login"=>"A new sign-in to this account replaced your session.",
        "replaced_by_login_on_another_device"=>"This account was signed in elsewhere, replacing your session.",
        "session_expired"=>"Your session timed out. Sign in again to continue.",
        "password_reset"=>"Your password was reset. Sign in again with your new password.",
        "password_changed"=>"Your password changed. Sign in again with your new password.",
        "security_stamp_changed"=>"Your account security settings changed. Please sign in again.",
        "mfa_disabled"=>"Your authenticator was disabled. Please sign in again.",
        "user_revoked"=>"This session was revoked in your account settings.",
        "logout_all"=>"Your account was signed out on all devices.",
        "logout"=>"You were signed out of this session.",
        "administrator_forced_session_invalidation"=>"An administrator ended this session.",
        "staff_access_changed"=>"Your staff access changed. Sign in again to continue.",
        "account_restricted"=>"Access to this account has been restricted.",
        "session_revoked"=>"This session was revoked. Sign in again to continue.",
        _=>"Your session is no longer valid. Please sign in again."
    };

    void WatchSession(GameApi source){
        if(watchedApi==source)return;
        if(watchedApi!=null)watchedApi.SessionEnded-=NotifySessionEnded;
        watchedApi=source;
        source.SessionEnded+=NotifySessionEnded;
    }

    void StartSessionWatch(){
        sessionTimer.Tick+=async (_,_)=>{
            if(closing||signingOut||checkingSession||security?.Busy==true||sessionOverlay!=null||api is not {SignedIn:true} current||
                Environment.TickCount64-current.LastAccepted<15000)return;
            checkingSession=true;
            try{await current.GetAsync("/api/auth/me",appLifetime.Token);}
            catch(Exception){ /* GameApi handles session loss. Network failures are transient. */ }
            finally{checkingSession=false;}
        };
        sessionTimer.Start();
    }

    void NotifySessionEnded(string reason){
        var source=watchedApi;
        Dispatcher.BeginInvoke(new Action(()=>{
            if(closing||signingOut||source==null||source!=api||source.SignedIn||sessionOverlay!=null)return;
            const string doc="AccountPrompts.editor.json";
            var node=catalog.Node(doc,"accountSessionEnded")!;
            var ui=new SharedUi(catalog,doc,"Phone",node.Str("when"));
            ui.Values["ui.title"]=reason=="client_update_required"?"Update required":"Session ended";
            ui.Values["ui.message"]=SessionEndMessage(reason);
            ui.Values["ui.positive"]="OK";
            if(reason=="client_update_required") { ui.Values["ui.positive"]="Exit"; ui.Actions["ui.positive"]=Close; }
            else ui.Actions["ui.positive"]=()=>_=AcknowledgeSessionAsync();
            security?.Close();
            heroFlow?.Close();
            sessionOverlay=PromptSurface(ui,node);
            Mouse.Capture(null);
            Keyboard.ClearFocus();
            root.IsEnabled=false;
            frame.Children.Add(sessionOverlay);
            held.Clear();
            sessionCleanup=ExitWorldAsync();
        }));
    }

    async Task AcknowledgeSessionAsync(){
        if(sessionOverlay==null||acknowledging||closing)return;
        acknowledging=true;
        try{
            try{await sessionCleanup;}catch(Exception){ /* Already signed out. Keep login accessible. */ }
            if(closing)return;
            character=sheet=null;
            assistantSession=dungeonStaffSession="";
            frame.Children.Remove(sessionOverlay);
            sessionOverlay=null;
            root.IsEnabled=true;
            await ReturnToLogin();
        }finally{acknowledging=false;}
    }
}
