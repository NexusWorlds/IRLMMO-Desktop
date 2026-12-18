using System.IO;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Adapter for Android CharacterObjectivesSnapshot and QuestLog semantics.
// Completed (but not claimed) objectives stay in the Active tab.
internal sealed class QuestSnapshot
{
    public IReadOnlyList<JsonNode> All { get; }
    public IReadOnlyList<JsonNode> Tracked { get; }
    public int MaximumTracked { get; }
    public string CharacterId { get; }
    private readonly JsonNode source;

    public QuestSnapshot(JsonNode source, string? expectedCharacter = null)
    {
        if (source.At("objectives") is not JsonArray) throw new InvalidDataException("The server did not return a quest snapshot.");
        CharacterId = source.Str("characterId");
        if (!string.IsNullOrWhiteSpace(expectedCharacter) && !string.Equals(expectedCharacter, CharacterId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The quest snapshot belongs to a different adventurer.");
        this.source = source;
        All = source.Rows("objectives").ToArray();
        MaximumTracked = Math.Max(1, source.Int("maximumTrackedObjectives", 1));
        var tracked = All.Where(q => q.Bool("isTracked")).ToArray();
        var keys = (source.At("trackedObjectiveDefinitionKeys") as JsonArray ?? new JsonArray()).OfType<JsonValue>()
            .Select(k => k.ToString()).Append(source.Str("trackedObjectiveDefinitionKey"));
        Tracked = keys.Select(k => tracked.FirstOrDefault(q => string.Equals(Key(q), k, StringComparison.OrdinalIgnoreCase)))
            .OfType<JsonNode>().Concat(tracked).DistinctBy(Key, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public string Signature => $"{MaximumTracked}|{source.At("objectives")?.ToJsonString()}|{string.Join('|', Tracked.Select(Key))}";
    public static string Key(JsonNode q) => q.Str("objectiveDefinitionKey");
    public static bool IsOpen(JsonNode q) => q.Str("status") != "claimed";
    public static bool Trackable(JsonNode q) => IsOpen(q) && !string.IsNullOrWhiteSpace(Key(q));
    public bool CanToggle(JsonNode q) => Trackable(q) && (q.Bool("isTracked") || Tracked.Count < MaximumTracked);
    public static bool Claimable(JsonNode q) => IsOpen(q) && q.Bool("canClaim") && !q.Bool("canTurnIn") && Key(q).Length > 0;
    public IEnumerable<JsonNode> Page(bool completed) => All.Where(q => IsOpen(q) != completed);
    public static string Status(JsonNode q) => !IsOpen(q) ? "Completed" : q.Bool("canTurnIn") ? "Ready to turn in" : Claimable(q) ? "Ready to claim" : "Active";
    public static string Progress(JsonNode q)
    {
        var progress = q.Str("progressText", $"{q.Int("progressCurrent")} / {q.Int("progressRequired", 1)}");
        var target = q.At("target").Str("displayName");
        if (!string.IsNullOrWhiteSpace(target) && !progress.Contains(target, StringComparison.OrdinalIgnoreCase)) progress = target + "  ·  " + progress;
        return progress;
    }
    public static string People(JsonNode q)
    {
        var n = q.At("npcTurnIn");
        var giver = n.Str("grantDisplayName", DisplayId(n.Str("grantNpcDefinitionId")));
        var turnIn = n.Str("turnInDisplayName", DisplayId(n.Str("turnInNpcDefinitionId")));
        var list = new List<string>();
        if (giver.Length > 0 && giver == turnIn) list.Add("Quest giver and turn-in: " + giver);
        else { if (giver.Length > 0) list.Add("Quest giver: " + giver); if (turnIn.Length > 0) list.Add("Turn in to: " + turnIn); }
        if (q.At("target").Str("kind").Contains("npc", StringComparison.OrdinalIgnoreCase) && q.At("target").Str("displayName") is { Length: > 0 } target && target != giver && target != turnIn) list.Add("Objective: " + target);
        return list.Count > 0 ? string.Join('\n', list) : "No NPC listed";
    }
    public static string Rewards(JsonNode q)
    {
        var reward = q.At("reward"); var result = new List<string>();
        if (reward.Num("classExperience") > 0) result.Add(reward.Num("classExperience").ToString("N0") + " class XP");
        if (reward.Num("gold") > 0) result.Add(reward.Num("gold").ToString("N0") + " gold");
        var items = reward.Rows(reward.At("items") is JsonArray ? "items" : "grantedItems");
        result.AddRange(items.Select(i => $"{i.Str("displayName", DisplayId(i.Str("itemDefinitionId")))} × {i.Int("quantity", 1)}"));
        if (reward.Str("unlockClassId") is { Length: > 0 } unlock) result.Add("Unlock " + DisplayId(unlock));
        if (reward.At("starterClassItemDefinitionIds") is JsonArray starter) result.AddRange(starter.OfType<JsonValue>().Select(v => DisplayId(v.ToString())));
        return result.Count > 0 ? string.Join('\n', result) : "No rewards listed";
    }
    private static string DisplayId(string id) => id.Replace('_', ' ').Replace('-', ' ');
    public QuestSnapshot PreviewTrack(string key, bool tracked)
    {
        var copy = source.DeepClone();
        var item = copy.Rows("objectives").FirstOrDefault(q => Key(q) == key) as JsonObject;
        if (item == null || !CanToggle(item)) return this;
        item["isTracked"] = tracked;
        return new QuestSnapshot(copy);
    }
}

internal sealed class QuestApi(GameApi api, string characterId)
{
    public async Task<QuestSnapshot> ReadAsync(CancellationToken ct) => new(await api.GetAsync("/api/game/objectives", ct), characterId);
    public async Task<QuestSnapshot> TrackAsync(string key, bool tracked, CancellationToken ct) =>
        new(await api.PostAsync($"/api/game/objectives/{Uri.EscapeDataString(key)}/track", new { tracked }, ct), characterId);
    public async Task<string> ClaimAsync(string key, CancellationToken ct)
    {
        var result = await api.PostAsync($"/api/game/objectives/{Uri.EscapeDataString(key)}/claim", ct: ct);
        if (!result.Bool("success")) throw new InvalidOperationException(result.Str("message", "The server did not approve this quest reward."));
        return result.Str("message", "Reward claimed by the server.");
    }
}
