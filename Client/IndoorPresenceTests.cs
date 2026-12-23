using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace IRLMMO.Desktop;

internal static class IndoorPresenceTests
{
    // Exercise the real SignalR handshake over an in-memory long poll. No game server or stored credentials.
    internal static async Task Run(Action<bool, string> check)
    {
        var auth = new SelfTest.FakeHandler { Handle = _ => Task.FromResult(SelfTest.Json(
            """{"accessToken":"fixture","refreshToken":"fake","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""")) };
        using var api = new GameApi("https://indoor.invalid", auth, "indoor-fixture");
        await api.LoginAsync("room@example.invalid", "fake");
        using var room = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var posts = new ConcurrentQueue<string>();
        var connections = new List<HubConnection>();
        var online = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int authenticated = 0;
        HubConnection Connect()
        {
            var builder = WorldConnection.PresenceBuilder(api);
            int attempt = connections.Count + 1;
            builder.Services.Configure<HttpConnectionOptions>(options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = inner =>
                {
                    inner.Dispose();
                    return new Poll(async request =>
                    {
                        if (request.RequestUri!.AbsolutePath == "/realtime/presence/negotiate")
                        {
                            if (request.Headers.Authorization?.Parameter == "fixture" &&
                                request.Headers.GetValues("X-IRLMMO-Platform").Single() == "windows")
                                Interlocked.Increment(ref authenticated);
                            if (attempt == 1) return new(HttpStatusCode.ServiceUnavailable);
                            return SelfTest.Json("""{"negotiateVersion":1,"connectionId":"test","connectionToken":"room","availableTransports":[{"transport":"LongPolling","transferFormats":["Text","Binary"]}]}""");
                        }
                        if (request.Method == HttpMethod.Post)
                            posts.Enqueue(await request.Content!.ReadAsStringAsync());
                        return new(HttpStatusCode.OK);
                    }, attempt == 2, online);
                };
            });
            var hub = builder.Build();
            connections.Add(hub);
            return hub;
        }

        var lifetime = WorldConnection.KeepIndoorPresenceAsync(Connect, room.Token);
        try
        {
            await online.Task.WaitAsync(room.Token);
            check(authenticated == 3 && connections.Count == 3,
                "Indoor presence authenticates as Windows after failed startup and a dropped connection");
            check(connections.Count(hub => hub.State == HubConnectionState.Connected) == 1,
                "Room reconnect leaves only one online connection");
        }
        finally
        {
            room.Cancel();
            await lifetime.WaitAsync(TimeSpan.FromSeconds(5));
        }
        check(connections.All(hub => hub.State == HubConnectionState.Disconnected),
            "Leaving the hall drains presence before outdoor or character changes");
        check(posts.Count(p => p.Contains("\"protocol\"")) == 2 && posts.All(p => !p.Contains("\"target\"")),
            "Indoor sessions only handshake and never invoke world movement, location mode or nearby methods");
        await WorldConnection.KeepIndoorPresenceAsync(Connect, room.Token);
        check(connections.Count == 3, "Cancelled room cannot reconnect");
    }

    sealed class Poll(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond, bool drop,
        TaskCompletionSource online) : HttpMessageHandler
    {
        readonly TaskCompletionSource handshake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int polls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method != HttpMethod.Get)
            {
                var reply = await respond(request);
                if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/realtime/presence")
                    handshake.TrySetResult();
                return reply;
            }
            if (++polls == 1) return new(HttpStatusCode.OK);
            if (polls == 2)
            {
                await handshake.Task.WaitAsync(token);
                return new(HttpStatusCode.OK) { Content = new StringContent("{}\u001e") };
            }
            // Give the client time to process the handshake before simulating a server disconnect.
            await Task.Delay(150, token);
            if (drop) return new(HttpStatusCode.NoContent);
            online.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new(HttpStatusCode.NoContent);
        }
    }
}
