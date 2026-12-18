using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal sealed record UpdateResult(bool AllowLogin, string Message);
internal static class UpdateCheck
{
    // The release service is not part of Android's current API contract. Never
    // install an executable from an unauthenticated manifest or arbitrary URL.
    public static async Task<UpdateResult> CheckAsync(GameApi api, ClientSettings settings, IProgress<string> progress, CancellationToken ct)
    {
        progress.Report("Contacting the desktop release service…");
        try
        {
            var manifest = await api.SendAsync(HttpMethod.Get, settings.DesktopManifestPath, auth: false, ct: ct);
            var version = manifest.Str("version");
            if (!Version.TryParse(version, out var available)) return new(false, "The desktop release manifest is invalid.");
            if (available > new Version(0, 0, 4))
                return new(false, $"Desktop {available} is available. The signed update installer has not been deployed yet.");
            return new(true, "Desktop client is current.");
        }
        catch (ApiException ex) when (ex.Status == HttpStatusCode.NotFound && !settings.RequireDesktopManifest)
        { return new(true, "Development build: desktop release service is not published yet."); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ApiException or System.IO.InvalidDataException)
        { return new(!settings.RequireDesktopManifest, "Desktop update service unavailable. " + (settings.RequireDesktopManifest ? "Try again." : "Continuing in development mode.")); }
    }
}
