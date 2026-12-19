using IRLMMO.Api.Startup;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Builder;

var builder = WebApplication.CreateBuilder();
await using var app = builder.Build();
app.UseClientVersions();
var strict = new VersionPolicy(new Version(0, 0, 77), 677, true);
var migration = strict with { Strict = false, Android = null };
int cases = 0;
async Task Expect(bool allowed, string path, string platform = "", string version = "",
    VersionPolicy? policy = null, string agent = "")
{
    var context = new DefaultHttpContext();
    context.Request.Path = path;
    context.Request.Method = "POST";
    context.Request.Headers.UserAgent = agent;
    if (platform != "") context.Request.Headers["X-IRLMMO-Platform"] = platform;
    if (version != "") context.Request.Headers["X-IRLMMO-Version"] = version;
    context.Response.Body = new MemoryStream();
    bool reached = false;
    await (policy ?? strict).CheckAsync(context, _ => { reached = true; return Task.CompletedTask; });
    context.Response.Body.Position = 0;
    string body = await new StreamReader(context.Response.Body).ReadToEndAsync();
    if (reached != allowed || !allowed && (context.Response.StatusCode != 403 || !body.Contains("client_update_required")))
        throw new Exception($"Unexpected version decision on {path} {platform} {version}");
    cases++;
}

foreach (var path in new[] { "/api/auth/login", "/api/auth/refresh", "/api/auth/login/mfa", "/api/game/characters",
    "/api/world/cells/resolve", "/realtime/chat/negotiate", "/realtime/social", "/realtime/presence",
    "/realtime/combat", "/realtime/home", "/API/GAME/mail" })
{
    await Expect(false, path, "windows", "0.0.76");
    await Expect(false, path, "windows", "0.0.77.0");
    await Expect(false, path, "windows", "0.0.77,0.0.5");
    await Expect(false, path, "android", "676");
    await Expect(false, path, "android", "0.1.144");
    await Expect(true, path, "android", "677");
    await Expect(true, path, "windows", "0.0.77");
    await Expect(true, path, "windows", "0.0.100");
    await Expect(false, path, policy:migration, agent:"IRLMMO.Desktop/0.0.76");
    await Expect(true, path, policy:migration);
    await Expect(true, path, policy:new(null, null, false));
    if (!path.StartsWith("/api/auth/"))
    {
        await Expect(false, path);
        await Expect(false, path, "linux", "900");
    }
}
foreach (var path in new[]{"/admin", "/health/ready", "/desktop/manifest.json", "/desktop/packs/test.irlpak", "/content/android/manifest.json", "/content/packs/test.irlpak", "/desktop/releases/test.exe",
    "/api/auth/confirm-email-link", "/api/auth/password/reset-link", "/version"})
    await Expect(true, path);
