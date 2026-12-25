using System.Text.Json.Nodes;
using System.Windows;
namespace IRLMMO.Desktop;

internal sealed class NpcPatrol(JsonNode npc)
{
    readonly Point[] path=npc.Rows("walkPath").Select(c=>new Point(c.Int("x"),c.Int("y"))).ToArray();
    readonly int[] ends=Timings(npc);
    static int[] Timings(JsonNode npc){
        var result=new int[npc.Rows("walkPath").Count()];
        var times=npc.At("walkTimes") as JsonArray;
        int total=0;
        for(int i=0;i<result.Length;i++){
            int ms=times?.Count==result.Length?times[i]?.GetValue<int>()??1000:1000;
            result[i]=total+=ms is >=500 and <=4000?ms:1000;
        }
        return result;
    }
    Point[] pursuit=[];
    long travel;
    int stepMs=500;
    long Travel(long now)=>travel+(paused?0:Math.Clamp(now-stamp,0,2200));
    long stamp=-1,phase,stopAt=long.MaxValue;
    bool paused=true;
    internal bool Temporary=>npc.Int("kind")==0&&path.Length==0&&npc.At("patrolLeader")==null;
    internal bool Right=true;
    internal long SpokeAt,Slot=-1;
    internal string Line="";
    long At(long now)=>Math.Min(stopAt,phase+(paused?0:Math.Clamp(now-stamp,0,2200)));
    internal void Sync(JsonNode row,long now){
        pursuit=row.Rows("pursuit").Select(c=>new Point(c.Num("x"),c.Num("y"))).ToArray();
        stepMs=Math.Clamp(row.Int("stepMs",500),50,500);
        travel=Math.Max(0,row.Long("travel"));
        var time=row.Long("elapsed");
        bool hold=row.Bool("paused");
        stopAt=row.At("stopAt")==null?long.MaxValue:row.Long("stopAt");
        phase=stopAt!=long.MaxValue||stamp<0||hold||paused||Math.Abs(At(now)-time)>120?time:(At(now)*3+time)/4;
        stamp=now;paused=hold;
        if(hold)Line="";
    }
    internal void Speak(long slot,string text,long now){Slot=slot;Line=text;SpokeAt=now;}
    internal bool Moving(long now){
        if(paused||now-stamp>=2200)return false;
        if(pursuit.Length==0)return path.Length>1&&At(now)<stopAt;
        int i=(int)(Travel(now)/stepMs);
        return i<pursuit.Length-1&&(pursuit[i+1]-pursuit[i]).LengthSquared>.00002;
    }
    internal Point? Position(long now){
        if(path.Length<2&&pursuit.Length==0||stamp<0)return null;
        if(pursuit.Length>0){
            long ms=Travel(now);
            int step=(int)Math.Min(ms/stepMs,pursuit.Length-1);
            if(step==pursuit.Length-1)return pursuit[step];
            var change=pursuit[step+1]-pursuit[step];
            if(Math.Abs(change.X)>.006)Right=change.X>0;
            return pursuit[step]+change*(ms%stepMs/(double)stepMs);
        }
        int time=(int)(At(now)%ends[^1]);
        int i=Array.BinarySearch(ends,time+1);
        if(i<0)i=~i;
        int start=i==0?0:ends[i-1];
        var delta=path[(i+1)%path.Length]-path[i];
        if(delta.X!=0)Right=delta.X>0;
        return path[i]+delta*((time-start)/(double)(ends[i]-start));
    }
}
internal sealed partial class DungeonMap
{
    internal readonly Dictionary<string,NpcPatrol> Patrols=[];
    internal (int,int) ActorCell(JsonNode actor){
        if(Patrols.GetValueOrDefault(actor.Str("id"))?.Position(Environment.TickCount64) is {} point)
            return ((int)(point.X+.5),(int)(point.Y+.5));
        return (actor.At("cell").Int("x"),actor.At("cell").Int("y"));
    }
}
public sealed partial class MainWindow
{
    sealed partial class DungeonRun
    {
        string? talkingTo;
        long renewAt;
        async Task NotifyNpc(string action,string id){
            if(!Current)return;
            var body=Body(action);body["targetId"]=id;
            try{await client.PostAsync(test?TestPath:Path,body,host.worldLifetime!.Token);}
            catch(Exception ex)when(ex is not OutOfMemoryException){System.Diagnostics.Debug.WriteLine(ex.Message);}
        }
        void KeepConversation(){
            if(talkingTo is not {} id||!Current)return;
            if(!host.panels.ContainsKey("NPC")||!dialogueOpen){
                talkingTo=null;_=NotifyNpc("npcClose",id);
            }else if(Environment.TickCount64>=renewAt){
                renewAt=Environment.TickCount64+7000;_=NotifyNpc("npcKeep",id);
            }
        }
        void SyncPatrols(JsonNode data){
            long now=Environment.TickCount64;
            var clocks=data.Rows("npcClocks").ToArray();
            foreach(var (key,value) in Map.Patrols.ToArray())
                if(value.Temporary&&!clocks.Any(row=>row.Str("id")==key))Map.Patrols.Remove(key);
            foreach(var row in clocks){
                string id=row.Str("id");
                var actor=Map.Objects.FirstOrDefault(a=>a.Str("id")==id&&a.Int("kind") is 0 or 1);
                if(actor==null)continue;
                if(!Map.Patrols.TryGetValue(id,out var patrol))Map.Patrols[id]=patrol=new(actor);
                patrol.Sync(row,now);
                if(row.Str("line") is not {Length:>0} line||row.Bool("paused")||patrol.Slot==row.Long("slot"))continue;
                var (x,y)=Map.ActorCell(actor);
                if(!Map.Seen(x,y)||Map.Defeated.Contains(id))continue;
                var key=$"npc:{view.Local.Id}:{id}:{row.Long("slot")}";
                patrol.Speak(row.Long("slot"),line,now);
                host.chat?.NpcSpeech(key,actor.Str("name"),line);
            }
        }
    }
}
