using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class AccountSecurity
    {
        void Dialog(string id,string message,Action submit,Action cancel,FrameworkElement? custom=null,string? title=null,string? positive=null,string? negative=null){
            var ui=Screen(id);var frame=Node(id).DeepClone();
            ui.Values["ui.message"]=message;
            if(title!=null)ui.Values["ui.title"]=title;
            if(positive!=null)ui.Values["ui.positive"]=positive;
            if(negative!=null)ui.Values["ui.negative"]=negative;
            var bounds=ui.Box(frame,PhoneW,PhoneH)!.Value;
            var parent=host.root.Children.OfType<FrameworkElement>().LastOrDefault();
            if(parent!=null)parent.IsEnabled=false;
            void Dismiss(){
                if(!Current||Busy)return;
                host.root.Children.RemoveAt(host.root.Children.Count-1);
                if(parent!=null)parent.IsEnabled=true;
                clearFields?.Invoke();clearFields=null;dismiss=null;cancel();
            }
            dismiss=Dismiss;
            ui.Actions["ui.negative"]=Dismiss;
            ui.Actions["ui.positive"]=()=>{if(Current&&!Busy)submit();};
            if(custom!=null)ui.Controls["ui.custom"]=custom;
            // The Android popup measures the message and the custom controls at runtime.
            // Keep both buttons on the original action row while letting the body grow.
            double shift=0;
            foreach(var child in frame.Rows("children")){
                var key=child.Str("binding");var b=ui.Box(child,bounds.Width,bounds.Height)!.Value;
                child["y"]=b.Y+shift;
                if(key=="ui.message"&&message==""){
                    ui.Hidden.Add(key);shift-=b.Height+10;continue;
                }
                if(key=="ui.message"||key=="ui.custom"){
                    double height=key=="ui.message"?Measure(child,message,bounds.Width):custom!.Height;
                    child["h"]=height;shift+=height-b.Height;
                }
            }
            frame["h"]=bounds.Height+shift;
            var layer=host.PromptSurface(ui,frame);
            host.root.Children.Add(layer);Panel.SetZIndex(layer,2000);
        }
        void Confirm(string id,string message,Action yes)=>Dialog(id,message,yes,()=>{});
        async Task CopyKey(string key,Action<string> tell){
            string compact=string.Concat(key.Where(c=>!char.IsWhiteSpace(c)));
            if(compact=="")return;
            try{
                Clipboard.SetText(compact);
                tell("Setup key copied. Clipboard clears in one minute.");
                try{await Task.Delay(TimeSpan.FromMinutes(1),Token);}catch(OperationCanceledException){}
                if(Clipboard.GetText()==compact)Clipboard.Clear();
            }catch{tell("Windows clipboard unavailable. Check and clear the clipboard manually.");}
        }
        static TextBox SecurityCodeInput()=>new TextBox{IsUndoEnabled=false,Foreground=Brushes.White,CaretBrush=Brushes.White};
        void Form(string id,JsonNode? setup=null){
            if(!Current||Busy)return;
            var ui=Screen("securityFields");var design=Node("securityFields");
            bool enroll=id=="ui662",password=id=="ui608",verify=id=="ui799";
            string message=id switch{
                "ui698"=>"Confirm your current password to create a setup key.",
                "ui684"=>"Every account session will be revoked. Staff accounts cannot disable MFA.",
                "ui710"=>"All previous recovery codes will immediately stop working.",
                "ui799"=>"Verify the current session before opening staff tools or performing sensitive account actions.",
                _=>""};
            var rows=new List<JsonNode>();
            void Add(string key)=>rows.Add(Node(key));
            var hint=SharedUi.Text(Node("secHint"),"");
            hint.ToolTip=null;ui.Controls["secHint"]=hint;
            if(enroll){
                Add("secInstructions");
                var uri=setup.Str("authenticatorUri");var key=setup.Str("sharedKey");
                var image=AuthenticatorQr.Image(uri);
                if(image!=null){ui.Images["secQr"]=image;Add("secQr");}
                else Add("secQrFallback");
                ui.Values["secManual"]="Manual setup key:\n"+setup.Str("formattedSharedKey",key);
                Add("secManual");Add("secCopy");Add("secOpen");
                ui.Actions["secCopy"]=()=>_=CopyKey(key,s=>hint.Text=s);
                ui.Actions["secOpen"]=()=>{
                    if(!AuthenticatorQr.Valid(uri)||api.IsOfflineFixture){hint.Text="Use the QR code or manual key.";return;}
                    try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
                    catch{hint.Text="No authenticator app accepted the setup link. Scan the QR code or use the manual key.";}
                };
            }
            PasswordField Secret(string key){
                var input=new PasswordField(Node(key),Node(key).Str("text"));ui.Controls[key]=input;Add(key);return input;
            }
            var current=verify?null:Secret("secCurrent");
            var next=password?Secret("secNew"):null;
            var again=password?Secret("secConfirm"):null;
            TextBox? code=null;
            if(!password&&id!="ui698"){
                code=SecurityCodeInput();
                ui.Controls["secCode"]=code;
                if(enroll)ui.Values["secCode"]="Current six-digit authenticator code";
                if(verify)ui.Values["secCode"]="Authenticator or recovery code";
                Add("secCode");
            }
            Add("secHint");
            clearFields=()=>{current?.Clear();next?.Clear();again?.Clear();code?.Clear();};
            var dialog=Node(id);
            double width=ui.Box(dialog,PhoneW,PhoneH)!.Value.Width;
            width=ui.Box(dialog.Rows("children").First(n=>n.Str("binding")=="ui.custom"),width,dialog.Num("h"))!.Value.Width;
            double height=8;
            foreach(var row in rows){
                var b=ui.Box(row,width,PhoneH)!.Value;
                if(row.Str("id")=="secManual"){
                    ui.Heights["secManual"]=Measure(row,ui.Values["secManual"],width);
                    b.Height=ui.Heights["secManual"];
                }
                height+=b.Bottom;
            }
            ui.Collections["securityFields"]=()=>rows;
            var fields=ui.Build(design,width,Math.Min(PhoneH-170,height));
            void Submit(){
                string old=current?.Password??"",value=code?.Text.Trim()??"",fresh=next?.Password??"";
                if(current!=null&&string.IsNullOrWhiteSpace(old)){hint.Text="Current password required.";return;}
                if(password){
                    if(fresh.Length is <12 or >128){hint.Text="Use 12-128 characters.";return;}
                    if(fresh!=again?.Password){hint.Text="Passwords do not match.";return;}
                }
                if(code!=null&&value.Length==0){hint.Text="Authenticator code required.";return;}
                Run(id switch{"ui698"=>"Creating authenticator setup.","ui608"=>"Changing password.","ui710"=>"Generating recovery codes.",_=>"Verifying authenticator."},async()=>{
                    switch(id){
                        case "ui608":
                            await api.PostAsync("/api/auth/password/change",new{currentPassword=old,newPassword=fresh},Token);
                            if(Current)Login("Password changed. Sign in again on this device.");
                            break;
                        case "ui698":
                            var info=await api.PostAsync("/api/auth/mfa/authenticator/setup",new{currentPassword=old},Token);
                            if(string.IsNullOrWhiteSpace(info.Str("sharedKey")))throw new InvalidOperationException("Setup key missing.");
                            if(Current){Busy=false;Form("ui662",info);}
                            break;
                        case "ui662":
                            var confirmation=await api.VerifyAccountAsync(old,value,Token);
                            if(Current)Codes(confirmation);
                            break;
                        case "ui799":
                            if(account.Bool("isPrivileged"))return;
                            await api.VerifyAccountAsync(null,value,Token);
                            if(Current)await Read("MFA verified for this session.");
                            break;
                        case "ui710":
                            var result=await api.PostAsync("/api/auth/mfa/recovery-codes/regenerate",new{currentPassword=old,code=value},Token);
                            if(Current)Codes(result);
                            break;
                        case "ui684":
                            if(account.Bool("isPrivileged"))return;
                            var response=await api.PostAsync("/api/auth/mfa/authenticator/disable",new{currentPassword=old,code=value},Token);
                            if(response.Str("status")!="disabled")throw new InvalidOperationException("Disable was not confirmed.");
                            if(Current)Login(response.Str("message","Authenticator MFA disabled."));
                            break;
                    }
                });
            }
            Dialog(id,message,Submit,()=>{if(enroll)Load("Authenticator setup was cancelled.");},fields);
            if(password)dismiss=()=>{};
        }
        void Codes(JsonNode result){
            string[] codes=result.At("recoveryCodes") is JsonArray a?a.Select(c=>c?.ToString()??"").Where(s=>s.Length>0).ToArray():[];
            var message=result.Str("message","Save these recovery codes now.")+"\n\n"+(codes.Length==0?"No recovery codes were returned.":string.Join("\n",codes));
            Dialog("ui772",message,()=>Load("Authenticator MFA is enabled."),()=>{});
            dismiss=()=>{};
        }
    }
}
