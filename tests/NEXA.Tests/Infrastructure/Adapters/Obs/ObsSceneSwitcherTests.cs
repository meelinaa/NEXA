using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NEXA.Infrastructure.Adapters.Obs;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Obs;

/// <summary>
/// Tests the connection to OBS with a small WebSocket server that behaves like OBS: login, scene change and a lost
/// connection.
/// </summary>
public sealed class ObsSceneSwitcherTests : IDisposable
{
    // The CI has few CPU cores. While other tests use all threads of the pool, an answer can take several seconds.
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(30);

    private readonly FakeObs _obs = new("secret");

    public void Dispose()
    {
        _obs.Dispose();
    }

    [Fact]
    public async Task WithThePassword_TheSceneIsChanged()
    {
        using ObsSceneSwitcher switcher = new(_obs.Address, "secret", LongEnough);

        switcher.ShowScene("Camera");

        Assert.Equal("Camera", await _obs.ReadSceneAsync());
        Assert.True(switcher.IsConnected);
        Assert.True(_obs.LoginWasCorrect);
        Assert.Equal(0, _obs.EventSubscriptions);
    }

    // The password never goes over the network, only a hash of it
    [Fact]
    public void TheAnswerToTheLogin_IsAHash()
    {
        string answer = ObsSceneSwitcher.CreateAuthentication("secret", "salt", "challenge");

        Assert.Equal(44, answer.Length); // Base64 of 32 bytes
        Assert.DoesNotContain("secret", answer);
        Assert.NotEqual(answer, ObsSceneSwitcher.CreateAuthentication("secret", "salt", "another challenge"));
    }

    // A server that does not confirm the login is not OBS, or it refused the login
    [Fact]
    public async Task WithoutAConfirmedLogin_NothingIsSent()
    {
        _obs.IdentifiedOp = 5;
        using ObsSceneSwitcher switcher = new(_obs.Address, "secret", LongEnough);

        switcher.ShowScene("Camera");
        await WaitUntilAsync(() => _obs.Logins > 0);
        Thread.Sleep(300);

        Assert.False(switcher.IsConnected);
        Assert.True(_obs.IsEmpty);
    }

    [Fact]
    public async Task AWrongPassword_IsRejected()
    {
        using ObsSceneSwitcher switcher = new(_obs.Address, "wrong", LongEnough);

        switcher.ShowScene("Camera");
        await WaitUntilAsync(() => _obs.Logins > 0);
        Thread.Sleep(300);

        Assert.False(switcher.IsConnected);
        Assert.Equal(0, switcher.SentCount);
        Assert.True(_obs.IsEmpty);
    }

    // A lost connection is shown, and the next scene connects again
    [Fact]
    public async Task AfterALostConnection_TheNextSceneConnectsAgain()
    {
        using ObsSceneSwitcher switcher = new(_obs.Address, "secret", LongEnough);
        switcher.ShowScene("One");
        Assert.Equal("One", await _obs.ReadSceneAsync());
        await WaitUntilAsync(() => switcher.SentCount == 1); // Otherwise, "One" could lose the connection instead of "Lost"

        _obs.CloseConnections();
        switcher.ShowScene("Lost");
        await WaitUntilAsync(() => !switcher.IsConnected);

        switcher.ShowScene("Two");
        Assert.Equal("Two", await _obs.ReadSceneAsync());
        Assert.True(switcher.IsConnected);
    }

