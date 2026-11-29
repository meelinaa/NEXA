using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using NEXA.Infrastructure.Adapters.Capture.Phone;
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
    public void WithoutALocalNetwork_TheSourceCannotBeOpened()
    {
        using PhoneCameraFrameSource source = new(() => null);

        Assert.False(source.Open());
        Assert.Null(source.ConnectUrl);
    }

    // This address belongs to no network adapter, so the server cannot start there.
    [Fact]
    public void WhenTheServerCannotStart_TheSourceCannotBeOpened()
    {
        using PhoneCameraFrameSource source = new(() => IPAddress.Parse("192.0.2.1"));

        Assert.False(source.Open());
        Assert.Null(source.ConnectUrl);
    }

    [Fact]
    public void ConnectUrl_UsesHttpsAndIsOnlyAvailableWhileOpen()
    {
        Assert.Null(_source.ConnectUrl);

        Assert.True(_source.Open());
        Assert.Matches("^https://127\\.0\\.0\\.1:[0-9]+/#[0-9a-f]{32}$", _source.ConnectUrl);

        _source.Dispose();
        Assert.Null(_source.ConnectUrl);
    }

    // If the phone loses its connection, the last image must not be used again. Its hand could otherwise keep clicking.
    [Fact]
    public async Task EveryImage_IsOnlyReturnedOnce()
    {
        Assert.True(_source.Open());
        await SendAsync(width: 64);

        Assert.True(_source.Read(_frame));
        Assert.Equal(64, _frame.Width);
        Assert.False(_source.Read(_frame));
    }

    [Fact]
    public async Task OnlyTheNewestImage_IsReturned()
    {
        Assert.True(_source.Open());
        await SendAsync(width: 64);
        await SendAsync(width: 128);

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

    private async Task SendAsync(int width)
    {
        Uri url = new(_source.ConnectUrl!);
        using Mat image = new(48, width, MatType.CV_8UC3, Scalar.All(100));
        Cv2.ImEncode(".jpg", image, out byte[] file);

        using HttpClient client = new(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate?.Subject == "CN=NEXA phone camera"
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);
        using ByteArrayContent content = new(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        using HttpResponseMessage response = await client.PostAsync(new Uri(url, "/frame"), content);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
