using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace IRLMMO.Api.Startup;

public static class ClientVersions
{
    public static void UseClientVersions(this WebApplication app)
    {
        const string root = "/srv/irlmmo-desktop";
        var live=new PublishedVersions(root,VersionPolicy.Load(app.Configuration));
        live.Read(true);
        app.Use((HttpContext context, RequestDelegate next) => live.Read().CheckAsync(context, next));
        app.MapGet("/content/versions.json",(HttpContext context) =>
        {
            context.Response.Headers.CacheControl="no-store";
            var levels=live.Read();
            return Results.Json(new { windowsMinimum=levels.Windows?.ToString(),windowsRecommended=levels.WindowsRecommended?.ToString(),
                androidMinimum=levels.Android,androidRecommended=levels.AndroidRecommended });
        }).AllowAnonymous();
        app.MapGet("/desktop/releases/{digest}.zip",(string digest)=>Bundle(root,digest)).AllowAnonymous();
        app.MapGet("/desktop/manifest.json", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var path = Path.Combine(root, "manifest.json");
            return File.Exists(path) ? Results.File(path, "application/json") : Results.NotFound();
        }).AllowAnonymous();
        // Test manifests never occupy the production launcher or Android URLs.
        app.MapGet("/content/staging/{platform}/manifest.json", (HttpContext context,string platform) =>
            StagingManifest(root,context,platform)).AllowAnonymous();
        app.MapGet("/content/android/manifest.json", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var path = Path.Combine(root, "android.json");
            return File.Exists(path) ? Results.File(path, "application/json") : Results.NotFound();
        }).AllowAnonymous();
        app.MapGet("/content/packs/{digest}.irlpak", (string digest) => EffectPack(root,digest)).AllowAnonymous();
        app.MapGet("/desktop/packs/{digest}.irlpak", (string digest) => EffectPack(root,digest)).AllowAnonymous();
        app.MapGet("/desktop/releases/{digest}.dll", (string digest) =>
        {
            if (digest.Length != 64 || !digest.All(char.IsAsciiHexDigitUpper))
                return Results.NotFound();
            var path = Path.Combine(root, "releases", digest + ".dll");
            return File.Exists(path) ? Results.File(path, "application/octet-stream") : Results.NotFound();
        }).AllowAnonymous();
    }

    internal static IResult Bundle(string root, string digest)
    {
        if (digest.Length!=64 || !digest.All(char.IsAsciiHexDigitUpper)) return Results.NotFound();
        var file=new FileInfo(Path.Combine(root,"releases",digest+".zip"));
        return file.Exists && file.Length is >0 and <=1073741824
            ? Results.File(file.FullName,"application/octet-stream",enableRangeProcessing:true) : Results.NotFound();
    }

    internal static IResult StagingManifest(string root, HttpContext context, string platform)
    {
        if (platform is not ("android" or "windows")) return Results.NotFound();
        context.Response.Headers.CacheControl = "no-store";
        var file = new FileInfo(Path.Combine(root, "staging", platform + ".json"));
        return file.Exists && file.Length is > 0 and <= 16384
            ? Results.File(file.FullName, "application/json") : Results.NotFound();
    }

    internal static IResult EffectPack(string root, string digest)
    {
        if (digest.Length != 64 || !digest.All(char.IsAsciiHexDigitUpper)) return Results.NotFound();
        var file = new FileInfo(Path.Combine(root, "packs", digest + ".irlpak"));
        return file.Exists && file.Length is >= 12 and <= 16777216
            ? Results.File(file.FullName, "application/octet-stream") : Results.NotFound();
    }
}

// Publisher replaces the manifest atomically after staging immutable files.
// A transient share violation or malformed replacement keeps the last good policy.
internal sealed class PublishedVersions
{
    readonly string root;
    readonly VersionPolicy baseline;
    internal PublishedVersions(string root,VersionPolicy baseline) {this.root=root; this.baseline=current=baseline;}
    private readonly object gate=new();
    private VersionPolicy current;
    private long nextRead;
    private DateTime? lastWrite;
    internal VersionPolicy Read(bool force=false)
    {
        lock(gate)
        {
            if(!force && Environment.TickCount64<nextRead) return current;
            nextRead=Environment.TickCount64+1000;
            try
            {
                var file=new FileInfo(Path.Combine(root,"manifest.json"));
                if(!file.Exists || file.Length is <1 or >16384 || (!force && lastWrite==file.LastWriteTimeUtc)) return current;
                using var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
                using var doc=System.Text.Json.JsonDocument.Parse(stream);
                if(doc.RootElement.TryGetProperty("policy",out var policy))
                    current=baseline.WithRollout(policy);
                lastWrite=file.LastWriteTimeUtc;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
            {
                if(lastWrite==null) throw new InvalidOperationException("Invalid initial client rollout. Check manifest.json.",e);
                Console.Error.WriteLine("Ignoring unreadable client rollout. Retaining previous version levels.");
            }
            return current;
        }
    }
}

internal sealed record VersionPolicy(Version? Windows, int? Android, bool Strict, Version? WindowsRecommended=null, int? AndroidRecommended=null)
{
    private static Version? DesktopVersion(string value) =>
        Version.TryParse(value, out var v) && v.Build >= 0 && v.Revision < 0 && v.ToString() == value ? v : null;

