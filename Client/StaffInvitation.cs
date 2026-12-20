using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class AccountSecurity
    {
        internal void Invitation(JsonNode invite,RememberedCredentials? remember)
        {
            var role=invite.Str("roleDisplayName",invite.Str("role","staff"));
            var session=api.SessionId;
            bool Active()=>Current&&session==api.SessionId;
            Protect(true);
            FormStep();

            async Task Skip(){
                Close();
                try{await host.ShowGameHomeAsync(remember,Token);}
                catch(Exception ex){
                    if(!host.closing&&host.api==api&&session==api.SessionId){
                        api.ClearSession();
                        await host.ShowLoginAsync(notice:ex.Message);
                    }
                }
            }
            async Task Finish(){
                if(!Active()||Busy)return;
                Busy=true;
                Clear();
                host.CenteredAccount("Finishing staff activation…");
                try{await api.LogoutAsync();}catch{api.ClearSession();}
                if(host.security!=this||host.closing)return;
                Close();
                await host.ShowLoginAsync(notice:"Staff access activated. Sign in again with your authenticator.",prefillEmail:account.Str("email"));
            }
            void Accepted(JsonNode result){
                Clear();host.AccountBackground();
                var codes=result.At("recoveryCodes") is JsonArray list?list.OfType<JsonValue>().Select(v=>v.ToString()).ToArray():[];
                var text=result.Str("message","Staff access is active.")+" Sign in again to use your new permissions.";
                if(codes.Length>0)text+="\n\nSave these single-use recovery codes now. They are only shown once.\n\n"+string.Join("\n",codes);
                Dialog("ui772",text,()=>_=Finish(),()=>{},title:"Staff access activated",
                    positive:codes.Length>0?"I saved my recovery codes":"Return to sign in");
                dismiss=()=>{};
            }
            void FormStep(JsonNode? verified=null,string? inviteCode=null,string? password=null){
                if(!Active())return;
                Clear();host.AccountBackground();
                bool first=verified==null,needsPassword=first&&!account.Bool("authenticatorEnabled");
                var setup=verified.At("setup");
                string id=setup==null?"ui799":"ui662";
                var ui=Screen("securityFields");
                var rows=new List<JsonNode>();
                void Add(string key)=>rows.Add(Node(key));
                var hint=SharedUi.Text(Node("secHint"),"");
                ui.Controls["secHint"]=hint;
                if(setup!=null){
                    Add("secInstructions");
                    var image=AuthenticatorQr.Image(setup.Str("authenticatorUri"));
                    if(image!=null){ui.Images["secQr"]=image;Add("secQr");}else Add("secQrFallback");
                    var key=setup.Str("sharedKey");
                    ui.Values["secManual"]="Manual setup key:\n"+setup.Str("formattedSharedKey",key);
                    Add("secManual");Add("secCopy");
                    ui.Actions["secCopy"]=()=>_=CopyKey(key,text=>hint.Text=text);
                }
                var input=SecurityCodeInput();input.MaxLength=first?128:6;
                ui.Controls["secCode"]=input;ui.Values["secCode"]=first?"Invitation code":"Six-digit authenticator code";
                Add("secCode");
                PasswordField? secret=null;
                if(needsPassword){
                    secret=new PasswordField(Node("secCurrent"),"Current password");
                    ui.Controls["secCurrent"]=secret;Add("secCurrent");
                }
                Add("secHint");
                clearFields=()=>{input.Clear();secret?.Clear();};
                var frame=Node(id);
                var width=ui.Box(frame,PhoneW,PhoneH)!.Value.Width;
                width=ui.Box(frame.Rows("children").Single(n=>n.Str("binding")=="ui.custom"),width,frame.Num("h"))!.Value.Width;
                if(setup!=null)ui.Heights["secManual"]=Measure(Node("secManual"),ui.Values["secManual"],width);
                var height=8+rows.Sum(row=>ui.Box(row,width,PhoneH)!.Value.Bottom+
                    (row.Str("id")=="secManual"?ui.Heights["secManual"]-row.Num("h"):0));
                ui.Collections["securityFields"]=()=>rows;
                var fields=ui.Build(Node("securityFields"),width,Math.Min(PhoneH-240,height));

                async Task Submit(){
                    if(!Active()||Busy)return;
                    var value=input.Text.Trim();
                    var current=secret?.Password??password;
                    if(value==""||needsPassword&&string.IsNullOrEmpty(current)){
                        hint.Text=needsPassword?"Enter the invitation code and current password.":"Enter the code.";return;
                    }
                    if(!first&&(value.Length!=6||!value.All(char.IsAsciiDigit))){hint.Text="Enter six digits from your authenticator.";return;}
                    Busy=true;fields.IsEnabled=false;hint.Text=first?"Checking invitation…":"Verifying…";
                    try{
                        if(first){
                            var response=await api.PostAsync("/api/auth/staff-invite/check",new{inviteCode=value,currentPassword=current},Token);
                            if(!Active())return;
                            if(response.At("invitation").Str("id")!=invite.Str("id")||
                                response.At("setup")!=null&&response.Str("enrollmentTicket")=="")
                                throw new InvalidDataException("Invitation changed. Sign in again.");
                            FormStep(response,value,current);
                        }else{
                            var result=await api.AcceptStaffInvitationAsync(inviteCode!,current,verified.At("enrollmentTicket")?.ToString(),value,Token);
                            if(Active())Accepted(result);
                        }
                    }catch(Exception ex){
                        if(Active()){
                            hint.Text=ex is OperationCanceledException?"Request timed out. Try again.":ex.Message;
                            if(!first)input.Clear();
                        }
                    }finally{Busy=false;fields.IsEnabled=true;}
                }
                void BackStep(){if(first)_=Skip();else FormStep();}
                Dialog(id,first?$"You have been invited to become {role}. Enter the code sent by your administrator.":
                    $"Verify your authenticator to activate {role} access.",()=>_=Submit(),BackStep,fields,
                    first?"Staff invitation":"Verify staff access",first?"Accept staff invite":"Verify and activate",first?"Skip":"Start over");
                input.Focus();
            }
        }
    }
}
