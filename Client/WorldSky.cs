using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal sealed record SkyPhase(long StartedMs,double From,bool Night) {
    internal bool Moving(long now)=>StartedMs>0 && now-StartedMs<30000;
    internal double Minute(long now){
        if(StartedMs==0)return now%7200000/60000d;
        long elapsed=Math.Max(0,now-StartedMs);
        if(elapsed>=30000)return ((Night?85d:10d)+(elapsed-30000)%7200000/60000d)%120;
        double remaining=1-elapsed/30000d;
        return Night?85-10*(1-From)*remaining:10-10*From*remaining;
    }
}

internal static class WorldSky {
    internal sealed record Snapshot(SkyPhase Phase,long ServerMs,long Tick) {
        internal long Now=>ServerMs+(Environment.TickCount64-Tick);
    }
    internal static volatile Snapshot? Current;
    internal static double? Minute=>Current is {} s?s.Phase.Minute(s.Now):null;
    internal static bool Moving=>Current is {} s&&s.Phase.Moving(s.Now);
    internal static bool ToNight=>WorldLight.Minute is >=5 and <80;
    internal static void Accept(JsonNode node){
        var now=node.Long("serverMs");var start=node.Long("startedMs");var from=node.Num("from",-1);
        if(now<=0||start<0||start>now||from is <0 or >1||node.At("night")==null)return;
        if(Current is {} prior && (start<prior.Phase.StartedMs||now<=prior.ServerMs))return;
        Current=new(new(start,from,node.Bool("night")),now,Environment.TickCount64);
    }
    static long retryAt;
    internal static async Task Refresh(GameApi api,CancellationToken ct,bool force=false){
        long now=Environment.TickCount64;
        if(!force&&(now<retryAt||Current is {} s&&now-s.Tick<60000))return;
        retryAt=now+30000;
        try{
            var sky=await api.GetAsync("/api/game/sky",ct);
            if(!ct.IsCancellationRequested)Accept(sky);
        }catch(Exception){/* Older servers use HTTP Date. Retry on a later social refresh. */}
    }
}

public sealed partial class MainWindow {
    async Task ChangeSky(long expectedStart,bool toNight){
        if(!CanOpenGameTools||!SelfAccess.Sky||assistantBusy||socialBusy||changingRoom||WorldSky.Moving||
            worldLifetime==null||api==null||preview&&!api.IsOfflineFixture)return;
        var ct=worldLifetime.Token;
        var session=api.SessionId;
        assistantBusy=true;
        try{
            var state=await api.PostAsync("/api/game/staff/sky",new{expectedStart,toNight},ct);
            if(ct.IsCancellationRequested||session!=api?.SessionId)return;
            WorldSky.Accept(state);
            ShowInteractionNotice(!state.Bool("changed")?"The sky has already changed. Reopen Admin.":
                state.Bool("night")?"Sunset started for everyone.":"Sunrise started for everyone.");
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception ex){if(!ct.IsCancellationRequested&&session==api?.SessionId)ShowInteractionNotice(ex.Message);}
        finally{if(!ct.IsCancellationRequested)assistantBusy=false;}
    }
}