    [Fact]
    public void WithoutObs_NothingWaits()
    {
        Uri address = _obs.Address;
        _obs.Dispose();
        using ObsSceneSwitcher switcher = new(address, "secret");

        DateTime start = DateTime.UtcNow;
        switcher.ShowScene("Camera");

        Assert.True(DateTime.UtcNow - start < TimeSpan.FromSeconds(1)); // Windows only gives up after about 2 seconds
        Assert.False(switcher.IsConnected);
        Assert.False(new NoObs().IsConnected);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        long start = Stopwatch.GetTimestamp();
        while (!condition() && Stopwatch.GetElapsedTime(start) < LongEnough)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    /// <summary>
    /// A WebSocket server that answers like OBS 28 and later.
    /// </summary>
    private sealed class FakeObs : IDisposable
    {
        private const string Salt = "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=";
        private const string Challenge = "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=";

        private readonly string _password;
        private readonly HttpListener _listener = new();
        private readonly Channel<string> _scenes = Channel.CreateUnbounded<string>();
        private readonly ConcurrentBag<WebSocket> _sockets = [];
        private int _logins;

        public FakeObs(string password)
        {
            _password = password;
            using (TcpListener free = new(IPAddress.Loopback, 0))
            {
                free.Start();
                Address = new Uri($"ws://localhost:{((IPEndPoint)free.LocalEndpoint).Port}/");
            }

            _listener.Prefixes.Add($"http://localhost:{Address.Port}/");
            _listener.Start();
            _ = AcceptAsync();
        }

        public Uri Address { get; }

        public bool LoginWasCorrect { get; private set; }

        public int EventSubscriptions { get; private set; } = -1;

        public int Logins => Volatile.Read(ref _logins);

        public int IdentifiedOp { get; set; } = 2;

        public bool IsEmpty => _scenes.Reader.Count == 0;

        public async Task<string> ReadSceneAsync()
        {
            return await _scenes.Reader.ReadAsync().AsTask().WaitAsync(LongEnough);
        }

        public void CloseConnections()
        {
            foreach (WebSocket socket in _sockets)
            {
                socket.Abort();
            }
        }

        public void Dispose()
        {
            CloseConnections();
            if (_listener.IsListening)
            {
                _listener.Stop();
            }

            _listener.Close();
        }

        private async Task AcceptAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                _ = Task.Run(() => ServeAsync(context));
            }
        }

        private async Task ServeAsync(HttpListenerContext context)
        {
            try
            {
                HttpListenerWebSocketContext webSocket = await context.AcceptWebSocketAsync("obswebsocket.json");
                WebSocket socket = webSocket.WebSocket;
                _sockets.Add(socket);

                await SendAsync(socket, new JsonObject
                {
                    ["op"] = 0,
                    ["d"] = new JsonObject
                    {
                        ["obsWebSocketVersion"] = "5.5.0",
                        ["rpcVersion"] = 1,
                        ["authentication"] = new JsonObject { ["challenge"] = Challenge, ["salt"] = Salt }
                    }
                });

                JsonNode identify = await ReceiveAsync(socket);
                Interlocked.Increment(ref _logins);
                // Computed here again, as the documentation of OBS describes it, so that a mistake in NEXA is noticed
                string secret = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(_password + Salt)));
                string expected = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(secret + Challenge)));
                LoginWasCorrect = identify["d"]?["authentication"]?.GetValue<string>() == expected;
                EventSubscriptions = identify["d"]?["eventSubscriptions"]?.GetValue<int>() ?? -1;
                if (!LoginWasCorrect)
                {
                    await socket.CloseAsync((WebSocketCloseStatus)4009, "Authentication failed", CancellationToken.None);
                    return;
                }

                await SendAsync(socket, new JsonObject { ["op"] = IdentifiedOp, ["d"] = new JsonObject { ["negotiatedRpcVersion"] = 1 } });
                while (socket.State == WebSocketState.Open)
                {
                    JsonNode request = await ReceiveAsync(socket);
                    _scenes.Writer.TryWrite(request["d"]!["requestData"]!["sceneName"]!.GetValue<string>());
                    await SendAsync(socket, new JsonObject
                    {
                        ["op"] = 7,
                        ["d"] = new JsonObject
                        {
                            ["requestType"] = "SetCurrentProgramScene",
                            ["requestId"] = request["d"]!["requestId"]!.GetValue<string>(),
                            ["requestStatus"] = new JsonObject { ["result"] = true, ["code"] = 100 }
                        }
                    });
                }
            }
            catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or OperationCanceledException or HttpListenerException)
            {
                // The connection was closed
            }
        }

        private static async Task SendAsync(WebSocket socket, JsonObject message)
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);
        }

        private static async Task<JsonNode> ReceiveAsync(WebSocket socket)
        {
            byte[] buffer = new byte[4096];
            WebSocketReceiveResult result = await socket.ReceiveAsync(buffer, CancellationToken.None);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException("Closed");
            }

            return JsonNode.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count))!;
        }
    }
}
