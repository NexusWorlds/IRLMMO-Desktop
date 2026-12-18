using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Group only scrolling text. The original event still drives every target's VFX and reaction.
internal sealed class CastFeedback
{
    readonly record struct Key(string Actor,string Type,string Ability,string Effect,string Cast);
    readonly HashSet<Key> shown=[];
    readonly Queue<Key> order=[];
    static Key? Identity(JsonNode e){
        string type=e.Str("eventType"),actor=e.Str("actorParticipantId");
        if(actor==""||type is not ("damage_resolved" or "periodic_damage" or "healing_resolved" or "shield_applied" or "status_applied"))return null;
        var payload=e.At("payload");
        string id=payload.Str("actionId");
        // Status and Chorus shield rows have no action ID but share the resolution timestamp.
        if(id==""||type=="periodic_damage")id=e.Str("occurredAt");
        return id==""?null:new Key(actor,type,e.Str("abilityId"),payload.Str("effectDefinitionId"),id);
    }
    internal JsonNode? Present(JsonNode ev,IEnumerable<JsonNode> recent){
        if(Identity(ev) is not {} key)return ev;
        if(!shown.Add(key))return null;
        order.Enqueue(key);
        if(order.Count>256)shown.Remove(order.Dequeue());
        var hits=recent.Where(e=>Identity(e)==key).ToArray();
        if(hits.Length<2)return ev;
        var copy=ev.DeepClone();
        var p=copy["payload"] as JsonObject;
        if(p==null){p=new JsonObject();copy["payload"]=p;}
        foreach(var field in new[]{"amount","shieldAbsorbed"})p[field]=hits.Sum(e=>e.At("payload").Num(field));
        if(hits.Select(e=>e.At("payload").Str("contactOutcome")).Distinct().Count()>1)p.Remove("contactOutcome");
        p["feedbackTargets"]=hits.Select(e=>e.Str("targetParticipantId")).Where(id=>id!="").Distinct().Count();
        return copy;
    }
}
