using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NEXA.Infrastructure.Adapters.SmartHome;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.SmartHome;

/// <summary>
/// Tests the MQTT connection to the smart home with a small MQTT server that runs in the test.
/// </summary>
public sealed class MqttLightSinkTests : IDisposable
{
    // The CI has few CPU cores. While other tests use all threads of the pool, an answer can take several seconds.
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(30);

    private readonly FakeMqttServer _server = new();

    public void Dispose()
    {
        _server.Dispose();
    }

    [Theory]
    [InlineData(0, new byte[] { 0x00 })]
    [InlineData(127, new byte[] { 0x7F })]
    [InlineData(128, new byte[] { 0x80, 0x01 })]
    [InlineData(16_383, new byte[] { 0xFF, 0x7F })]
    [InlineData(16_384, new byte[] { 0x80, 0x80, 0x01 })]
    public void TheLength_IsWrittenAsInTheStandard(int length, byte[] expected)
    {
        Assert.Equal(expected, MqttLightSink.EncodeLength(length));
    }

    [Fact]
    public void TheConnection_IsCleanAndWithoutKeepAlive()
    {
        byte[] packet = MqttLightSink.CreateConnect("nexa", null);

        Assert.Equal([0x10, 16, 0, 4, (byte)'M', (byte)'Q', (byte)'T', (byte)'T', 4, 0x02, 0, 0, 0, 4, (byte)'n', (byte)'e', (byte)'x', (byte)'a'], packet);
    }

    [Fact]
    public void ALogin_IsAddedToTheConnection()
    {
        byte[] packet = MqttLightSink.CreateConnect("nexa", ("home", "secret"));

        Assert.Equal(0xC2, packet[9]); // User name, password and a clean session
        Assert.EndsWith("\0\u0004home\0\u0006secret", Encoding.ASCII.GetString(packet));
    }

    [Fact]
    public void AMessage_IsSentWithoutConfirmation()
    {
        byte[] packet = MqttLightSink.CreatePublish("a/b", "{}");

        Assert.Equal([0x30, 7, 0, 3, (byte)'a', (byte)'/', (byte)'b', (byte)'{', (byte)'}'], packet);
    }

    [Fact]
    public async Task TheLamp_IsSwitchedAndDimmed()
    {
        using MqttLightSink sink = new("127.0.0.1", _server.Port, "home/lamp/set", ("home", "secret"), LongEnough);

        sink.SetLight(switchOn: true);
        Assert.Equal(("home/lamp/set", """{"state":"ON"}"""), await _server.ReadAsync());
        sink.SetBrightness(50);
        Assert.Equal(("home/lamp/set", """{"state":"ON","brightness":128}"""), await _server.ReadAsync());
        sink.SetLight(switchOn: false);
        Assert.Equal(("home/lamp/set", """{"state":"OFF"}"""), await _server.ReadAsync());

        Assert.True(sink.IsConnected);
        Assert.Equal(("home", "secret"), _server.Login);
    }

    // A lamp that switches on minutes after the gesture could surprise anyone in the room
    [Fact]
    public async Task AfterTheConnectionWasLost_NoOldCommandIsSent()
    {
        using MqttLightSink sink = new("127.0.0.1", _server.Port, "lamp", connectTimeout: LongEnough);
        sink.SetLight(switchOn: true);
        await _server.ReadAsync();

        _server.Pause();
        sink.SetLight(switchOn: false);
        await WaitUntilAsync(() => _server.Refused == 1);
        Assert.False(sink.IsConnected);
        sink.SetBrightness(10);
        await WaitUntilAsync(() => _server.Refused == 2);

        _server.Resume();
        sink.SetBrightness(70);

        Assert.Equal(("lamp", """{"state":"ON","brightness":178}"""), await _server.ReadAsync()); // 70 % of 255 is 178.5, rounded to even
        Assert.True(_server.IsEmpty);
    }

    [Fact]
    public async Task ARefusedLogin_DropsTheCommand()
    {
        _server.RefuseWith = 5; // Not authorized
        using MqttLightSink sink = new("127.0.0.1", _server.Port, "lamp", ("home", "wrong"), LongEnough);

        sink.SetLight(switchOn: true);
        await WaitUntilAsync(() => _server.Connections > 0);
        Thread.Sleep(200);

        Assert.False(sink.IsConnected);
        Assert.Equal(0, sink.SentCount);
    }

