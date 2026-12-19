using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace IRLMMO.Api.Endpoints;

// Public run responses contain only rendering inputs. The authoritative
// TestDungeonLayout and the original editor export remain server-side.
internal static class DungeonPresentation
{
    private sealed record View(DungeonPackage Package, string Hash);
    private static readonly ConditionalWeakTable<DungeonPackage, View> Cache = new();
    internal static DungeonPackage? For(DungeonPackage? package) =>
        package == null ? null : Cache.GetValue(package, Project).Package;
    internal static string Fingerprint(DungeonPackage? package, string fallback) =>
        package == null ? fallback : Cache.GetValue(package, Project).Hash;

    private static JsonObject Fields(JsonNode? node, string names)
    {
        var item = new JsonObject();
        if (node is not JsonObject obj) throw new InvalidDataException("Invalid dungeon record.");
        foreach (var name in names.Split(' '))
            if (obj[name] is JsonValue value) item[name] = value.DeepClone();
        return item;
    }

    private static JsonArray Rows(JsonNode node, string name, Func<JsonNode,JsonNode> select)
    {
        var rows = new JsonArray();
        foreach (var entry in node[name]?.AsArray() ?? throw new InvalidDataException("Missing " + name))
            rows.Add(select(entry ?? throw new InvalidDataException("Null " + name)));
        return rows;
    }

    private static JsonObject Sprite(JsonNode source, string columns)
    {
        var item = Fields(source, columns);
        foreach (var key in new[]{"cell","offset"})
            if (source[key] is JsonObject point) item[key] = Fields(point,"x y");
        if (source["animation"] is JsonObject animation)
        {
            var motion = Fields(animation,"frameMilliseconds");
            motion["frames"] = Rows(animation,"frames", frame => JsonValue.Create(frame.GetValue<int>())!);
            item["animation"] = motion;
        }
        return item;
    }

    private static JsonObject Placement(JsonNode obj)
    {
        var item = Sprite(obj,"id name kind contentId assetId spriteIndex blocksMovement interactable level scale verticalOffsetTiles startsAs aggroMeters");
        if (obj["spriteTiles"] is JsonArray)
            item["spriteTiles"] = Rows(obj,"spriteTiles",part => Sprite(part,"index"));
        return item;
    }

    private static JsonObject Actor(JsonNode source)
    {
        var item = Fields(source,"id");
        var record = source["record"] ?? throw new InvalidDataException("Missing dungeon actor.");
        var view = Fields(record,"id visualAssetKey role description greeting creatureDefinitionId speciesKey variantKey factionKey rank");
        if (record["appearance"] is JsonObject look)
            view["appearance"] = Fields(look,"schemaVersion hairStyle beardStyle eyesStyle browStyle mouthStyle eyewearStyle topStyle bottomStyle glovesStyle bootsStyle helmetStyle backStyle gearRightStyle gearLeftStyle skinColor hairColor beardColor browColor");
        item["record"] = view;
        return item;
    }

    private static View Project(DungeonPackage package)
    {
        var raw = JsonNode.Parse(package.DungeonJson) ?? throw new InvalidDataException("Missing map.");
        var map = raw["dungeon"] ?? throw new InvalidDataException("Missing dungeon.");
        var scene = Fields(map,"name width height metersPerTile");
        foreach (var key in new[]{"entrance","exit"}) scene[key] = Fields(map[key],"x y");
        scene["tiles"] = Rows(map,"tiles",tile => Sprite(tile,"layer assetId index collisionOverride impassableTerrain walkableSurface shadowOverWalls"));
        scene["objects"] = Rows(map,"objects", Placement);
        var art = new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var atlases = Rows(raw,"assets",asset =>
        {
            string name = asset["file"]!.GetValue<string>();
            art[name] = package.Assets[name];
            return Fields(asset,"id file tileWidth tileHeight columns");
        });
        var definitions = JsonNode.Parse(package.LinkedContentJson) ?? throw new InvalidDataException("Missing linked definitions.");
        var ids = scene["objects"]!.AsArray().Select(p => p?["contentId"]?.GetValue<string>()).OfType<string>()
            .Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.Ordinal);
        var actors = new JsonArray();
        foreach (var actor in definitions["definitions"]!.AsArray())
            if (actor?["id"]?.GetValue<string>() is string id && ids.Contains(id)) actors.Add(Actor(actor));
        var dungeon = new JsonObject { ["dungeon"] = scene, ["assets"] = atlases }.ToJsonString();
        var linked = new JsonObject { ["definitions"] = actors }.ToJsonString();
        // Compact JSON has no physical newlines. Android and Windows hash the same UTF-8 bytes.
        return new View(new DungeonPackage(dungeon, linked, art),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dungeon))).ToLowerInvariant());
    }
}
