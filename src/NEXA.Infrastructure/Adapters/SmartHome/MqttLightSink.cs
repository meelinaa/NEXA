using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NEXA.Application.Abstractions;
using Serilog;

namespace NEXA.Infrastructure.Adapters.SmartHome;

/// <summary>
/// Switches and dims a lamp with MQTT 3.1.1, for example through Home Assistant. Only the few packets that are needed
/// are written here, so NEXA needs no additional package.
/// <para>
/// <b>Never late:</b> The commands go out on their own thread with QoS 0. Without a connection, a command is dropped
/// and never sent later. A lamp that switches on minutes after the gesture could surprise anyone in the room.
/// </para>
/// </summary>
public sealed class MqttLightSink : ISmartHomeSink, IDisposable
{
    /// <summary>
    /// How long a connection may take by default before the command is dropped.
    /// </summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    private static readonly ILogger Logger = Log.ForContext<MqttLightSink>();

    private readonly string _host;
    private readonly int _port;
    private readonly string _topic;
    private readonly string _clientId;
    private readonly (string UserName, string Password)? _login;
    private readonly TimeSpan _connectTimeout;
    private readonly Lock _lock = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private string? _pending;
    private TcpClient? _client;
    private volatile bool _isConnected;
    private volatile bool _isDisposed;
    private int _sent;

    /// <summary>
    /// Initializes a new instance of the <see cref="MqttLightSink"/> class.
    /// </summary>
    /// <param name="host">The MQTT server, for example the address of Home Assistant.</param>
    /// <param name="port">The port, usually 1883.</param>
    /// <param name="topic">The topic of the lamp, for example <c>nexa/light/set</c>.</param>
    /// <param name="login">Optional user name and password.</param>
    /// <param name="connectTimeout">Optional longest time for a connection. The default is <see cref="ConnectTimeout"/>.</param>
    public MqttLightSink(string host, int port, string topic, (string UserName, string Password)? login = null, TimeSpan? connectTimeout = null)
    {
        _host = host;
        _port = port;
        _topic = topic;
        _login = login;
        _connectTimeout = connectTimeout ?? ConnectTimeout;
        _clientId = $"nexa-{Environment.ProcessId}";
        _thread = new Thread(Run) { IsBackground = true, Name = "NEXA smart home" };
        _thread.Start();
    }

    /// <inheritdoc />
    public bool IsConnected => _isConnected;

    /// <summary>
    /// Gets how many commands were sent.
    /// </summary>
    public int SentCount => Volatile.Read(ref _sent);

    /// <inheritdoc />
    public void SetLight(bool switchOn) => Send(switchOn ? """{"state":"ON"}""" : """{"state":"OFF"}""");

    /// <inheritdoc />
    public void SetBrightness(int percent)
    {
        // Home Assistant uses 0 to 255 for the brightness of a light with a JSON schema
        int value = (int)Math.Round(Math.Clamp(percent, 0, 100) * 255 / 100.0);
        Send($$"""{"state":"ON","brightness":{{value}}}""");
    }

    /// <summary>
    /// Writes the remaining length of an MQTT packet: 7 bits per byte, the highest bit says that more follow.
    /// </summary>
    /// <param name="length">The length.</param>
    /// <returns>1 to 4 bytes.</returns>
    internal static byte[] EncodeLength(int length)
    {
        List<byte> bytes = [];
        do
        {
            byte digit = (byte)(length % 128);
            length /= 128;
            bytes.Add(length > 0 ? (byte)(digit | 0x80) : digit);
        }
        while (length > 0);

        return [.. bytes];
    }

    /// <summary>
    /// Creates the CONNECT packet. The session is clean, so the server keeps nothing for later, and there is no
    /// keep-alive time, so no pings are needed.
    /// </summary>
    /// <param name="clientId">The name of this client.</param>
    /// <param name="login">Optional user name and password.</param>
    /// <returns>The packet.</returns>
    internal static byte[] CreateConnect(string clientId, (string UserName, string Password)? login)
    {
        List<byte> body = [.. EncodeString("MQTT"), 4];
        byte flags = 0x02; // Clean session
        if (login != null)
        {
            flags |= 0xC0; // User name and password follow
        }

        body.AddRange([flags, 0, 0]); // Keep-alive 0
        body.AddRange(EncodeString(clientId));
        if (login is { } user)
        {
            body.AddRange(EncodeString(user.UserName));
            body.AddRange(EncodeString(user.Password));
        }

        return [0x10, .. EncodeLength(body.Count), .. body];
    }

    /// <summary>
    /// Creates a PUBLISH packet with QoS 0, which the server neither confirms nor keeps.
    /// </summary>
    /// <param name="topic">The topic.</param>
    /// <param name="payload">The message.</param>
    /// <returns>The packet.</returns>
    internal static byte[] CreatePublish(string topic, string payload)
    {
        byte[] body = [.. EncodeString(topic), .. Encoding.UTF8.GetBytes(payload)];
        return [0x30, .. EncodeLength(body.Length), .. body];
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _isDisposed = true;
        _wake.Set();
        _thread.Join(TimeSpan.FromSeconds(3));
        _client?.Dispose();
        _wake.Dispose();
    }

    private static byte[] EncodeString(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return [(byte)(bytes.Length >> 8), (byte)(bytes.Length & 0xFF), .. bytes];
    }

    private void Send(string payload)
    {
        lock (_lock)
        {
            _pending = payload;
        }

        _wake.Set();
    }

    private void Run()
    {
        while (!_isDisposed)
        {
            _wake.WaitOne();
            string? payload;
            lock (_lock)
            {
                payload = _pending;
                _pending = null;
            }

            if (_isDisposed || payload == null)
            {
                continue;
            }

            try
            {
                NetworkStream stream = GetConnection();
                stream.Write(CreatePublish(_topic, payload));
                stream.Flush();
                Interlocked.Increment(ref _sent);
            }
            catch (Exception ex) when (ex is IOException or SocketException or TimeoutException or ObjectDisposedException)
            {
                // The command is dropped on purpose. The next command tries to connect again.
                Disconnect();
                Logger.Warning("The smart home cannot be reached at {Host}:{Port}. The command was dropped: {Error}", _host, _port, ex.Message);
            }
        }
    }

    private NetworkStream GetConnection()
    {
        // A server that has closed the connection makes the socket readable without data. Writing would still seem to
        // work once, and the command would be lost without notice.
        if (_client is { Connected: true } && _isConnected && !(_client.Client.Poll(0, SelectMode.SelectRead) && _client.Available == 0))
        {
            return _client.GetStream();
        }

        Disconnect();
        TcpClient client = new() { SendTimeout = (int)_connectTimeout.TotalMilliseconds, ReceiveTimeout = (int)_connectTimeout.TotalMilliseconds };
        try
        {
            if (!client.ConnectAsync(_host, _port).Wait(_connectTimeout))
            {
                throw new TimeoutException("The connection took too long");
            }

            NetworkStream stream = client.GetStream();
            stream.Write(CreateConnect(_clientId, _login));
            byte[] answer = new byte[4];
            stream.ReadExactly(answer);
            if (answer[0] != 0x20 || answer[3] != 0)
            {
                throw new IOException($"The server refused the connection (code {answer[3]})");
            }

            _client = client;
            _isConnected = true;
            Logger.Information("Connected to the smart home at {Host}:{Port}", _host, _port);
            return stream;
        }
        catch (AggregateException ex) when (ex.InnerException is SocketException socketError)
        {
            client.Dispose();
            throw socketError;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private void Disconnect()
    {
        _isConnected = false;
        _client?.Dispose();
        _client = null;
    }
}