foreach (string invalid in new[]{"ClientVersions:Windows","ClientVersions:Android","ClientVersions:Strict"})
{
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
        [invalid] = invalid.EndsWith("Strict") ? "true" : "bad"
    }).Build();
    try { VersionPolicy.Load(config); throw new Exception("Invalid configuration accepted"); }
    catch (InvalidOperationException) { cases++; }
}
var temp = Directory.CreateTempSubdirectory("IRLMMO-pack-route-");
try
{
    var staging = temp.CreateSubdirectory("staging");
    foreach (string platform in new[]{"windows","android"})
    {
        var request = new DefaultHttpContext();
        var manifestPath = Path.Combine(staging.FullName,platform+".json");
        if (ClientVersions.StagingManifest(temp.FullName,request,platform) is not Microsoft.AspNetCore.Http.HttpResults.NotFound)
            throw new Exception("Unexpected missing staging response");
        File.WriteAllText(manifestPath,"{}");
        if (ClientVersions.StagingManifest(temp.FullName,request,platform) is not Microsoft.AspNetCore.Http.HttpResults.PhysicalFileHttpResult f ||
            f.FileName!=manifestPath || request.Response.Headers.CacheControl!="no-store") throw new Exception("Wrong staging file");
        File.WriteAllBytes(manifestPath,new byte[16385]);
        if (ClientVersions.StagingManifest(temp.FullName,request,platform) is not Microsoft.AspNetCore.Http.HttpResults.NotFound)
            throw new Exception("Oversized manifest");
        cases+=3;
    }
    foreach (string bad in new[]{"../manifest","../android","stable","ANDROID"})
    {
        if (ClientVersions.StagingManifest(temp.FullName,new DefaultHttpContext(),bad) is not Microsoft.AspNetCore.Http.HttpResults.NotFound)
            throw new Exception("Unrecognised test platform accepted.");
        cases++;
    }
    string digest = new string('A',64);
    var releases=temp.CreateSubdirectory("releases");
    var zip=Path.Combine(releases.FullName,digest+".zip");
    File.WriteAllBytes(zip,[1,2,3]);
    if(ClientVersions.Bundle(temp.FullName,digest) is not Microsoft.AspNetCore.Http.HttpResults.PhysicalFileHttpResult actual ||
        actual.FileName!=zip || !actual.EnableRangeProcessing) throw new Exception("Bundle endpoint");
    cases++;
    foreach(var invalid in new[]{digest.ToLowerInvariant(),"../"+digest,digest[..63],new string('F',64)})
    {
        if(ClientVersions.Bundle(temp.FullName,invalid) is not Microsoft.AspNetCore.Http.HttpResults.NotFound)
            throw new Exception("Invalid bundle path allowed");
        cases++;
    }
    var live=new PublishedVersions(temp.FullName,strict);
    string filePath=Path.Combine(temp.FullName,"manifest.json");
    void Change(string min) => File.WriteAllText(filePath,System.Text.Json.JsonSerializer.Serialize(new {
        policy=new {windowsMinimum=min,windowsRecommended="0.0.89",androidMinimum=681,androidRecommended=683}
    }));
    Change("0.0.86");
    var active=live.Read(true);
    await Expect(false,"/api/game/characters","windows","0.0.85",active);
    await Expect(true,"/api/game/characters","windows","0.0.86",active);
    await Expect(false,"/api/auth/login","android","680",active);
    await Expect(true,"/api/auth/login","android","681",active);
    foreach(var (os,v,expected) in new[]{("windows","0.0.86","0.0.89"),("windows","0.0.89",""),("android","682","683"),("android","683","")})
    {
        var c=new DefaultHttpContext();
        c.Request.Path="/api/game/characters";
        c.Request.Headers["X-IRLMMO-Platform"]=os;
        c.Request.Headers["X-IRLMMO-Version"]=v;
        await active.CheckAsync(c,_=>Task.CompletedTask);
        if(c.Response.Headers["X-IRLMMO-Recommended"].ToString()!=expected) throw new Exception("Bad recommendation");
        cases++;
    }
    Change("0.0.87");
    await Expect(false,"/realtime/chat","windows","0.0.86",live.Read(true));
    Change("9.0.0");
    if(live.Read(true).Windows!=new Version(0,0,87)) throw new Exception("Lost last good policy");
    Change("0.0.10");
    if(live.Read(true).Windows!=strict.Windows) throw new Exception("Existing config minimum bypassed");
    cases+=2;
    var packs = temp.CreateSubdirectory("packs");
    string path = Path.Combine(packs.FullName,digest+".irlpak");
    void ExpectPack(string key,bool allowed)
    {
        var response = ClientVersions.EffectPack(temp.FullName,key);
        if (allowed ? response is not Microsoft.AspNetCore.Http.HttpResults.PhysicalFileHttpResult file ||
            file.FileName!=path || file.ContentType!="application/octet-stream" :
            response is not Microsoft.AspNetCore.Http.HttpResults.NotFound)
            throw new Exception("Unexpected effect pack route result.");
        cases++;
    }
    ExpectPack(digest,false);
    File.WriteAllBytes(path,new byte[12]);
    ExpectPack(digest,true);
    foreach(var invalid in new[]{digest.ToLowerInvariant(), digest[..63], digest+"0", "../"+digest, new string('G',64)})
        ExpectPack(invalid,false);
    File.WriteAllBytes(path,[1,2]);
    ExpectPack(digest,false);
    using(var file=File.OpenWrite(path)) file.SetLength(16777217);
    ExpectPack(digest,false);
}
finally { temp.Delete(true); }
Console.WriteLine($"{cases} server version checks passed.");
