using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    JsonNode[] observations=[];
    readonly Dictionary<string,(JsonNode Event,JsonNode Creature)> eventMembers=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,EventMotion> eventMotion=new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<WorldActor>? lastEventRoster;
    WorldActor[] projectedRoster=[];

    internal Action<Point>? BoneArrival;
    internal JsonNode[] FieldEvents {
        get=>observations;
        set{
            observations=value;eventMembers.Clear();
            foreach(var instance in value){
                if(instance.Str("status").ToLowerInvariant() is not ("active" or "resolution_grace"))continue;
                foreach(var member in instance.Rows("creatures")){
                    string id=member.Str("creatureSpawnId");
                    if(string.IsNullOrWhiteSpace(id)||member.Str("status").Equals("defeated",StringComparison.OrdinalIgnoreCase)||
                       member.Int("phaseNumber",instance.Int("currentPhase"))!=instance.Int("currentPhase"))continue;
                    eventMembers.TryAdd(id,(instance,member));
                }
            }
            lastEventRoster=null;
            RefreshActorPositions(Environment.TickCount64);
            if(selected is {kind:"creature"})_ = Selection();
            InvalidateVisual();
        }
    }

    sealed record EventMotion(GeoPoint From,GeoPoint To,long Start){
        internal GeoPoint At(long now){
            double f=Math.Clamp((now-Start)/900d,0,1);
            return new(From.Latitude+(To.Latitude-From.Latitude)*f,From.Longitude+(To.Longitude-From.Longitude)*f);
        }
    }
    // Keep the real marker position for interaction distance. Only rendering interpolates.
    GeoPoint DrawPosition(WorldActor a)=>a.Creature?.WorldEvent==true&&eventMotion.TryGetValue(a.Id,out var m)?
        m.At(Environment.TickCount64):a.Point;

    IReadOnlyList<WorldActor> ProjectedRoster(long now){
        if(ReferenceEquals(lastEventRoster,Actors))return projectedRoster;
        lastEventRoster=Actors;
        var roster=new List<WorldActor>(Actors.Count);
        var visible=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ordinary=0;
        foreach(var actor in Actors){
            if(actor.Kind!="creature"){roster.Add(actor);continue;}
            if(actor.Creature is not {WorldEvent:true} info){
                if(ordinary++<54)roster.Add(actor);
                continue;
            }
            if(visible.Count>=12||!eventMembers.TryGetValue(actor.Id,out var entry)||!visible.Add(actor.Id))continue;
            var member=entry.Creature;
            double scale=member.Num("presentationScale",1);
            var rank=member.Str("rank",info.Rank).Trim().ToLowerInvariant();
            roster.Add(actor with {Creature=info with {Rank=rank,EventScale=double.IsFinite(scale)?Math.Clamp(scale,1,2):1}});
            if(!eventMotion.TryGetValue(actor.Id,out var motion)||actor.Point!=motion.To){
                if(motion==null&&IsBone(entry.Event)&&!dungeonZoom&&!Spectral)
                    BoneArrival?.Invoke(Project(actor.Point,MapFocus()));
                var from=motion?.At(now)??actor.Point;
                eventMotion[actor.Id]=new(from.Distance(actor.Point)>=120?actor.Point:from,actor.Point,now);
            }
        }
        foreach(string id in eventMotion.Keys.Where(id=>!visible.Contains(id)).ToArray())eventMotion.Remove(id);
        return projectedRoster=roster.ToArray();
    }
    internal bool CurrentEventTarget(WorldActor actor,bool assist){
        var current=FindActor("creature",actor.Id);
        return current?.Creature is {WorldEvent:true} info&&info.CanFight(current,Position)&&
            eventMembers.ContainsKey(actor.Id)&&info.StateVersion==actor.Creature?.StateVersion&&
            info.ActiveEncounter==actor.Creature.ActiveEncounter&&assist==(info.ActiveEncounter!="");
    }
}

internal sealed partial class CreatureSprites
{
    // Android CreatureRankBadgeView draws in a 16 dp box, anchored to the nameplate.
    static void EventRank(DrawingContext dc,string rank,Rect label){
        if(rank is not ("boss" or "world_boss" or "elite" or "rare_elite"))return;
        bool boss=rank is "boss" or "world_boss";
        // Keep the Android offset unless the measured Windows text reaches the badge.
        var center=new Point(Math.Min(label.X+label.Width/2-54,label.X-7),label.Y+9);
        Point P(double x,double y)=>center+new Vector(x*16,y*16);
        Point[] points=boss?[P(-.38,.25),P(-.30,-.18),P(-.08,.02),P(0,-.32),P(.08,.02),P(.30,-.18),P(.38,.25)]:
            [P(0,-.38),P(.35,0),P(0,.38),P(-.35,0)];
        var path=new StreamGeometry();
        using(var g=path.Open()){
            g.BeginFigure(points[0],true,true);g.PolyLineTo(points[1..],true,true);
        }
        dc.DrawGeometry(UiCatalog.Brush(null,"",boss?"#F0BE48":"#D67648"),
            new Pen(UiCatalog.Brush(null,"",boss?"#FFECA0":"#FFCE99"),1.25){LineJoin=PenLineJoin.Round},path);
    }
}
