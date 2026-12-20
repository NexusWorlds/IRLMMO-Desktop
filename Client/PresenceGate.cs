using Microsoft.AspNetCore.SignalR;

namespace IRLMMO.Desktop;

// Heartbeats, combat entry and travel share the same server presence budget.
internal sealed class PresenceGate(Func<long>? clock=null,Func<int,CancellationToken,Task>? delay=null)
{
    readonly SemaphoreSlim gate=new(1,1);
    readonly Func<long> now=clock??(()=>Environment.TickCount64);
    readonly Func<int,CancellationToken,Task> wait=delay??Task.Delay;
    long? completed;

    public async Task<string> SendAsync(Func<Task<string>> write,CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try{
            for(int attempt=0;;attempt++){
                if(completed is long last){
                    long remaining=last+300-now();
                    if(remaining>0)await wait((int)remaining,ct);
                }
                ct.ThrowIfCancellationRequested();
                try{return await write();}
                catch(HubException ex) when(attempt==0&&ex.Message.Contains("presence_rate_limited",StringComparison.Ordinal)){
                    // A previous connection can still own the interval. Retry only presence.
                    ClientTraffic.Current.Mark(ClientTraffic.Item.PresenceRetry);
                }
                finally{completed=now();}
            }
        }finally{gate.Release();}
    }
}
