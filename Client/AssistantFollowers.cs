using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    // Party membership, identity and ordering are authoritative. Visual positions
    // never go into world movement, radar, occupancy or proximity requests.
    string assistantOwner="";
    JsonNode[] assistantRows=[];
    readonly Dictionary<string,JsonNode> visibleAssistants=new(StringComparer.OrdinalIgnoreCase);
    Action<JsonNode>? assistantClick;
    readonly Dictionary<string,FollowerTrack> assistantTracks=new(StringComparer.OrdinalIgnoreCase);

    internal void SetAssistants(string owner,JsonNode? party,Action<JsonNode> select){
        assistantOwner=owner;assistantClick=select;
        assistantRows=party.Rows("members").Where(m=>m.Str("memberKind").Equals("party_assistant",StringComparison.OrdinalIgnoreCase)
            &&m.Str("assistantSummonerCharacterId")!=""&&m.Str("characterId")!=""&&m.Int("assistantFormationIndex")>0)
            .OrderBy(m=>m.Int("assistantFormationIndex")).ToArray();
        RefreshActorPositions(Environment.TickCount64);
    }
    IEnumerable<WorldActor> AssistantActors(WorldActor local,IEnumerable<WorldActor> remote,IEnumerable<WorldActor> pets,long now){
        visibleAssistants.Clear();
        if(Spectral){assistantTracks.Clear();return [];}
        var leaders=new Dictionary<string,WorldActor>(StringComparer.OrdinalIgnoreCase){[assistantOwner]=local};
        var space=new FollowerSpace();
        space.Reserve(Pixel(local.Point,Zoom));
        foreach(var player in remote){
            if(!player.Ghost)leaders.TryAdd(player.Id,player);
            space.Reserve(Pixel(player.Point,Zoom));
        }
        foreach(var pet in pets)space.Reserve(Pixel(pet.Point,Zoom),pet.Kind=="class_pet"?66:44,62);
        // Prefer the party snapshot when both streams describe the same assistant.
        var rows=assistantRows.Concat(remote.Where(p=>!p.Ghost).SelectMany(p=>Nearby?.Assistants(p.Id)??[]))
            .DistinctBy(m=>m.Str("characterId"),StringComparer.OrdinalIgnoreCase);
        var actors=new List<WorldActor>();
        foreach(var group in rows.GroupBy(m=>m.Str("assistantSummonerCharacterId"),StringComparer.OrdinalIgnoreCase)){
            if(!leaders.TryGetValue(group.Key,out var lead))continue;
            var owner=Pixel(lead.Point,Zoom);
            int index=0;
            foreach(var member in group){
                string id=member.Str("characterId"),name=member.Str("displayName");
                visibleAssistants.Add(id,member);
                if(!assistantTracks.TryGetValue(id,out var track)||track.Owner!=group.Key||track.Zoom!=Zoom)
                    assistantTracks[id]=track=new FollowerTrack(id,group.Key,Zoom);
                var foot=track.FollowParty(owner,lead.Moving,lead.FacingRight,index++,name,space,now,
                    group:followers.Groups.ForOwner(lead.Id,now));
                var actor=new WorldActor(name,track.ToGeo(foot),"assistant",id,member.At("effectiveAppearance"),
                    track.Right,Moving:track.Placement.Walking(now),Level:member.Int("level",1));
                actors.Add(actor);
            }
        }
        space.FitBadges(now);
        foreach(string id in assistantTracks.Keys.Where(k=>!visibleAssistants.ContainsKey(k)).ToArray())assistantTracks.Remove(id);
        return actors;
    }

    JsonNode? AssistantMember(WorldActor actor)=>visibleAssistants.GetValueOrDefault(actor.Id);
    internal bool SelectMercenary(Point point){
        // The avatar frames overlap at phone spacing. Resolve the nearest
        // center first so a hire further down the line is still selectable.
        foreach(var actor in presentedActors.Where(a=>a.Kind=="assistant")
            .OrderBy(a=>(ActorScreenPoint(a)-new Vector(0,22)-point).LengthSquared)){
            var p=ActorScreenPoint(actor);
            if(!new Rect(p.X-21,p.Y-52,42,56).Contains(point))continue;
            var member=AssistantMember(actor);
            if(member==null||!member.Str("displayName").StartsWith("[ai] ",StringComparison.Ordinal)||
                !assistantOwner.Equals(member.Str("assistantSummonerCharacterId"),StringComparison.OrdinalIgnoreCase))continue;
            ClearSelection();assistantClick?.Invoke(member);return true;
        }
        return false;
    }
    // Keep both Android badges centered on the same foot, indoors and out.
    internal void DrawAssistantBadges(DrawingContext dc,string displayName,int level,string roleKey,Point foot,bool overhead){
        FormattedText Format(string text,double size)=>new(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,
            Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
        var role=Format(roleKey.ToUpperInvariant(),8);
        var name=Format(level>0?$"{displayName} \u00b7 Lv {level}":displayName,9);
        double span=Math.Min(176,Math.Max(role.Width+10,name.Width+12));
        var stack=FollowerSpace.Badge(foot,span,overhead);
        void Badge(FormattedText label,double y,double height,double pad,string fill,string stroke,double radius){
            double width=Math.Min(176,label.Width+2*pad);
            label.MaxTextWidth=width-2*pad;
            var box=new Rect(stack.X+(span-width)/2,stack.Y+y,width,height);
            dc.DrawRoundedRectangle(UiCatalog.Brush(null,"",fill),new Pen(UiCatalog.Brush(null,"",stroke),1),box,radius,radius);
            dc.DrawText(label,new(box.Left+pad,box.Top+(height-label.Height)/2));
        }
        Badge(role,0,18,5,"#E134455C","#DCBDD0EB",7);
        Badge(name,22,24,6,"#D71F2630","#DC97B0CF",8);
    }
}
