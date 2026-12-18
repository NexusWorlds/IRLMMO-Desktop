using System.Text.Json.Nodes;
using System.Globalization;

namespace IRLMMO.Desktop;

internal static class JsonData
{
    public static string Str(this JsonNode? n, string key, string fallback = "") =>
        n is JsonObject o && o[key] is JsonValue v ? v.ToString() : fallback;
    public static double Num(this JsonNode? n, string key, double fallback = 0) =>
        double.TryParse(n.Str(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : fallback;
    public static long Long(this JsonNode? n,string key,long fallback=-1) =>
        long.TryParse(n.Str(key),NumberStyles.Integer,CultureInfo.InvariantCulture,out var i)?i:fallback;
    public static int Int(this JsonNode? n, string key, int fallback = 0) =>
        int.TryParse(n.Str(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;
    public static bool Bool(this JsonNode? n, string key, bool fallback=false) => bool.TryParse(n.Str(key), out var b) ? b : fallback;
    public static JsonNode? At(this JsonNode? n, string key) => n is JsonObject o ? o[key] : null;
    public static IEnumerable<JsonNode> Rows(this JsonNode? n, string key) =>
        n.At(key) is JsonArray a ? a.OfType<JsonObject>() : Enumerable.Empty<JsonNode>();
}
