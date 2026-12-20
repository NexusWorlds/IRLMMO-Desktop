using System.IO;
using System.Text;

namespace IRLMMO.Desktop;

// Process totals. Never retain a URL, identity, request parameter or message.
internal sealed class ClientTraffic
{
    internal static readonly ClientTraffic Current=new();
    internal enum Item {
        Creatures,Npcs,Resources,Home,Visitable,Party,Social,Combat,Definitions,Inventory,
        Progression,Objectives,OtherHttp,Presence,Roster,Snapshot,ActionResult,
        ReusedPresence,ReusedNpcs,DeferredHome,ReusedCreatures,CombatFallback,DeferredSocial,
        RosterReceived,HomeMove,HomeHeartbeat,StaleWorld,PresenceRetry,EventWake,CombatReadyLastMs
    }
    readonly long[] counts=new long[Enum.GetValues<Item>().Length];
    readonly long[] bytes=new long[Enum.GetValues<Item>().Length];

    readonly long[] attempts=new long[Enum.GetValues<Item>().Length];
    readonly long[] failed=new long[Enum.GetValues<Item>().Length];
    int enabled;
    internal bool Start()=>Interlocked.Exchange(ref enabled,1)==0;

    internal void CombatReady(long milliseconds)
    {
        if(Volatile.Read(ref enabled)!=0)Interlocked.Exchange(ref counts[(int)Item.CombatReadyLastMs],milliseconds);
    }

    internal void Mark(Item item,long length=0)
    {
        if(Volatile.Read(ref enabled)==0)return;
        Interlocked.Increment(ref counts[(int)item]);
        if(length>0)Interlocked.Add(ref bytes[(int)item],length);
    }

    internal Item? Begin(string path)
    {
        if(Volatile.Read(ref enabled)==0)return null;
        var query=path.IndexOf('?');
        if(query>=0)path=path[..query];
        var item=path switch {
            "/api/game/home"=>Item.Home, "/api/game/home/visitable"=>Item.Visitable,
            "/api/game/party"=>Item.Party, "/api/game/social/state"=>Item.Social,
            "/api/game/combat/definitions"=>Item.Definitions,
            "/api/game/world/inventory"=>Item.Inventory, "/api/game/world/progression"=>Item.Progression,
            "/api/game/objectives"=>Item.Objectives,
            _ when path.StartsWith("/api/game/combat/sessions/",StringComparison.Ordinal)=>Item.Combat,
            _ when path.EndsWith("/creatures",StringComparison.Ordinal)=>Item.Creatures,
            _ when path.EndsWith("/npcs",StringComparison.Ordinal)=>Item.Npcs,
            _ when path.EndsWith("/resources",StringComparison.Ordinal)=>Item.Resources,
            _=>Item.OtherHttp
        };
        Interlocked.Increment(ref attempts[(int)item]);
        return item;
    }

    internal void Response(Item? route,string content,bool success)
    {
        if(route is not {} item)return;
        if(!success)Interlocked.Increment(ref failed[(int)item]);
        Mark(item,Encoding.UTF8.GetByteCount(content));
    }

    internal string Report()
    {
        var output=new StringBuilder("Counter,Count,HttpBodyBytes,Started,Non2xx\r\n");
        foreach(var item in Enum.GetValues<Item>()){
            output.Append(item).Append(',').Append(Interlocked.Read(ref counts[(int)item])).Append(',');
            if((int)item<=(int)Item.OtherHttp)output.Append(Interlocked.Read(ref bytes[(int)item]))
                .Append(',').Append(Interlocked.Read(ref attempts[(int)item]))
                .Append(',').Append(Interlocked.Read(ref failed[(int)item]));
            else output.Append(",,");
            output.AppendLine();
        }
        return output.ToString();
    }

    internal void Export()
    {
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO","Traffic");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,$"Windows-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.csv"),Report());
    }
}

// An acknowledged fight is already usable while joining. A hung join or missing
// first snapshot must still recover independently of the socket's reported state.
internal sealed class CombatJoinWatch(long started)
{
    bool waiting=true;
    long deadline=started+2000;
    // A snapshot can arrive before JoinCombatSession returns the connected hub.
    internal void Received(long now){waiting=false;deadline=now+1000;}
    internal bool DisconnectedPollAllowed(bool connecting,long now)=>!waiting&&(!connecting||now>=deadline);
    internal void Failed()=>deadline=long.MinValue;
    internal bool Due(long now)
    {
        if(!waiting||now<deadline)return false;
        waiting=false;
        return true;
    }
    internal bool Waiting=>waiting;
}

internal sealed class WorldReadSchedule
{
    string homeCell="";
    long homesAt;
    internal bool HomesDue(string cell,long now)
    {
        if(homeCell==cell && now<homesAt)return false;
        homeCell=cell;
        homesAt=now+8000;
        return true;
    }

    internal static int SocialSeconds(bool connected,bool open,bool grouped) =>
        connected&&!open&&!grouped ? 18 : 6;

    internal static bool CanReuseFix(GeoPoint accepted,GeoPoint desired,double lastHeading,double heading,
                                     long elapsed,bool boss) =>
        !boss&&elapsed is >=0 and <950&&accepted==desired&&lastHeading==heading;
}
