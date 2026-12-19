using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace IRLMMO.Desktop;

// Only the current signed manifest may select an external pack. No persisted
// path or "current" file is trusted. Absent descriptor means use the bundle.
internal static class EffectUpdates
{
    internal static async Task<CombatEffectPack> Stage(string root, EffectRelease release,
        Func<CancellationToken,Task<Stream>> open, Action<UpdateStep> show, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(root);
        await using var exclusive = new FileStream(Path.Combine(root,"effects.lock"), FileMode.OpenOrCreate,
            FileAccess.Write, FileShare.None);
        string current = Path.Combine(root,"effects.irlpak");
        string previous = Path.Combine(root,"previous.irlpak");
        string part = Path.Combine(root,"effects.part");
        byte[] expected = Convert.FromHexString(release.Sha256);

        async Task<CombatEffectPack> Validate(string path)
        {
            show(new("Checking combat effects", "Verifying 34 effect sheets"));
            return await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
                if (stream.Length != release.Bytes) throw new InvalidDataException();
                var pack = CombatEffectPack.Read(stream, expected);
                pack.ValidateSheets();
                ct.ThrowIfCancellationRequested();
                return pack;
            }, ct);
        }

        try
        {
            foreach (string path in new[] {current, previous})
            {
                if (!File.Exists(path)) continue;
                try { return await Validate(path); }
                catch (InvalidDataException) { /* Other revision or damaged cache. */ }
            }
            const string title = "Updating combat effects";
            show(new(title, "Downloading the signed pack", 0));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await using (var source = await open(timeout.Token))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long count = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    count += n;
                    if (count > release.Bytes) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0,n),timeout.Token);
                    double fraction = (double)count / release.Bytes;
                    show(new(title, $"{count / 1048576d:F1} of {release.Bytes / 1048576d:F1} MB   {Math.Floor(fraction*100)}%", fraction));
                }
                if (count != release.Bytes) throw new InvalidDataException();
            }
            var verified = await Validate(part);
            ct.ThrowIfCancellationRequested();
            if (File.Exists(current)) File.Replace(part,current,previous);
            else File.Move(part,current);
            return verified;
        }
        finally { File.Delete(part); }
    }

    internal static async Task<string> Prepare(string root, EffectRelease? effects,
        Func<CancellationToken,Task<Stream>> open, Action<UpdateStep> show, CancellationToken ct)
    {
        CombatEffectPack.SelectForLaunch(null);
        if (effects == null) return "";
        try
        {
            CombatEffectPack.SelectForLaunch(await Stage(root,effects,open,show,ct));
            return "Combat effects are up to date.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or HttpRequestException or OperationCanceledException or FormatException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            // This optional art can never satisfy a required executable update.
            return "The effects update failed. Using built-in effects. Reopen the game to retry.";
        }
    }
}
