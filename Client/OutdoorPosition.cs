using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IRLMMO.Desktop;

internal sealed record OutdoorPosition(string Anchor, GeoPoint Origin, GeoPoint Position)
{
    internal const double RadiusMeters = 500;
    internal bool Valid => Anchor is "home" or "last_gps" or "victoria"
        && Origin.Valid && Position.Valid && Origin.Distance(Position) <= RadiusMeters;

    internal Movement CreateMovement()
    {
        var movement = new Movement(Origin, RadiusMeters);
        movement.Restore(Position);
        return movement;
    }
}

// Local to this Windows user and game identity. No passwords or tokens are stored.
internal sealed class OutdoorPositionStore
{
    private readonly byte[] scope;
    private readonly string path;
    private OutdoorPosition? lastSaved;

    internal OutdoorPositionStore(Uri server, string account, string character, string? directory = null)
    {
        scope = SHA256.HashData(Encoding.UTF8.GetBytes($"{server.AbsoluteUri}\n{account}\n{character}"));
        directory ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "IRLMMO.Desktop", "Outdoor");
        path = Path.Combine(directory, Convert.ToHexString(scope) + ".bin");
    }

    internal OutdoorPosition? Read(GeoPoint? home)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = ProtectedData.Unprotect(File.ReadAllBytes(path), scope, DataProtectionScope.CurrentUser);
            var saved = JsonSerializer.Deserialize<OutdoorPosition>(json);
            if (saved is not { Valid: true }) return null;
            // A new, relocated or removed Home must establish its anchor on the server again.
            if (home is {} current)
            {
                if (saved.Anchor != "home" || current.Distance(saved.Origin) > 1) return null;
                saved = saved with { Origin = current };
                if (!saved.Valid) return null;
            }
            else if (saved.Anchor == "home") return null;
            return lastSaved = saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            return null;
        }
    }

    internal void Save(OutdoorPosition value)
    {
        if (!value.Valid || value == lastSaved) return;
        var temp = path + ".tmp";
        try
        {
            var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(value), scope, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
            lastSaved = value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Local preference failures must never interrupt presence or sign-out.
        }
    }
}
