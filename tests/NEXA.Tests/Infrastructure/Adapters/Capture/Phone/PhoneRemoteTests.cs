using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Tests the phone as a remote control: it sees the state of NEXA at once and can stop all gestures, but never
/// switch them on again.
/// </summary>
public sealed class PhoneRemoteTests : IDisposable
{
    private readonly EmergencyStop _emergencyStop = new();
    private readonly RemoteControl _remote;
    private readonly PhoneCameraServer _server;
    private readonly HttpClient _client;
    private readonly string _accessCode;

    public PhoneRemoteTests()
    {
        _remote = new RemoteControl(_emergencyStop);
        _server = new PhoneCameraServer(IPAddress.Loopback, frame => frame.Dispose(), remote: _remote);
        _accessCode = new Uri(_server.ConnectInfo.Url).Fragment[1..];

        SocketsHttpHandler handler = new();
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
            certificate?.GetCertHashString(HashAlgorithmName.SHA256) == _server.ConnectInfo.CertificateFingerprint;
        _client = new HttpClient(handler)
        {
            BaseAddress = new Uri(new Uri(_server.ConnectInfo.Url).GetLeftPart(UriPartial.Authority)),
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    [Fact]
    public async Task ThePhone_CanStopAllGestures()
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, "/stop", _accessCode);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(_emergencyStop.IsActive);
        Assert.Equal(NexaStatus.Stopped, _remote.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0123456789abcdef0123456789abcdef")]
    public async Task WithoutTheAccessCode_NothingIsStopped(string? code)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Post, "/stop", code);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(_emergencyStop.IsActive);
    }

    // Another website in the browser of the phone must not stop NEXA
    [Fact]
    public async Task AnotherWebsite_CannotStop()
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/stop");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessCode);
        request.Headers.Add("Origin", "https://example.com");

        using HttpResponseMessage response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(_emergencyStop.IsActive);
    }

    // Not a single request from the phone can switch the gestures on again
    [Fact]
    public async Task NoRequest_CanLiftTheStop()
    {
        _emergencyStop.Activate();
        string[] paths = ["/stop", "/status", "/start", "/continue", "/reset", "/resume", "/frame", "/", "/stop?continue=1"];
        HttpMethod[] methods = [HttpMethod.Get, HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch];

        foreach (string path in paths)
        {
            foreach (HttpMethod method in methods)
            {
                foreach (string? code in new[] { _accessCode, null })
                {
                    using CancellationTokenSource timeout = new(TimeSpan.FromMilliseconds(500));
                    using HttpRequestMessage request = new(method, path) { Content = new StringContent("continue reset start") };
                    if (code != null)
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code);
                    }

                    try
                    {
                        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        // The status stays open until it is closed
                    }

                    Assert.True(_emergencyStop.IsActive, $"{method} {path}");
                }
            }
        }
    }

    // The page gets every change at once, without loading again
    [Fact]
    public async Task TheState_IsSentAtOnce_WhenItChanges()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/status");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessCode);
        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken), Encoding.UTF8);

        Assert.Equal("data: Active", await ReadLineAsync(reader));
        Assert.Equal(string.Empty, await ReadLineAsync(reader));

        _remote.Report(NexaStatus.Asleep);
        Assert.Equal("data: Asleep", await ReadLineAsync(reader));
        await ReadLineAsync(reader);

        _remote.Stop();
        Assert.Equal("data: Stopped", await ReadLineAsync(reader));
    }

    [Fact]
    public async Task TheState_NeedsTheAccessCode()
    {
        using HttpResponseMessage withoutCode = await SendAsync(HttpMethod.Get, "/status", null);
        using HttpResponseMessage wrongMethod = await SendAsync(HttpMethod.Post, "/status", _accessCode);
        using HttpResponseMessage stopWithGet = await SendAsync(HttpMethod.Get, "/stop", _accessCode);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutCode.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, stopWithGet.StatusCode);
        Assert.False(_emergencyStop.IsActive);
    }

    // The page has a button to stop, but none to continue
    [Fact]
    public async Task ThePage_OnlyOffersToStop()
    {
        string page = await _client.GetStringAsync("/", TestContext.Current.CancellationToken);
        string script = await _client.GetStringAsync("/phone.js", TestContext.Current.CancellationToken);

        Assert.Contains("STOP ALL GESTURES", page);
        Assert.DoesNotContain("continue", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"/stop\"", script);
        Assert.Contains("\"/status\"", script);
    }

    [Fact]
    public async Task WithoutARemoteControl_ThereIsNoStopAndNoState()
    {
        using PhoneCameraServer server = new(IPAddress.Loopback, frame => frame.Dispose());
        SocketsHttpHandler handler = new();
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
            certificate?.GetCertHashString(HashAlgorithmName.SHA256) == server.ConnectInfo.CertificateFingerprint;
        using HttpClient client = new(handler) { BaseAddress = new Uri(new Uri(server.ConnectInfo.Url).GetLeftPart(UriPartial.Authority)) };
        string code = new Uri(server.ConnectInfo.Url).Fragment[1..];

        using HttpRequestMessage request = new(HttpMethod.Post, "/stop");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code);
        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void TheRemoteControl_OnlyReportsChanges()
    {
        int changes = 0;
        _remote.StatusChanged += _ => changes++;

        _remote.Report(NexaStatus.Active);
        _remote.Report(NexaStatus.Asleep);
        _remote.Report(NexaStatus.Asleep);
        _remote.Report(NexaStatus.Active);

        Assert.Equal(2, changes);
    }

    // The main loop tells the phone the state in every pass
    [Fact]
    public void TheEngine_ReportsTheState()
    {
        using EngineHarness app = new();
        app.Vision.GetHands = _ => [HandPoses.Create(HandPose.Pointing)];
        NexaStatus? before = null;
        bool pressed = false;
        app.Keyboard.GetKey = () =>
        {
            if (app.Vision.ProcessedFrames < 3 || pressed)
            {
                return app.Vision.ProcessedFrames >= 8 ? 'q' : -1;
            }

            before = app.Remote.Status;
            pressed = true;
            return 'p';
        };

        app.Run();

        Assert.Equal(NexaStatus.Active, before);
        Assert.Equal(NexaStatus.Stopped, app.Remote.Status);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? code)
    {
        HttpRequestMessage request = new(method, path);
        if (code != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<string?> ReadLineAsync(StreamReader reader)
    {
        return await reader.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
    }
}
