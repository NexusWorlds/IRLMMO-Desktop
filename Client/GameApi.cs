using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO;

namespace IRLMMO.Desktop;

internal sealed record ClientSettings(string ApiBaseUrl, string DesktopManifestPath, bool RequireDesktopManifest)
{
    // Full releases run against their own files. Only the legacy assembly handoff sets this override.
    internal static readonly string Installation = Environment.GetEnvironmentVariable("IRLMMO_BASE_INSTALL")
        ?? AppContext.BaseDirectory;

    public static ClientSettings Load()
    {
        var doc = JsonNode.Parse(ClientData.Text("client-settings.json"));
        return new(doc.Str("apiBaseUrl"), doc.Str("desktopManifestPath", "/desktop/manifest.json"), doc.Bool("requireDesktopManifest"));
    }
}

internal sealed class ApiException(HttpStatusCode status, string code, string message) : Exception(string.IsNullOrWhiteSpace(message) ? $"The game server returned HTTP {(int)status}." : message)
{
    public bool HasServerMessage { get; } = !string.IsNullOrWhiteSpace(message);
    public HttpStatusCode Status { get; } = status;
    public string Code { get; } = code;
}

internal sealed class GameApi : IDisposable
{
    private readonly HttpClient client;
    private readonly SemaphoreSlim refreshLock = new(1);
    private string? accessToken, refreshToken;
    readonly object sessionLock=new();
    int sessionEpoch;
    internal event Action<string>? SessionEnded;
    internal long LastAccepted {get; private set;}
    internal bool SignedIn=>accessToken!=null;
    private DateTimeOffset expires;
    public Uri BaseUri { get; }
    public string DeviceId { get; }
    internal bool IsOfflineFixture { get; }
    public string UserId {get;private set;}="";
    public string SessionId {get;private set;}="";
    public GameApi(string url, HttpMessageHandler? handler = null, string? deviceId = null)
    {
        IsOfflineFixture=handler is SelfTest.FakeHandler;
        BaseUri = new Uri(url.TrimEnd('/') + "/");
        if (BaseUri.Scheme != "https" && !(BaseUri.Scheme == "http" && BaseUri.IsLoopback))
            throw new ArgumentException("The game server must use HTTPS (HTTP is allowed only on localhost).");
        client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = BaseUri, Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"IRLMMO.Desktop/{UpdateCheck.Current}");
        client.DefaultRequestHeaders.Add("X-IRLMMO-Platform", "windows");
        client.DefaultRequestHeaders.Add("X-IRLMMO-Version", UpdateCheck.Current.ToString());
        DeviceId = deviceId ?? GetDeviceId();
    }
    internal void ConfigureHub(Microsoft.AspNetCore.Http.Connections.Client.HttpConnectionOptions options)
    {
        options.Headers["X-IRLMMO-Platform"] = "windows";
        options.Headers["X-IRLMMO-Version"] = UpdateCheck.Current.ToString();
        options.AccessTokenProvider = async () => await TokenAsync();
    }

    internal async Task<JsonNode> ReleaseManifest(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Resolve(path));
        req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode, "manifest", "Release service unavailable.");
        var buffer = new byte[16385];
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        int bytes = await input.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
        if (bytes == buffer.Length) throw new InvalidDataException();
        return JsonNode.Parse(buffer.AsSpan(0, bytes)) ?? throw new InvalidDataException();
    }

    private static string GetDeviceId()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IRLMMO", "Desktop", "device-id.txt");
        try
        {
            if (File.Exists(path) && Guid.TryParse(File.ReadAllText(path), out var id)) return id.ToString();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var value = Guid.NewGuid().ToString(); File.WriteAllText(path, value); return value;
        }
        catch (IOException) { return Guid.NewGuid().ToString(); }
        catch (UnauthorizedAccessException) { return Guid.NewGuid().ToString(); }
    }
    public async Task<JsonNode> SendAsync(HttpMethod method, string path, object? body = null, bool auth = true, CancellationToken ct = default, HttpStatusCode? acceptedStatus = null)
    {
        var epoch=Volatile.Read(ref sessionEpoch);
        using var req = new HttpRequestMessage(method, Resolve(path));
        req.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        if (auth) req.Headers.Authorization = new("Bearer", await TokenAsync(ct));
        if (body != null) req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        var route=ClientTraffic.Current.Begin(path);
        using var response = await client.SendAsync(req, ct);
        WorldLight.Sync(response.Headers.Date);
        var content = await response.Content.ReadAsStringAsync(ct);
        ClientTraffic.Current.Response(route,content,response.IsSuccessStatusCode);
        JsonNode? json = null;
        try { if (content.Length > 0) json = JsonNode.Parse(content); } catch (JsonException) { }
        if (response.IsSuccessStatusCode && auth && path=="/api/game/world/inventory" &&
            json.Str("characterId")==WorldLight.Owner && epoch==Volatile.Read(ref sessionEpoch))
            WorldLight.Bearer=json.Rows("entries").Any(i=>i.Str("itemDefinitionId")=="wayfarer_lantern"&&i.Int("quantity")>0)?json.Str("characterId"):null;
        if (response.IsSuccessStatusCode && auth) LastAccepted=Environment.TickCount64;
        if (!response.IsSuccessStatusCode && response.StatusCode!=acceptedStatus){
            var reason=response.Headers.TryGetValues("X-IRLMMO-Session-End",out var values)?values.FirstOrDefault():null;
            var code=json.Str("error");
            if (response.StatusCode == HttpStatusCode.Forbidden && code == "client_update_required")
            {
                bool notify;
                lock (sessionLock)
                {
                    notify = epoch == sessionEpoch && SignedIn;
                    if (notify) ClearSession();
                }
                if (notify) SessionEnded?.Invoke(code);
                throw new ApiException(response.StatusCode, code, json.Str("message", "Update IRLMMO Desktop before signing in."));
            }
                        bool rejected=response.StatusCode==HttpStatusCode.Unauthorized||code is "session_invalid_or_revoked" or "session_revoked" or "session_expired";
            bool accountCheck=path is "/api/auth/me" or "/api/auth/sessions" or "/api/auth/refresh";
            if(rejected&&(auth||path=="/api/auth/refresh")&&path!="/api/auth/logout"&&
                (reason!=null||accountCheck||!path.StartsWith("/api/auth/")||code=="session_revoked")){
                bool notify=false;
                lock(sessionLock){
                    if(epoch==sessionEpoch&&SignedIn&&(!auth||req.Headers.Authorization?.Parameter==accessToken)){
                        ClearSession();notify=true;
                    }
                }
                if(notify)SessionEnded?.Invoke(reason??code);
            }
            throw new ApiException(response.StatusCode, json.Str("error",json.Str("resultCode")), json.Str("message"));
        }
        if (json == null && content.Length > 0) throw new InvalidDataException("The server did not return JSON.");
        return json ?? new JsonObject();
    }
    public Uri Resolve(string path)
    {
        if (!path.StartsWith('/') || path.StartsWith("//")) throw new ArgumentException("Expected a server-relative API path.");
        var uri = new Uri(BaseUri, path);
        if (uri.Scheme != BaseUri.Scheme || uri.Host != BaseUri.Host || uri.Port != BaseUri.Port)
            throw new ArgumentException("Cross-origin API request blocked.");
        return uri;
    }
    public Task<JsonNode> GetAsync(string path, CancellationToken ct = default) => SendAsync(HttpMethod.Get, path, ct: ct);
    public Task<JsonNode> PostAsync(string path, object? body = null, CancellationToken ct = default) => SendAsync(HttpMethod.Post, path, body ?? new { }, ct: ct);
    public async Task<JsonNode> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        ClearSession();
        var result = await SendAsync(HttpMethod.Post, "/api/auth/login", new { email, password, deviceId = DeviceId, deviceName = "IRLMMO Windows" }, false, ct);
        ct.ThrowIfCancellationRequested();
        if (!result.Bool("requiresMfa")) SaveTokens(result);
        else if (string.IsNullOrWhiteSpace(result.Str("challengeToken"))) throw new InvalidDataException("The server requested MFA but did not provide a valid challenge.");
        return result;
    }
    public async Task CompleteMfaAsync(string challengeToken, string code, CancellationToken ct = default)
    {
        // Do not request mobile-only staff elevation on Windows.
        var result = await SendAsync(HttpMethod.Post, "/api/auth/login/mfa", new { challengeToken, code }, false, ct);
        ct.ThrowIfCancellationRequested();
        SaveTokens(result);
    }
    internal async Task<JsonNode> VerifyAccountAsync(string? currentPassword,string code,CancellationToken ct){
        int epoch=Volatile.Read(ref sessionEpoch);
        var response=currentPassword==null
            ?await PostAsync("/api/auth/mfa/step-up",new{code},ct)
            :await PostAsync("/api/auth/mfa/authenticator/confirm",new{currentPassword,code},ct);
        var replacement=currentPassword==null?response:response.At("replacementSession");
        ct.ThrowIfCancellationRequested();
        lock(sessionLock){
            if(epoch!=sessionEpoch||!SignedIn)throw new OperationCanceledException("Session changed.");
            if(replacement==null||replacement.Str("userId")!=UserId||string.IsNullOrWhiteSpace(replacement.Str("sessionId"))||
               currentPassword==null&&replacement.Str("sessionId")!=SessionId)
                throw new InvalidDataException("The account verification response did not match this session.");
            SaveTokens(replacement);
            Interlocked.Increment(ref sessionEpoch);
        }
        return response;
    }
    // Acceptance rotates the current session. Use its bearer only to end the enrollment
    // session. A normal Windows login then issues desktop credentials with the new roles.
    internal async Task<JsonNode> AcceptStaffInvitationAsync(string inviteCode,string? currentPassword,
        string? enrollmentTicket,string code,CancellationToken ct){
        int epoch=Volatile.Read(ref sessionEpoch);
        var proof=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var response=await PostAsync("/api/auth/staff-invite/accept",new{inviteCode,currentPassword,enrollmentTicket,code,mobileStaffLaunchKey=proof},ct);
        ct.ThrowIfCancellationRequested();
        lock(sessionLock){
            if(epoch!=sessionEpoch||!SignedIn)throw new OperationCanceledException("Session changed.");
            var replacement=response.At("replacementSession");
            if(!response.Bool("authenticatorEnabled")||replacement==null||replacement.Str("userId")!=UserId||
                replacement.Str("sessionId")!=SessionId||!replacement.Bool("mfaSatisfied"))
                throw new InvalidDataException("Could not confirm activation for this session. Sign in again to check access.");
            SaveTokens(replacement);
            Interlocked.Increment(ref sessionEpoch);
        }
        return response;
    }
    private void SaveTokens(JsonNode result)
    {
        var token = result.Str("accessToken"); var refresh = result.Str("refreshToken");
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(refresh) || !DateTimeOffset.TryParse(result.Str("accessTokenExpiresAt"), out var until))
            throw new InvalidDataException("The server did not return a valid session.");
        UserId=result.Str("userId",UserId);SessionId=result.Str("sessionId",SessionId);
        accessToken = token; refreshToken = refresh; expires = until;
    }
    public async Task<string> TokenAsync(CancellationToken ct = default)
    {
        await refreshLock.WaitAsync(ct);
        try
        {
            if (accessToken != null && expires > DateTimeOffset.UtcNow.AddSeconds(60)) return accessToken;
            if (refreshToken == null) throw new InvalidOperationException("Sign in first.");
            var epoch=Volatile.Read(ref sessionEpoch);
            var result = await SendAsync(HttpMethod.Post, "/api/auth/refresh", new { refreshToken, deviceName = "IRLMMO Windows", mobileClient = false }, false, ct);
            lock(sessionLock){
                if(epoch!=sessionEpoch)throw new OperationCanceledException("Session changed.");
                SaveTokens(result); return accessToken!;
            }
        }
        finally { refreshLock.Release(); }
    }
    public void ClearSession() {
        WorldLight.Owner=WorldLight.Bearer=null;
        lock(sessionLock){
            Interlocked.Increment(ref sessionEpoch);
            UserId=SessionId=""; accessToken = null; refreshToken = null; expires = default;
        }
    }
    public async Task LogoutAsync()
    {
        try { if (accessToken != null) await PostAsync("/api/auth/logout"); }
        finally { ClearSession(); }
    }
    public void Dispose() { client.Dispose(); refreshLock.Dispose(); }
}