    private static int? AndroidBuild(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n > 0 && n.ToString(CultureInfo.InvariantCulture) == value ? n : null;

    internal static VersionPolicy Load(IConfiguration config)
    {
        var win = config["ClientVersions:Windows"];
        var android = config["ClientVersions:Android"];
        var strict = config.GetValue<bool>("ClientVersions:Strict");
        Version? windowsMinimum = string.IsNullOrEmpty(win) ? null :
            DesktopVersion(win) ?? throw new InvalidOperationException("Windows minimum must be major.minor.patch.");
        int? androidMinimum = string.IsNullOrEmpty(android) ? null :
            AndroidBuild(android) ?? throw new InvalidOperationException("Android minimum must be a positive versionCode.");
        if (strict && (windowsMinimum == null || androidMinimum == null))
            throw new InvalidOperationException("Configure both minimum versions before enabling strict mode.");
        return new VersionPolicy(windowsMinimum, androidMinimum, strict);
    }

    internal VersionPolicy WithRollout(System.Text.Json.JsonElement data)
    {
        var min=DesktopVersion(data.GetProperty("windowsMinimum").GetString()??"");
        var target=DesktopVersion(data.GetProperty("windowsRecommended").GetString()??"");
        if(min==null || target==null || target<min) throw new InvalidOperationException("Invalid Windows levels.");
        int? android=data.TryGetProperty("androidMinimum",out var a)?a.GetInt32():null;
        int? recommended=data.TryGetProperty("androidRecommended",out var r)?r.GetInt32():null;
        if(android is <=0 || recommended is <=0 || android>recommended)
            throw new InvalidOperationException("Invalid Android levels.");
        var windowsFloor=Windows>min?Windows:min;
        var androidFloor=Android>android?Android:android??Android;
        return this with { Windows=windowsFloor, WindowsRecommended=windowsFloor>target?windowsFloor:target,
            Android=androidFloor, AndroidRecommended=androidFloor>recommended?androidFloor:recommended };
    }

    internal async Task CheckAsync(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path;
        bool game = path.StartsWithSegments("/api/game") || path.StartsWithSegments("/api/world")
                    || path.StartsWithSegments("/realtime");
        bool auth = path.StartsWithSegments("/api/auth");
        if ((Windows == null && Android == null) || (!game && !auth) || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        var headers = context.Request.Headers;
        var platform = headers["X-IRLMMO-Platform"].ToString();
        var version = headers["X-IRLMMO-Version"].ToString();
        // Existing 0.0.76 and earlier Windows HTTP builds have only a product User-Agent.
        // Missing metadata on shared auth must not break browser links or the staff portal.
        const string product = "IRLMMO.Desktop/";
        var ua = headers.UserAgent.ToString();
        if (platform == "" && version == "" && ua.StartsWith(product, StringComparison.OrdinalIgnoreCase))
        {
            platform = "windows";
            version = ua[product.Length..].Split(' ')[0];
        }
        bool allowed = platform switch
        {
            "windows" => Windows == null || DesktopVersion(version) is { } v && v >= Windows,
            "android" => Android == null || AndroidBuild(version) is { } n && n >= Android,
            "" when version == "" => !game || !Strict,
            _ => false
        };
        if (allowed)
        {
            if (platform=="windows" && WindowsRecommended is {} w && DesktopVersion(version) is {} desktop && desktop<w)
                context.Response.Headers["X-IRLMMO-Recommended"]=w.ToString();
            if (platform=="android" && AndroidRecommended is {} target && AndroidBuild(version) is {} build && build<target)
                context.Response.Headers["X-IRLMMO-Recommended"]=target.ToString(CultureInfo.InvariantCulture);
            await next(context);
            return;
        }

        string message = platform switch
        {
            "windows" => $"Desktop {Windows} or newer is required. Reopen the launcher to update.",
            "android" => $"Android build {Android} or newer is required. Update IRLMMO in Google Play.",
            _ => "A supported IRLMMO client version is required. Update the game and try again."
        };
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsJsonAsync(new
        {
            error = "client_update_required",
            message,
            minimumWindows = Windows?.ToString(),
            minimumAndroid = Android, recommendedWindows = WindowsRecommended?.ToString(), recommendedAndroid = AndroidRecommended
        }, context.RequestAborted);
    }
}
