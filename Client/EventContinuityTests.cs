using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR;

namespace IRLMMO.Desktop;

internal static class EventContinuityTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        long now=0;
        var gate=new PresenceGate(()=>now,(ms,ct)=>{now+=ms;return Task.CompletedTask;});
        var started=new List<long>();
        var first=new TaskCompletionSource<string>();
        var heartbeat=gate.SendAsync(()=>{started.Add(now);return first.Task;},default);
        var entry=gate.SendAsync(()=>{
            started.Add(now);
            if(started.Count==2)throw new HubException("presence_rate_limited: too quickly");
            return Task.FromResult("accepted");
        },default);
        check(started.Count==1&&!entry.IsCompleted,"combat entry waits for a heartbeat in flight");
        now=80;first.SetResult("ok");await heartbeat;
        check(await entry=="accepted"&&started.SequenceEqual(new long[]{0,380,680}),"presence spacing and bounded retry");
        int tries=0;
        try{await gate.SendAsync(()=>{tries++;throw new HubException("invalid_position");},default);}
        catch(HubException){}
        check(tries==1,"never retry rejected positions");
        var npc=new TaskCompletionSource<HttpResponseMessage>();
        int reads=0;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=request=>{
            if(request.RequestUri!.AbsolutePath=="/api/auth/login")return Task.FromResult(SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"event"}"""));
            if(request.RequestUri!.AbsolutePath.EndsWith("/npcs"))return npc.Task;
            bool locked=++reads!=2;
            return Task.FromResult(SelfTest.Json(locked?"""{"worldState":{"state":"encounter_locked"}}""":"""{"worldState":{"state":"active"}}"""));
        }},"offline-event");
        await client.LoginAsync("fixture@example.invalid","fixture");
        await using var world=new WorldConnection(client,"test");
        var old=world.ActorsAsync("event",default);
        world.BlockUntilWorldStateChecked();
        await world.ReconcileAsync("event",default);
        check(!old.IsCompleted&&world.MovementBlock==null,"server clears movement without waiting for NPCs");
        npc.SetResult(SelfTest.Json("{}"));await old;
        check(world.MovementBlock==null,"stale map response cannot restore combat lock");
        await world.ReconcileAsync("event",default);
        check(world.MovementBlock!=null,"current server encounter lock still blocks WASD");

        using var sprites=new CreatureSprites();
        var entries=JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Content","creatures","creature_visual_catalog.json"))).Rows("entries");
        var keys=entries.Where(e=>e.Str("renderer")=="sprite_sheet"&&e.At("animations").At("idle")!=null)
            .Select(e=>e.Str("visualAssetKey")).Where(key=>key!="enemy.wolf.gray"&&key!="enemy.skeleton.warlord").Take(36);
        int loaded=0;
        foreach(var key in keys)if(await sprites.PrimeIdleAsync(key))loaded++;
        var active=new[]{"enemy.wolf.gray","world_event.bone_rising.skeleton.warden"};
        foreach(var actor in active)foreach(var pose in new[]{"idle","walk"})await sprites.PrimeAsync(actor,pose);
        check(loaded>32&&active.All(actor=>new[]{"idle","walk"}.All(pose=>sprites.PrimeAsync(actor,pose) is {IsCompletedSuccessfully:true,Result:true})),
            "wolf and Warden stay resident after sprite cache saturation");
    }
}
