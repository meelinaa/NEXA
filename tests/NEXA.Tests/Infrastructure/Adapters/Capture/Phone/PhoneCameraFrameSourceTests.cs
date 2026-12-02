using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading.Tasks;
using NEXA.Application.Abstractions;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Tests <see cref="PhoneCameraFrameSource"/> with its real server, which is only reachable from this PC.
/// </summary>
public sealed class PhoneCameraFrameSourceTests : IDisposable
{
    private readonly PhoneCameraFrameSource _source = new(() => IPAddress.Loopback);
    private readonly Mat _frame = new();

    public void Dispose()
    {
        _source.Dispose();
        _frame.Dispose();
    }

    // An earlier version showed an address that only worked on this PC, even though the phone could not reach it.
    [Fact]
    public void WithoutALocalNetwork_AnErrorIsShown()
    {
        using LogEntries log = LogEntries.Collect();
        using PhoneCameraFrameSource source = new(() => null);

        Assert.False(source.Open());
        Assert.Null(source.ConnectInfo);
        Assert.Contains("same network as the phone", Assert.Single(log.Messages));
    }

    // This address belongs to no network adapter, so the server cannot start there.
    [Fact]
    public void WhenTheServerCannotStart_TheSourceCannotBeOpened()
    {
        using PhoneCameraFrameSource source = new(() => IPAddress.Parse("192.0.2.1"));

        Assert.False(source.Open());
        Assert.Null(source.ConnectInfo);
    }

    [Fact]
    public void ConnectInfo_UsesHttpsAndIsOnlyAvailableWhileOpen()
    {
        Assert.Null(_source.ConnectInfo);

        ConnectInfo info = Open();
        Assert.Matches("^https://127\\.0\\.0\\.1:[0-9]+/#[0-9a-f]{32}$", info.Url);

        _source.Dispose();
        Assert.Null(_source.ConnectInfo);
    }

    // The QR code must not appear again after a lost connection, for example while the user shares the screen.
    [Fact]
    public async Task AfterAPhoneHasConnected_TheQrCodeIsNoLongerNeeded()
    {
        ConnectInfo info = Open();
        await SendAsync(info, width: 64);

        Assert.True(_source.Read(_frame));
        Assert.False(_source.Read(_frame)); // As if the connection was lost

        Assert.Null(_source.ConnectInfo);
    }

    // If the phone loses its connection, the last image must not be used again. Its hand could otherwise keep clicking.
    [Fact]
    public async Task EveryImage_IsOnlyReturnedOnce()
    {
        await SendAsync(Open(), width: 64);

        Assert.True(_source.Read(_frame));
        Assert.Equal(64, _frame.Width);
        Assert.False(_source.Read(_frame));
    }

    [Fact]
    public async Task OnlyTheNewestImage_IsReturned()
    {
        ConnectInfo info = Open();
        await SendAsync(info, width: 64);
        await SendAsync(info, width: 128);

        Assert.True(_source.Read(_frame));
        Assert.Equal(128, _frame.Width);
        Assert.False(_source.Read(_frame));
    }

    [Fact]
    public void WithoutAnyImage_ReadReturnsFalse()
    {
        Assert.False(_source.Read(_frame));

        Assert.True(_source.Open());
        Assert.False(_source.Read(_frame));
    }

    // The phone camera also brings the remote control, so the phone can stop NEXA
    [Fact]
    public async Task ThePhone_CanStopNexa()
    {
        NEXA.Application.Gestures.EmergencyStop emergencyStop = new();
        using PhoneCameraFrameSource source = new(() => IPAddress.Loopback, new NEXA.Application.Gestures.RemoteControl(emergencyStop));
        Assert.True(source.Open());
        Uri url = new(source.ConnectInfo!.Url);
        using HttpClient client = new(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == source.ConnectInfo.CertificateFingerprint
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);

        using HttpResponseMessage response = await client.PostAsync(new Uri(url, "/stop"), null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(emergencyStop.IsActive);
    }

    private ConnectInfo Open()
    {
        Assert.True(_source.Open());
        return Assert.IsType<ConnectInfo>(_source.ConnectInfo);
    }

    private static async Task SendAsync(ConnectInfo info, int width)
    {
        Uri url = new(info.Url);
        using Mat image = new(48, width, MatType.CV_8UC3, Scalar.All(100));
        Cv2.ImEncode(".jpg", image, out byte[] file);

        using HttpClient client = new(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == info.CertificateFingerprint
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);
        using ByteArrayContent content = new(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        using HttpResponseMessage response = await client.PostAsync(new Uri(url, "/frame"), content);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
