using System.Text;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using IRLMMO.Api.Endpoints;

int count=0;
void Check(bool pass, string title)
{
    if(!pass)throw new Exception(title);
    Console.WriteLine("PASS "+title);
    count++;
}
var path=args.Single();
var source=File.ReadAllText(Path.Combine(path,"dungeon.json"));
var full=JsonNode.Parse(source)!;
var linked=JsonNode.Parse(File.ReadAllText(Path.Combine(path,"linked-content.json")))!;
var assets=full["assets"]!.AsArray().Select(n=>n!["file"]!.GetValue<string>()).Distinct()
    .ToDictionary(name=>name,name=>File.ReadAllBytes(Path.Combine(path,"assets",name)));
assets.Add("authoring-only",new byte[]{0});
full["dungeon"]!["tiles"]![0]!["cell"]!["privateField"]="server-only";
linked["definitions"]!.AsArray().Add(JsonNode.Parse("""{"id":"missing","record":{"greeting":"server-only"}}"""));
var original=new DungeonPackage(full.ToJsonString(),linked.ToJsonString(),assets);
var result=DungeonPresentation.For(original)!;
Check(ReferenceEquals(result,DungeonPresentation.For(original)),"cached per loaded package");
Check(DungeonPresentation.For(null)==null&&DungeonPresentation.Fingerprint(null,"original")=="original","staff and bundled fallback");
Check(!result.Assets.ContainsKey("authoring-only") && assets.Count==result.Assets.Count+1,"only referenced atlases");
var projected=JsonNode.Parse(result.DungeonJson)!;
var map=projected["dungeon"]!;
var actors=JsonNode.Parse(result.LinkedContentJson)!["definitions"]!.AsArray();
Check(!result.DungeonJson.Contains("server-only")&&!result.LinkedContentJson.Contains("server-only"),"unreferenced actor and nested server data omitted");
Check(full["rewardPolicy"]!=null && full["dungeon"]!["encounters"]!=null && projected["rewardPolicy"]==null && map["encounters"]==null,"original unchanged and no reward or encounter tables");
Check(actors.Count==3 && actors.All(d=>d!["record"]!["loot"]==null && d["record"]!["stats"]==null && d["record"]!["abilities"]==null),"no linked combat definitions");
Check(map["tiles"]!.AsArray().Count==286 && map["objects"]!.AsArray().Count==10,"map geometry retained");
Check(map["exit"]!["x"]!.GetValue<int>()==55 && map["entrance"]!["x"]!.GetValue<int>()==51,"Android entrance and exit");
Check(actors.Any(a=>a!["record"]!["appearance"]!=null)&&actors.Any(a=>a!["record"]!["visualAssetKey"]?.ToString()=="enemy.walker.box"),"Phil and Bob artwork retained");
var wire=result.DungeonJson.Replace("\r\n","\n").Replace("\n","\r\n");
Check(DungeonPresentation.Fingerprint(original,"invalid")==Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(wire))),"Windows and Android canonical fingerprint");
var futureMap=full["dungeon"]!;
futureMap["name"]="Future dungeon";
futureMap["id"]="new-layout";
futureMap["newServerRule"]="server-only";
var obj=futureMap["objects"]!.AsArray().First(n=>n!["kind"]!.GetValue<int>()==0)!;
obj["contentId"]="unseen-enemy";
obj["newSecret"]="server-only";
linked["definitions"]!.AsArray().Add(JsonNode.Parse("""{"id":"unseen-enemy","record":{"id":"unseen-enemy","visualAssetKey":"enemy.new","futureReward":{"item":"server-only"}}}"""));
var future=new DungeonPackage(full.ToJsonString(),linked.ToJsonString(),assets);
var projectedFuture=DungeonPresentation.For(future)!;
Check(projectedFuture.DungeonJson.Contains("Future dungeon") && projectedFuture.LinkedContentJson.Contains("enemy.new") &&
    !projectedFuture.DungeonJson.Contains("server-only") && !projectedFuture.LinkedContentJson.Contains("server-only"),
    "unseen dungeon and actor IDs work, unknown fields excluded");
Check(DungeonPresentation.Fingerprint(future,"")!=DungeonPresentation.Fingerprint(original,""),"different maps use distinct presentation hashes");
Console.WriteLine($"{count} server projection checks passed.");
namespace IRLMMO.Api.Endpoints
{
    internal sealed record DungeonPackage(string DungeonJson, string LinkedContentJson, IReadOnlyDictionary<string, byte[]> Assets);
}