    [Fact]
    public void WithoutAServer_TheCommandIsDropped_AndNothingWaits()
    {
        int port = _server.Port;
        _server.Dispose();
        using MqttLightSink sink = new("127.0.0.1", port, "lamp");

        DateTime start = DateTime.UtcNow;
        sink.SetLight(switchOn: true);

        Assert.True(DateTime.UtcNow - start < TimeSpan.FromSeconds(1)); // Windows only gives up after about 2 seconds
        Assert.False(sink.IsConnected);
    }

    [Fact]
    public void WithoutASetup_NothingIsSent()
    {
        NoSmartHome home = new();

        home.SetLight(switchOn: true);
        home.SetBrightness(50);

        Assert.False(home.IsConnected);
    }

    // Reading changes nothing in Windows, so the test can use the real function
    [Fact]
    public void AMissingLogin_IsNull()
    {
        Assert.Null(new WindowsCredentialStore().Read($"NEXA test {Guid.NewGuid()}"));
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
    /// A small MQTT server that accepts connections and remembers the messages.
    /// </summary>
    private sealed class FakeMqttServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly Channel<(string Topic, string Payload)> _messages = Channel.CreateUnbounded<(string Topic, string Payload)>();
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentBag<TcpClient> _clients = [];
        private volatile bool _paused;
        private int _connections;
        private int _refused;

        public FakeMqttServer()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptAsync();
        }

        public int Port { get; }

        public byte RefuseWith { get; set; }

        public (string UserName, string Password)? Login { get; private set; }

        public int Connections => Volatile.Read(ref _connections);

        public int Refused => Volatile.Read(ref _refused);

        public bool IsEmpty => _messages.Reader.Count == 0;

        public async Task<(string Topic, string Payload)> ReadAsync()
        {
            return await _messages.Reader.ReadAsync().AsTask().WaitAsync(LongEnough);
        }

        // Closes all connections and refuses new ones, like a server that has gone down
        public void Pause()
        {
            _paused = true;
            foreach (TcpClient client in _clients)
            {
                client.Dispose();
            }
        }

        public void Resume()
        {
            _paused = false;
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            foreach (TcpClient client in _clients)
            {
                client.Dispose();
            }
        }

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                if (_paused)
                {
                    client.Dispose();
                    Interlocked.Increment(ref _refused);
                    continue;
                }

                Interlocked.Increment(ref _connections);
                _clients.Add(client);
                // It waits for messages all the time, so it gets its own thread instead of one of the pool
                new Thread(() => Serve(client)) { IsBackground = true }.Start();
            }
        }

        private void Serve(TcpClient client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                byte[] connect = ReadPacket(stream, out _);
                ReadLogin(connect);
                stream.Write([0x20, 0x02, 0x00, RefuseWith]);
                while (!_stop.IsCancellationRequested && RefuseWith == 0)
                {
                    byte[] body = ReadPacket(stream, out byte type);
                    if (type >> 4 == 3)
                    {
                        int topicLength = (body[0] << 8) | body[1];
                        _messages.Writer.TryWrite((Encoding.UTF8.GetString(body, 2, topicLength), Encoding.UTF8.GetString(body, 2 + topicLength, body.Length - 2 - topicLength)));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or EndOfStreamException)
            {
                // The connection was closed
            }
        }

        private void ReadLogin(byte[] connect)
        {
            int index = 10; // After the protocol name, the level, the flags and the keep-alive time
            string ReadString()
            {
                int length = (connect[index] << 8) | connect[index + 1];
                string text = Encoding.UTF8.GetString(connect, index + 2, length);
                index += 2 + length;
                return text;
            }

            _ = ReadString();
            if ((connect[7] & 0xC0) == 0xC0)
            {
                Login = (ReadString(), ReadString());
            }
        }

        private static byte[] ReadPacket(NetworkStream stream, out byte type)
        {
            int first = stream.ReadByte();
            if (first < 0)
            {
                throw new EndOfStreamException();
            }

            type = (byte)first;
            int length = 0;
            int multiplier = 1;
            int digit;
            do
            {
                digit = stream.ReadByte();
                if (digit < 0)
                {
                    throw new EndOfStreamException();
                }

                length += (digit & 0x7F) * multiplier;
                multiplier *= 128;
            }
            while ((digit & 0x80) != 0);

            byte[] body = new byte[length];
            stream.ReadExactly(body);
            return body;
        }
    }
}
