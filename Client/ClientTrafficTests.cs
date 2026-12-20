namespace IRLMMO.Desktop;

internal static class ClientTrafficTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        var join=new CombatJoinWatch(50);
        check(join.Waiting&&!join.Due(2049),"bootstrap does not race an HTTP poll against SignalR");
        join.Received(120);
        check(!join.DisconnectedPollAllowed(true,220)&&join.DisconnectedPollAllowed(true,1120)&&
              join.DisconnectedPollAllowed(false,221),"snapshot before join completion avoids an opening poll and retains hung-join recovery");
        check(!join.Waiting&&!join.Due(9999),"first accepted snapshot cancels startup fallback");
        var hung=new CombatJoinWatch(50);
        check(hung.Due(2050)&&!hung.Due(2051),"silent combat join triggers one deadline fallback");
        var failed=new CombatJoinWatch(50);
        failed.Failed();
        check(failed.Due(51),"failed combat join can recover on next tick");

        var p=new GeoPoint(48,-123);
        check(WorldReadSchedule.CanReuseFix(p,p,0,0,949,false),"same just-accepted outdoor position is reusable");
        check(!WorldReadSchedule.CanReuseFix(p,p,0,0,950,false)&&
              !WorldReadSchedule.CanReuseFix(p,p,0,90,2,false)&&
              !WorldReadSchedule.CanReuseFix(p,new GeoPoint(48.0001,-123),0,0,2,false)&&
              !WorldReadSchedule.CanReuseFix(p,p,0,0,2,true),"heartbeat, turn, movement and boss fixes still publish");
        var plan=new WorldReadSchedule();
        check(plan.HomesDue("A",0)&&!plan.HomesDue("A",1000)&&plan.HomesDue("A",8000)&&
              plan.HomesDue("B",8010),"event refresh does not multiply home reads or mask a cell crossing");
        check(WorldReadSchedule.SocialSeconds(true,false,false)==18&&
              WorldReadSchedule.SocialSeconds(false,false,false)==6&&
              WorldReadSchedule.SocialSeconds(true,true,false)==6&&
              WorldReadSchedule.SocialSeconds(true,false,true)==6,"only defer closed solo social panels on a live hub");
        var meter=new ClientTraffic();
        check(meter.Begin("/secret/creatures")==null&&meter.Start()&&!meter.Start(),"traffic totals start only on request");
        meter.Response(meter.Begin("/secret/creatures"),"é",true);
        meter.Response(meter.Begin("/secret?id=private"),"hidden",false);
        check(meter.Report().Contains("OtherHttp,1,6,1,1"),"record non-success responses without retaining the body");
        check(meter.Report().Contains("Creatures,1,2")&&!meter.Report().Contains("secret")&&
              !meter.Report().Contains("hidden"),"response counters measure UTF-8 without retaining private strings");

        int npcs=0, creatures=0;
        using var api=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=req=>{
            var path=req.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return Task.FromResult(SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"traffic"}"""));
            if(path.EndsWith("/npcs")){
                npcs++;
                return Task.FromResult(SelfTest.Json("""{"npcs":[]}"""));
            }
            if(!path.EndsWith("/creatures"))throw new InvalidOperationException(path);
            creatures++;
            return Task.FromResult(SelfTest.Json("""{"worldState":{"state":"active"},"creatures":[]}"""));
        }},"offline-traffic");
        await api.LoginAsync("fixture@example.invalid","fixture");
        await using var world=new WorldConnection(api,"traffic");
        await world.ActorsAsync("A",default);
        await world.ActorsAsync("A",default,true);
        check(npcs==1&&creatures==2,"hostility reads creatures again while a same-cell NPC projection is fresh");
        await world.ActorsAsync("B",default,true);
        check(npcs==2&&creatures==3,"urgent cell change reads both projections");
        await world.ReconcileAsync("B",default);
        await world.ActorsAsync("B",default,true);
        check(npcs==3&&creatures==4,"return creates a new epoch and reuses one fresh unlocked projection");
        await world.ActorsAsync("B",default,true);
        check(npcs==3&&creatures==5,"the next combat check goes back to the server");
        await world.ReconcileAsync("B",default);
        world.BlockUntilWorldStateChecked();
        await world.ActorsAsync("B",default,true);
        check(npcs==4&&creatures==7,"new movement block rejects all pre-lock projections");
    }
}
