using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace IRLMMO.Desktop;

// IRLP v1. The embedded pack remains the fallback for an optional signed replacement.
// Only rebuild the RIFF wrapper for a sheet on a decoded-cache miss.
internal sealed class CombatEffectPack
{
    internal const int MaxBytes = 16 * 1024 * 1024;
    readonly Dictionary<string, ReadOnlyMemory<byte>> entries = new(StringComparer.Ordinal);
    static readonly Lazy<CombatEffectPack> installed = new(Load);
    static CombatEffectPack? replacement;
    internal static CombatEffectPack Installed => replacement ?? installed.Value;
    // Called once during the updater, before any gameplay sheet can be cached.
    internal static void SelectForLaunch(CombatEffectPack? selected) => replacement = selected;
    internal void ValidateSheets(System.Text.Json.Nodes.JsonNode? presentation=null)
    {
        foreach (var entry in (presentation??AndroidPresentation.Data)["sheets"]!.AsObject())
        {
            var spec = entry.Value!;
            using var input = Open(spec.Str("file"));
            var bitmap = UiCatalog.Decode(input);
            int cols = spec.Int("cols"), rows = (spec.Int("count") + cols - 1) / cols;
            if (bitmap.PixelWidth != cols * spec.Int("width") || bitmap.PixelHeight != rows * spec.Int("height"))
                throw new InvalidDataException("Incompatible combat sheet dimensions.");
        }
    }
    internal int Count => entries.Count;

    internal static Stream Resource(string name) =>
        typeof(CombatEffectPack).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidDataException("Missing embedded effect pack resource.");

    static CombatEffectPack Load()
    {
        using var pin = new StreamReader(Resource("combat-vfx.sha256"));
        using var input = Resource("combat-vfx.irlpak");
        return Read(input, Convert.FromHexString(pin.ReadToEnd().Trim()));
    }

    CombatEffectPack() {}

    internal static CombatEffectPack Read(Stream input, byte[] expectedHash)
    {
        if (input.Length is < 12 or > MaxBytes) throw new InvalidDataException("Invalid effect pack length.");
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(expectedHash))
            throw new InvalidDataException("Combat pack hash mismatch.");
        var pack = new CombatEffectPack();
        var data = bytes.AsSpan();
        if (!data[..4].SequenceEqual("IRLP"u8) || BinaryPrimitives.ReadInt32BigEndian(data[4..]) != 1 ||
            BinaryPrimitives.ReadInt32BigEndian(data[8..]) != 34)
            throw new InvalidDataException("Unsupported combat pack.");
        int cursor = 12;
        for (int i = 0; i < 34; ++i)
        {
            if (data.Length - cursor < 36) throw new InvalidDataException("Truncated effect entry.");
            string id = Convert.ToHexString(data.Slice(cursor, 32));
            int size = BinaryPrimitives.ReadInt32BigEndian(data[(cursor + 32)..]);
            cursor += 36;
            if (size < 8 || size > 4 * 1024 * 1024 - 12 || size > data.Length - cursor ||
                !pack.entries.TryAdd(id, bytes.AsMemory(cursor, size)))
                throw new InvalidDataException("Invalid or duplicate effect entry.");
            cursor += size;
        }
        if (cursor != data.Length) throw new InvalidDataException("Trailing effect pack data.");
        return pack;
    }

    internal Stream Open(string path)
    {
        string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        if (!entries.TryGetValue(id, out var chunks))
            throw new InvalidDataException("Unknown combat sheet.");
        var bytes = new byte[12 + chunks.Length];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), chunks.Length + 4);
        "WEBP"u8.CopyTo(bytes.AsSpan(8));
        chunks.Span.CopyTo(bytes.AsSpan(12));
        return new MemoryStream(bytes, writable: false);
    }
}
