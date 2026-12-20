using System.IO;
using System.Net;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// One completed interaction per run. No movement, partial strokes, tokens or local reward.
internal sealed class DungeonGatherRecovery
{
    readonly string run,layout;
    readonly GatherJournal? journal;
    GatherRequest? stored;
    int retries;
    long next;
    internal bool Blocked { get; private set; }
    internal bool Pending=>stored!=null;
    internal bool Recovering {get;private set;}

    internal DungeonGatherRecovery(Uri server,string user,string character,string run,string layout,bool staff,
        bool memory=false,string? folder=null)
    {
        this.run=run;this.layout=layout;
        if(memory)return;
        journal=new(server,user,$"indoor\n{character}\n{staff}\n{run}\n{layout}",folder);
        try{
            stored=journal.Read().SingleOrDefault();
            if(stored!=null && (!Valid(stored.Evidence)||stored.Evidence.Str("clientActionId")!=stored.ActionId||
                stored.Evidence.Str("targetId")!=stored.Spawn || stored.Evidence.Str("interactionSessionId")!=stored.SessionId))
                Blocked=true;
        }catch(Exception){Blocked=true;}
    }

    bool Valid(JsonObject body)=>body.Str("action")=="finishHarvest" && body.Str("runId")==run &&
        body.Str("layoutSha256")==layout && body.Str("targetId").Length>0 &&
        Guid.TryParse(body.Str("clientActionId"),out var id)&&id!=Guid.Empty &&
        body.Str("interactionSessionId").Length>0 && body.Int("harvestIndex",-1)>=0 &&
        body.At("interactionEvidence").At("strokes") is JsonArray {Count:3};

    internal bool Save(JsonObject body)
    {
        if(Blocked||Pending||!Valid(body))return false;
        var data=new GatherRequest(body.Str("targetId"),body.Str("clientActionId"),body.Str("interactionSessionId"),body.DeepClone().AsObject());
        try{journal?.Save(data);}
        catch(Exception){Blocked=true;return false;}
        stored=data;retries=0;next=long.MaxValue;Recovering=false;
        return true;
    }
    internal JsonObject? Take(long now,bool manual=false)
    {
        if(Blocked||stored==null||!manual&&now<next)return null;
        next=long.MaxValue;Recovering=true;
        return stored.Evidence.DeepClone().AsObject();
    }
    internal void Defer(long now)
    {
        if(stored!=null)next=retries++ switch {0=>now+3000,1=>now+12000,2=>now+30000,_=>long.MaxValue};
    }
    internal void Complete(JsonObject sent)
    {
        if(stored==null || stored.ActionId!=sent.Str("clientActionId"))return;
        try{journal?.Remove(stored);}
        catch(Exception){Blocked=true;}
        stored=null;
    }
    internal static bool Rejected(Exception error)=>error is ApiException response &&
        (GatherRequest.Definitive(response.Code) ||
         response.Status==HttpStatusCode.Conflict && response.Code=="test_dungeon_unavailable" ||
         response.Status==HttpStatusCode.BadRequest && response.Code=="unknown_test_dungeon_action");
}
