using System;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using NEXA.Application.Abstractions;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Obs;

/// <summary>
/// Switches scenes in OBS with its WebSocket interface (version 5, built into OBS since version 28). The WebSocket
/// client of .NET is enough, so NEXA needs no additional package.
/// <para>
/// <b>Login:</b> OBS sends a challenge and a salt, and NEXA answers with a hash of the password, so the password itself
/// never goes over the network. The password comes from the Windows Credential Manager.
/// </para>
/// </summary>
public sealed class ObsSceneSwitcher : ISceneSwitcher, IDisposable
{
    /// <summary>
    /// How long the connection and the login may take by default.
    /// </summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);

    private static readonly ILogger Logger = Log.ForContext<ObsSceneSwitcher>();

    private readonly Uri _address;
    private readonly string? _password;
    private readonly TimeSpan _connectTimeout;
    private readonly Lock _lock = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private string? _pending;
    private ClientWebSocket? _socket;
    private volatile bool _isConnected;
    private volatile bool _isDisposed;
    private int _sent;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObsSceneSwitcher"/> class.
    /// </summary>
    /// <param name="address">The address of OBS, for example <c>ws://localhost:4455</c>.</param>
    /// <param name="password">Optional password of the WebSocket server in OBS.</param>
    /// <param name="connectTimeout">Optional longest time for the connection and the login. The default is <see cref="ConnectTimeout"/>.</param>
    public ObsSceneSwitcher(Uri address, string? password, TimeSpan? connectTimeout = null)
    {
        _address = address;
        _password = password;
        _connectTimeout = connectTimeout ?? ConnectTimeout;
        _thread = new Thread(Run) { IsBackground = true, Name = "NEXA OBS" };
        _thread.Start();
    }

    /// <inheritdoc />
    public bool IsConnected => _isConnected;

    /// <summary>
    /// Gets how many scene changes were sent.
    /// </summary>
    public int SentCount => Volatile.Read(ref _sent);

    /// <inheritdoc />
    public void ShowScene(string sceneName)
    {
        lock (_lock)
        {
            _pending = sceneName;
        }

        _wake.Set();
    }

    /// <summary>
    /// Computes the answer to the login of OBS: Base64(SHA256(Base64(SHA256(password + salt)) + challenge)).
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt from OBS.</param>
    /// <param name="challenge">The challenge from OBS.</param>
    /// <returns>The answer.</returns>
    internal static string CreateAuthentication(string password, string salt, string challenge)
    {
        string secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _isDisposed = true;
        _wake.Set();
        _thread.Join(TimeSpan.FromSeconds(3));
        _socket?.Dispose();
        _wake.Dispose();
    }

    private void Run()
    {
        while (!_isDisposed)
        {
            _wake.WaitOne();
            string? scene;
            lock (_lock)
            {
                scene = _pending;
                _pending = null;
            }

            if (_isDisposed || scene == null)
            {
                continue;
            }

            try
            {
                using CancellationTokenSource timeout = new(_connectTimeout);
                ClientWebSocket socket = GetConnection(timeout.Token);
                JsonObject request = new()
                {
                    ["op"] = 6,
                    ["d"] = new JsonObject
                    {
                        ["requestType"] = "SetCurrentProgramScene",
                        ["requestId"] = Guid.NewGuid().ToString(),
                        ["requestData"] = new JsonObject { ["sceneName"] = scene }
                    }
                };
                SendAsync(socket, request, timeout.Token).GetAwaiter().GetResult();

                // The answer shows whether the scene exists. Reading it also notices a closed connection.
                JsonNode answer = ReceiveAsync(socket, timeout.Token).GetAwaiter().GetResult();
                Interlocked.Increment(ref _sent);
                if (answer["d"]?["requestStatus"]?["result"]?.GetValue<bool>() != true)
                {
                    Logger.Warning("OBS did not show the scene {Scene}: {Comment}", scene, answer["d"]?["requestStatus"]?["comment"]?.ToString());
                }
            }
            catch (Exception ex) when (ex is WebSocketException or IOException or OperationCanceledException or JsonException or InvalidDataException)
            {
                // A lost connection is shown in the HUD. The next gesture tries again.
                Disconnect();
                Logger.Warning("OBS cannot be reached at {Address}. The scene was not changed: {Error}", _address, ex.Message);
            }
        }
    }

    private ClientWebSocket GetConnection(CancellationToken cancellation)
    {
        if (_socket is { State: WebSocketState.Open } && _isConnected)
        {
            return _socket;
        }

        Disconnect();
        ClientWebSocket socket = new();
        socket.Options.AddSubProtocol("obswebsocket.json");
        try
        {
            socket.ConnectAsync(_address, cancellation).GetAwaiter().GetResult();
            JsonNode hello = ReceiveAsync(socket, cancellation).GetAwaiter().GetResult();
            if (hello["op"]?.GetValue<int>() != 0)
            {
                throw new InvalidDataException("OBS did not say hello");
            }

            // No events are needed, so OBS sends only the answers to the requests
            JsonObject identify = new() { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (hello["d"]?["authentication"] is JsonNode authentication)
            {
                identify["authentication"] = CreateAuthentication(
                    _password ?? string.Empty,
                    authentication["salt"]!.GetValue<string>(),
                    authentication["challenge"]!.GetValue<string>());
            }

            SendAsync(socket, new JsonObject { ["op"] = 1, ["d"] = identify }, cancellation).GetAwaiter().GetResult();
            JsonNode identified = ReceiveAsync(socket, cancellation).GetAwaiter().GetResult();
            if (identified["op"]?.GetValue<int>() != 2)
            {
                throw new InvalidDataException("OBS did not accept the login");
            }

            _socket = socket;
            _isConnected = true;
            Logger.Information("Connected to OBS at {Address}", _address);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async System.Threading.Tasks.Task SendAsync(ClientWebSocket socket, JsonObject message, CancellationToken cancellation)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(message.ToJsonString());
        await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellation).ConfigureAwait(false);
    }

    private static async System.Threading.Tasks.Task<JsonNode> ReceiveAsync(ClientWebSocket socket, CancellationToken cancellation)
    {
        using MemoryStream message = new();
        byte[] buffer = new byte[4096];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, cancellation).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException($"OBS closed the connection ({result.CloseStatusDescription})");
            }

            message.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return JsonNode.Parse(message.ToArray()) ?? throw new InvalidDataException("OBS sent an empty message");
    }

    private void Disconnect()
    {
        _isConnected = false;
        _socket?.Dispose();
        _socket = null;
    }
}
