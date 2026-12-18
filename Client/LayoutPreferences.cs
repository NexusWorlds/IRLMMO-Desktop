using System.IO;
using System.Text.Json;
using System.Windows;

namespace IRLMMO.Desktop;

// Desktop-only preferences; contains no account identity, credentials or game data.
internal sealed class LayoutPreferences(string path)
{
    public static LayoutPreferences Default => new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IRLMMO", "Desktop", "window-layout.json"));
    private static readonly HashSet<string> Names = ["Progress", "Character", "Inventory", "Quests", "Talents", "Abilities", "Settings", "Social", "Guild", "Trade", "DungeonQueue"];
    private sealed record Coordinates(double X, double Y);

    public Dictionary<string, Point> Load()
    {
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, Coordinates>>(File.ReadAllText(path));
            return values?.Where(kv => Names.Contains(kv.Key) && kv.Value != null && double.IsFinite(kv.Value.X) && double.IsFinite(kv.Value.Y))
                .ToDictionary(kv => kv.Key, kv => new Point(kv.Value.X, kv.Value.Y)) ?? new();
        }
        catch (Exception) { return new(); }
    }

    public void Save(IReadOnlyDictionary<string, Point> positions)
    {
        try
        {
            var values = positions.Where(kv => Names.Contains(kv.Key) && double.IsFinite(kv.Value.X) && double.IsFinite(kv.Value.Y))
                .ToDictionary(kv => kv.Key, kv => new Coordinates(kv.Value.X, kv.Value.Y));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(values));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception) { /* A read-only settings directory must not block play. */ }
    }
}
