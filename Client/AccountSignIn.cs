using System.Net;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private readonly ICredentialStore? credentialStore;
    private readonly CancellationTokenSource appLifetime = new();
    private bool signingOut;

    private string ForgetSavedSignIn()
    {
        try { credentialStore?.Forget(); return ""; }
        catch (Exception) { return "Windows could not remove the saved sign-in. Remove the IRLMMO.Desktop entry in Windows Credential Manager."; }
    }

    internal void ShowLogin() => _ = ShowLoginAsync();

    // Only the post-update launch path opts in to the automatic attempt; returning
    // from MFA, choosing another account, preview, or sign-out never launches one.
    internal async Task ShowLoginAsync(bool reconnect = false, string notice = "", string? prefillEmail = null)
    {
        ProgressCharacter("");
        if (closing) return;
        api ??= new GameApi(settings.ApiBaseUrl);
        WatchSession(api);
        RememberedCredentials? saved = null;
        string readWarning = "";
        try { saved = credentialStore?.Read(); }
        catch (Exception) { readWarning = "Windows could not read the saved sign-in. Enter your credentials, or remove the saved entry below."; }
        string? savedEmail = saved?.Email;

        var s = CenteredAccount("Welcome back");
        var email = new TextBox { Name = "LoginEmail", Text = prefillEmail ?? savedEmail ?? "" };
        var password = new PasswordField(catalog.Node("Account.editor.json", "account4"), "Password");
        Field(s, "Email address", email); Field(s, "Password", password);
        var remember = new CheckBox { Name = "RememberSignIn", Content = "Remember sign-in on this PC", IsChecked = saved != null, Margin = new Thickness(0, 9, 0, 1), ToolTip = "Save the email and password to your Windows credentials. The server may still require MFA." };
        if (credentialStore != null) s.Children.Add(remember);
        var status = Label(notice.Length > 0 ? notice : readWarning.Length > 0 ? readWarning : savedEmail != null ? "Saved sign-in is available. Leave the password blank to use it." : "", 13, cream);
        status.Name = "LoginStatus"; status.Margin = new Thickness(0, 3, 0, 6);
        var signIn = Button("Sign in", () => { }, true);
        signIn.Name = "LoginSubmit"; signIn.Margin = new Thickness(0, 10, 0, 4); signIn.IsDefault = true;
        var navigation = new StackPanel();
        CancellationTokenSource? automaticAttempt = null;
        var cancel = Button("Cancel reconnect", () => automaticAttempt?.Cancel());
        cancel.Visibility = Visibility.Collapsed;
        string forgetWarning = "";
        void Forget()
        {
            forgetWarning = ForgetSavedSignIn(); savedEmail = null;
            status.Text = forgetWarning.Length > 0 ? forgetWarning : "Saved sign-in removed from this PC.";
        }
        remember.Unchecked += (_, _) => Forget();
        if (readWarning.Length > 0) navigation.Children.Add(Button("Forget saved sign-in", Forget));

        async Task SubmitAsync(RememberedCredentials? reconnectCredentials = null)
        {
            if (!signIn.IsEnabled || closing) return;
            var address = email.Text.Trim();
            var supplied = reconnectCredentials?.Password ?? password.Password;
            var usingSaved = reconnectCredentials != null;
            if (supplied.Length == 0 && remember.IsChecked == true && savedEmail != null && string.Equals(savedEmail, address, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var stored = credentialStore?.Read();
                    if (stored != null && string.Equals(stored.Email, address, StringComparison.OrdinalIgnoreCase)) { supplied = stored.Password; usingSaved = true; }
                }
                catch (Exception) { status.Text = "Windows could not read your saved password. Enter it again."; return; }
            }
            if (string.IsNullOrWhiteSpace(address) || supplied.Length == 0) { status.Text = "Enter your email address and password."; return; }

            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(appLifetime.Token);
            if (reconnectCredentials != null) { automaticAttempt = attempt; cancel.Visibility = Visibility.Visible; }
            signIn.IsEnabled = email.IsEnabled = password.IsEnabled = navigation.IsEnabled = remember.IsEnabled = false;
            password.Conceal(); signIn.Content = usingSaved ? "Reconnecting…" : "Signing in…"; status.Text = "Connecting to the game server…";
            var stage = "Sign in failed";
            RememberedCredentials? toRemember = remember.IsChecked == true && credentialStore != null ? new(address, supplied) : null;
            try
            {
                var login = await api.LoginAsync(address, supplied, attempt.Token);
                attempt.Token.ThrowIfCancellationRequested();
                if (closing) return;
                password.Clear();
                if (login.Bool("requiresMfa"))
                {
                    DateTimeOffset? expiry = DateTimeOffset.TryParse(login.Str("expiresAt"), out var time) ? time : null;
                    ShowMfa(login.Str("challengeToken"), login.Str("message"), toRemember, address, expiry);
                }
                else
                {
                    stage = "Could not load adventurers"; signIn.Content = "Loading adventurers…"; status.Text = "Signed in. Loading your account and adventurers…";
                    await ShowGameHomeAsync(toRemember, attempt.Token,afterLogin:true);
                }
            }
            catch (OperationCanceledException) when (attempt.IsCancellationRequested)
            {
                api.ClearSession();
                if (!closing) status.Text = "Reconnect cancelled. Sign in when you're ready.";
            }
            catch (Exception ex)
            {
                api.ClearSession();
                if (!closing)
                {
                    // A known-invalid saved password should not cause automatic attempts on every launch.
                    // Network/timeouts and rate limits do not discard it.
                    if (usingSaved && stage == "Sign in failed" && ex is ApiException { Status: HttpStatusCode.Unauthorized })
                    {
                        remember.IsChecked = false;
                        status.Text = "Saved credentials were not accepted. Enter your password again. " + forgetWarning;
                    }
                    else status.Text = AccountError(ex, stage);
                }
            }
            finally
            {
                supplied = ""; toRemember = null; automaticAttempt = null; cancel.Visibility = Visibility.Collapsed;
                signIn.Content = "Sign in"; signIn.IsEnabled = email.IsEnabled = password.IsEnabled = navigation.IsEnabled = remember.IsEnabled = true;
            }
        }

        signIn.Click += async (_, _) => await SubmitAsync();
        s.Children.Add(signIn); s.Children.Add(cancel); s.Children.Add(status);
        var create = Button("Create account", () => ShowAccountRequest("Create account")); navigation.Children.Add(create);
        var links = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var lost = Button("Lost password?", () => ShowAccountRequest("Lost password")); links.Children.Add(lost);
        var verifyEmail = Button("Verify email", () => ShowAccountRequest("Verify email")); links.Children.Add(verifyEmail);
        navigation.Children.Add(links);
        navigation.Children.Add(Button("Local preview (no account)", () => _ = EnterWorldAsync(true)));
        navigation.IsEnabledChanged += (_,_) => { create.IsEnabled = lost.IsEnabled = verifyEmail.IsEnabled = navigation.IsEnabled; };
        s.Children.Add(navigation);
        if (!string.IsNullOrWhiteSpace(updateStatus)) s.Children.Add(Label(updateStatus, 11, muted));
        var extras = new List<UIElement>(); if (credentialStore != null) extras.Add(remember); extras.Add(status); extras.Add(cancel); extras.Add(navigation); if(updateStatus.Length>0) extras.Add(Label(updateStatus,11,muted));
        RenderAccount("Sign in",s,new(){["account.field.email"]=email,["account.field.password"]=password,["account.do.signIn"]=signIn,["account.do.create"]=create,["account.do.forgot"]=lost,["account.do.verify"]=verifyEmail},null,extras.ToArray());
        email.Focus();
        if (reconnect) UpdateCheck.LoginReady();
        if (reconnect && saved != null) await SubmitAsync(saved);
        saved = null;
    }

    private void ShowMfa(string challenge, string message, RememberedCredentials? toRemember, string address, DateTimeOffset? expiry)
    {
        var s = CenteredAccount("Authenticator verification");
        s.Children.Add(Label(string.IsNullOrWhiteSpace(message) ? "Enter an authenticator or recovery code." : message, 13, muted));
        var code = new PasswordBox { Name = "MfaCode" }; Field(s, "Verification code", code);
        var status = Label("", 13, cream); status.Name = "MfaStatus";
        var verify = Button("Verify", () => { }, true); verify.Name = "MfaVerify"; verify.IsDefault = true;
        void Restart(string notice)
        {
            toRemember = null;
            code.Clear();
            api!.ClearSession();
            _ = ShowLoginAsync(notice: notice, prefillEmail: address);
        }
        bool Expired() => expiry <= DateTimeOffset.UtcNow;
        const string expired = "Your sign-in expired. Sign in again to start a new verification.";
        var back = Button("Back to sign in", () => Restart(""));
        var verified = false;
        verify.Click += async (_, _) =>
        {
            if (!verify.IsEnabled || closing) return;
            if (!verified && Expired()) { Restart(expired); return; }
            if (!verified && string.IsNullOrWhiteSpace(code.Password)) { status.Text = "Enter your verification code."; return; }
            verify.IsEnabled = code.IsEnabled = back.IsEnabled = false;
            status.Text = verified ? "Loading your adventurers…" : "Verifying with the game server…";
            try
            {
                if (!verified)
                {
                    await api!.CompleteMfaAsync(challenge, code.Password.Trim(), appLifetime.Token);
                    verified = true; code.Clear();
                }
                if (closing) return;
                status.Text = "Verified. Loading your adventurers…";
                await ShowGameHomeAsync(toRemember, appLifetime.Token,afterLogin:true);
                toRemember = null;
            }
            catch (ApiException ex) when (!verified && ex.Status == HttpStatusCode.Unauthorized)
            {
                if (closing) return;
                if (Expired()) { Restart(expired); return; }
                code.Clear();
                var reason = ex.HasServerMessage ? ex.Message : "Verification was declined.";
                status.Text = $"{reason} (HTTP 401) Try a fresh code. If it fails again, choose Back to sign in.";
            }
            catch (Exception ex) { if (!closing) status.Text = AccountError(ex, verified ? "Could not load adventurers" : "Verification failed"); }
            finally { verify.IsEnabled = back.IsEnabled = true; code.IsEnabled = !verified; verify.Content = verified ? "Retry loading adventurers" : "Verify"; }
            if (!verified && !closing) code.Focus();
        };
        s.Children.Add(verify); s.Children.Add(status); s.Children.Add(back); RenderAccount("Sign-in MFA",s,new(){["account.field.code"]=code,["account.do.confirm"]=verify,["account.do.back"]=back},new(){["account.field.lockedEmail"]=address,["account.field.lockedPassword"]="••••••••••••",["note47Body"]=string.IsNullOrWhiteSpace(message)?"Enter an authenticator or recovery code.":message},status); code.Focus();
    }

    private Button SignOutButton()
    {
        var button = Button("Sign out", async () => await ExplicitSignOutAsync());
        button.ToolTip = "Sign out and remove remembered sign-in from this PC.";
        return button;
    }

    private async Task ExplicitSignOutAsync()
    {
        if (signingOut || closing) return;
        ProgressCharacter("");
        signingOut = true;
        await reportingTime;
        try
        {
            var notice = ForgetSavedSignIn();
            await ExitWorldAsync();
            try { if (api != null) await api.LogoutAsync(); } catch { api?.ClearSession(); }
            await ReturnToLogin(notice);
        }
        finally { signingOut = false; }
    }
}
