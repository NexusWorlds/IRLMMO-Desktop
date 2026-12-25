using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Match Android's projections of authored rules. Reading always uses the server journal.
internal sealed class DungeonInteractions
{
    readonly string mapId;
    readonly Dictionary<string,JsonNode> pages=[];
    readonly Dictionary<string,HashSet<string>> gates=[];
    internal readonly JsonNode[] Props;
    internal readonly bool Journal;
    static bool Contains(JsonNode area,JsonNode cell) {
        int x=cell.Int("x",-1)-area.Int("x"), y=cell.Int("y",-1)-area.Int("y");
        return x>=0 && y>=0 && x<area.Int("width",1) && y<area.Int("height",1);
    }
    internal DungeonInteractions(JsonNode map,JsonNode[] objects) {
        mapId=map.Str("id");
        Journal=map.Rows("stories").Any();
        var areas=map.Rows("stories").Where(n=>n.Str("trigger")=="area").ToArray();
        foreach(var prop in objects.Where(n=>n.Int("kind")==5&&!n.Bool("interactable"))){
            if(prop.At("cell") is {} cell && areas.FirstOrDefault(a=>Contains(a,cell)) is {} area)
                pages[prop.Str("id")]=area;
        }
        Props=objects.Where(n=>pages.ContainsKey(n.Str("id"))).ToArray();
        var switches=objects.Where(o=>o.Int("kind")==3).Select(o=>o.Str("id")).ToHashSet();
        foreach(var rule in map.Rows("rules")){
            var source=rule.Str("sourceId");
            if(rule.Int("trigger")!=0||rule.Int("action")!=0||!switches.Contains(source))continue;
            var gate=rule.Str("targetId");
            if(!gates.TryGetValue(gate,out var inputs))gates[gate]=inputs=[];
            inputs.Add(source);
            if(switches.Contains(rule.Str("requiredSwitchId")))inputs.Add(rule.Str("requiredSwitchId"));
        }
    }
    internal string? Page(string id,JsonNode? here) =>
        here!=null && pages.TryGetValue(id,out var area) && Contains(area,here)
            ? mapId+":"+area.Str("id")+":" : null;
    internal bool Direct(JsonNode m)=>m.Int("kind") switch {
        3=>true,
        4=>!m.Bool("opening")&&(m.Bool("use")||gates.ContainsKey(m.Str("id"))),
        _=>false
    };
    internal string Hint(JsonNode m,JsonNode[] markers){
        string id=m.Str("id");
        var gate=m.Int("kind")==4?id:gates.FirstOrDefault(pair=>pair.Value.Contains(id)).Key;
        if(gate==null||!gates.TryGetValue(gate,out var inputs))return m.Str("name")+" activated";
        var door=markers.FirstOrDefault(n=>n.Str("id")==gate);
        int count=markers.Count(n=>inputs.Contains(n.Str("id"))&&n.Bool("opening"));
        string name=door.Str("name","Gate");
        return door.Bool("opening")?name+" opening":$"{name} · Switches {count}/{inputs.Count}";
    }
}
