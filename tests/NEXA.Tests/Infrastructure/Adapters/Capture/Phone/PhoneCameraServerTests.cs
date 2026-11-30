using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using NEXA.Application.Abstractions;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Tests the real HTTPS server, especially its protection. It is only reachable from this PC and uses a free port.
/// </summary>
public sealed class PhoneCameraServerTests : IDisposable
{
    private static readonly byte[] ValidImage = CreateImage(".jpg", 640, 480);

    // This PC can use every address that starts with 127, so it can act like two phones
    private static readonly IPAddress Phone = IPAddress.Loopback;
    private static readonly IPAddress OtherPhone = IPAddress.Parse("127.0.0.2");

    private readonly ConcurrentQueue<Size> _receivedFrames = new();
    private readonly PhoneCameraServer _server;
    private readonly HttpClient _client;
    private readonly HttpClient _otherClient;
    private readonly string _accessCode;

    public PhoneCameraServerTests()
    {
        _server = new PhoneCameraServer(IPAddress.Loopback, frame =>
        {
            _receivedFrames.Enqueue(frame.Size());
            frame.Dispose();
        });

        _accessCode = new Uri(_server.ConnectInfo.Url).Fragment[1..];
        _client = CreateClient(Phone);
        _otherClient = CreateClient(OtherPhone);
    }

    public void Dispose()
    {
        _client.Dispose();
        _otherClient.Dispose();
        _server.Dispose();
    }

    // --------------------------------------------------------------- Website

    [Theory]
    [InlineData("/", "text/html", "<title>NEXA phone camera</title>")]
    [InlineData("/phone.css", "text/css", "color-scheme")]
    [InlineData("/phone.js", "text/javascript", "getUserMedia")]
    public async Task Website_IsAvailableOverHttps(string path, string expectedType, string expectedText)
    {
        using HttpResponseMessage response = await _client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedType, response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(expectedText, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // The code must only be in the QR code. Otherwise, everyone in the network could read it from the website.
    [Theory]
    [InlineData("/")]
    [InlineData("/phone.js")]
    public async Task Website_DoesNotContainTheAccessCode(string path)
    {
        Assert.DoesNotContain(_accessCode, await _client.GetStringAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/frame")]
    [InlineData("/unknown")]
    public async Task EveryAnswer_HasSecurityHeadersAndNoCors(string path)
    {
        using HttpResponseMessage response = await _client.GetAsync(path, TestContext.Current.CancellationToken);
        Dictionary<string, string> headers = response.Headers.ToDictionary(header => header.Key, header => string.Join(", ", header.Value));

        Assert.StartsWith("default-src 'none'", headers["Content-Security-Policy"]);
        Assert.Contains("frame-ancestors 'none'", headers["Content-Security-Policy"]);
        Assert.Equal("nosniff", headers["X-Content-Type-Options"]);
        Assert.Equal("no-store", headers["Cache-Control"]);
        Assert.Equal("no-referrer", headers["Referrer-Policy"]);
        Assert.Equal("same-origin", headers["Cross-Origin-Resource-Policy"]);
        Assert.DoesNotContain(headers.Keys, name => name.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
        Assert.False(headers.ContainsKey("Server"));
    }

    [Theory]
    [InlineData("GET", "/unknown", HttpStatusCode.NotFound)]
    [InlineData("GET", "/../appsettings.json", HttpStatusCode.NotFound)]
    [InlineData("GET", "/%2e%2e/appsettings.json", HttpStatusCode.NotFound)]
    [InlineData("POST", "/", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/frame", HttpStatusCode.MethodNotAllowed)]
    [InlineData("OPTIONS", "/frame", HttpStatusCode.MethodNotAllowed)]
    public async Task OtherPathsAndMethods_AreRejected(string method, string path, HttpStatusCode expected)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), path);
        using HttpResponseMessage response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    // ---------------------------------------------------------------- Images

    [Fact]
    public async Task ValidImage_IsReceived()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));
        Assert.Equal([new Size(640, 480)], _receivedFrames);
    }

    [Fact]
    public async Task ValidImage_FromTheOwnWebsite_IsReceived()
    {
        string origin = _client.BaseAddress!.GetLeftPart(UriPartial.Authority);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage, request => request.Headers.Add("Origin", origin)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer")]
    [InlineData("Bearer 00000000000000000000000000000000")]
    public async Task WithoutTheCorrectAccessCode_TheImageIsRejected(string? authorization)
    {
        await AssertRejectedAsync(HttpStatusCode.Unauthorized, ValidImage, request =>
        {
            request.Headers.Remove("Authorization");
            if (authorization != null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", authorization);
            }
        });
    }

    [Fact]
    public async Task AlmostCorrectAccessCodes_AreRejected()
    {
        char otherDigit = _accessCode[^1] == '0' ? '1' : '0';
        string[] values =
        [
            $"Bearer {_accessCode[..^1]}",
            $"Bearer {_accessCode[..^1]}{otherDigit}",
            $"Bearer {_accessCode}0",
            $"Bearer  {_accessCode}",
            $"Basic {_accessCode}",
            _accessCode
        ];

        foreach (string value in values)
        {
            await AssertRejectedAsync(HttpStatusCode.Unauthorized, ValidImage, request =>
            {
                request.Headers.Remove("Authorization");
                request.Headers.TryAddWithoutValidation("Authorization", value);
            });
        }
    }

    // A website that knows the code must still not be able to send images.
    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("null")]
    [InlineData("http://127.0.0.1")]
    public async Task OtherWebsites_AreRejected(string origin)
    {
        await AssertRejectedAsync(HttpStatusCode.Forbidden, ValidImage, request => request.Headers.Add("Origin", origin));
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    public async Task OtherHostNames_AreRejected(string host)
    {
        await AssertRejectedAsync(HttpStatusCode.MisdirectedRequest, ValidImage, request => request.Headers.Host = host);
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task OtherFileTypes_AreRejected(string type)
    {
        await AssertRejectedAsync(HttpStatusCode.UnsupportedMediaType, ValidImage,
            request => request.Content!.Headers.ContentType = new MediaTypeHeaderValue(type));
    }

    public static TheoryData<string, byte[]> InvalidImages => new()
    {
        { "empty", [] },
        { "text", Encoding.ASCII.GetBytes("This is not an image.") },
        { "PNG", CreateImage(".png", 64, 64) },
        { "only the start", ValidImage[..100] },
        { "too wide", CreateImage(".jpg", PhoneCameraServer.MaxImageSide + 1, 8) },
        { "too high", CreateImage(".jpg", 8, PhoneCameraServer.MaxImageSide + 1) },
        { "several gigabytes when decoded", WithSize(ValidImage, 65_000, 65_000) },
        { "only the size", [0xFF, 0xD8, 0xFF, 0xC0, 0, 17, 8, 1, 0, 1, 0, 3] }
    };

    [Theory]
    [MemberData(nameof(InvalidImages))]
    public async Task InvalidImages_AreRejected(string name, byte[] file)
    {
        Assert.NotEmpty(name);
        await AssertRejectedAsync(HttpStatusCode.BadRequest, file);
    }

    [Fact]
    public async Task LargestAllowedImage_IsReceived()
    {
        byte[] image = CreateImage(".jpg", PhoneCameraServer.MaxImageSide, PhoneCameraServer.MaxImageSide);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(image));
    }

    [Fact]
    public async Task WithoutAFileSize_TheImageIsRejected()
    {
        await AssertRejectedAsync(HttpStatusCode.LengthRequired, ValidImage, request => request.Headers.TransferEncodingChunked = true);
    }

    // The server must answer before it has received any part of the file, and then close the connection.
    [Fact]
    public async Task TooLargeFile_IsRejectedWithoutReadingIt()
    {
        string answer = await SendHeadersOnlyAsync(PhoneCameraServer.MaxFileSize + 1);

        Assert.StartsWith("HTTP/1.1 413 ", answer);
        Assert.Contains("Connection: close", answer);
        Assert.Empty(_receivedFrames);
    }

    // ------------------------------------------------------------ Second phone

    // Someone who has seen the QR code must not be able to take over.
    [Fact]
    public async Task AfterTheFirstImage_OtherPhonesAreRejected()
    {
        Assert.False(_server.HasPhone);
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));
        Assert.True(_server.HasPhone);

        Assert.Equal(HttpStatusCode.Conflict, await SendAsync(ValidImage, client: _otherClient));
        Assert.Single(_receivedFrames);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));
        Assert.Equal(2, _receivedFrames.Count);
    }

    [Fact]
    public async Task OtherPhones_AreRejectedBeforeTheySendTheImage()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));

        await using SslStream otherPhone = await ConnectAsync(_server.ConnectInfo, OtherPhone);
        await SendHeadersAsync(otherPhone, ValidImage.Length, "Expect: 100-continue");

        Assert.StartsWith("HTTP/1.1 409 ", await ReadAnswerAsync(otherPhone)); // Not 100, so the image is not requested
    }

    [Fact]
    public async Task InvalidImagesAndWrongCodes_DoNotReserveTheServer()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(ValidImage[..100], client: _otherClient));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(ValidImage, WithWrongCode, _otherClient));
        Assert.False(_server.HasPhone);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));
    }

    [Fact]
    public async Task WithoutTheAccessCode_NobodyLearnsThatAPhoneIsConnected()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(ValidImage, WithWrongCode, _otherClient));
    }

    // The other phone passes the check of the headers, because no phone is connected yet. Only then does the first
    // phone send its image.
    [Fact]
    public async Task WhenTwoPhonesConnectAtTheSameTime_OnlyOneIsAccepted()
    {
        await using SslStream otherPhone = await ConnectAsync(_server.ConnectInfo, OtherPhone);
        await SendHeadersAsync(otherPhone, ValidImage.Length, "Expect: 100-continue");
        Assert.StartsWith("HTTP/1.1 100 ", await ReadAnswerAsync(otherPhone)); // The server is now waiting for the file

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(ValidImage));
        await otherPhone.WriteAsync(ValidImage, TestContext.Current.CancellationToken);

        Assert.StartsWith("HTTP/1.1 409 ", await ReadAnswerAsync(otherPhone));
        Assert.Single(_receivedFrames);
    }

    // ----------------------------------------------------------------- Server

    [Fact]
    public void EveryServer_HasItsOwnAccessCodeAndCertificate()
    {
        using PhoneCameraServer other = new(IPAddress.Loopback, frame => frame.Dispose());

        Assert.Equal(32, _accessCode.Length); // 128 bits
        Assert.DoesNotContain(_accessCode, other.ConnectInfo.Url);
        Assert.Equal(64, _server.ConnectInfo.CertificateFingerprint.Length); // 256 bits
        Assert.NotEqual(_server.ConnectInfo.CertificateFingerprint, other.ConnectInfo.CertificateFingerprint);
    }

    // Otherwise, enough unused connections could keep the phone from connecting for more than two minutes.
    [Fact]
    public async Task UnusedConnections_AreClosed()
    {
        using PhoneCameraServer server = new(IPAddress.Loopback, frame => frame.Dispose(), TimeSpan.FromMilliseconds(100));
        await using SslStream connection = await ConnectAsync(server.ConnectInfo, Phone);

        Assert.Equal(string.Empty, await ReadAnswerAsync(connection));
    }

    [Fact]
    public async Task AfterDispose_TheServerIsNoLongerReachable()
    {
        _server.Dispose();

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.GetAsync("/", TestContext.Current.CancellationToken));
    }

    // --------------------------------------------------------------- Helpers

    private async Task AssertRejectedAsync(HttpStatusCode expected, byte[] file, Action<HttpRequestMessage>? change = null)
    {
        Assert.Equal(expected, await SendAsync(file, change));
        Assert.Empty(_receivedFrames);
    }

    private static void WithWrongCode(HttpRequestMessage request)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", new string('0', 32));
    }

    /// <summary>
    /// Sends a correct request. The test can change it before, and send it from the other phone.
    /// </summary>
    private async Task<HttpStatusCode> SendAsync(
        byte[] file, Action<HttpRequestMessage>? change = null, HttpClient? client = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/frame") { Content = new ByteArrayContent(file) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessCode);
        change?.Invoke(request);

        using HttpResponseMessage response = await (client ?? _client).SendAsync(request);
        return response.StatusCode;
    }

    private async Task<string> SendHeadersOnlyAsync(int announcedSize)
    {
        await using SslStream connection = await ConnectAsync(_server.ConnectInfo, Phone);
        await SendHeadersAsync(connection, announcedSize, "X-Test: 1");

        // Reading to the end only works if the server closes the connection
        using StreamReader reader = new(connection, Encoding.ASCII);
        return await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(10));
    }

    private async Task SendHeadersAsync(SslStream connection, int announcedSize, string otherHeader)
    {
        string headers =
            "POST /frame HTTP/1.1\r\n" +
            $"Host: {_client.BaseAddress!.Authority}\r\n" +
            $"Authorization: Bearer {_accessCode}\r\n" +
            "Content-Type: image/jpeg\r\n" +
            $"{otherHeader}\r\n" +
            $"Content-Length: {announcedSize}\r\n\r\n";
        await connection.WriteAsync(Encoding.ASCII.GetBytes(headers));
    }

    /// <summary>
    /// Waits for the next part of the answer. It is empty if the server closes the connection.
    /// </summary>
    private static async Task<string> ReadAnswerAsync(SslStream connection)
    {
        byte[] buffer = new byte[4096];
        int length = await connection.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        return Encoding.ASCII.GetString(buffer, 0, length);
    }

    private HttpClient CreateClient(IPAddress phone)
    {
        SocketsHttpHandler handler = new()
        {
            ConnectCallback = async (_, _) => new NetworkStream(await ConnectSocketAsync(_server.ConnectInfo, phone), ownsSocket: true)
        };
        handler.SslOptions.RemoteCertificateValidationCallback =
            (_, certificate, _, _) => HasFingerprint(certificate, _server.ConnectInfo);

        return new HttpClient(handler)
        {
            BaseAddress = new Uri(new Uri(_server.ConnectInfo.Url).GetLeftPart(UriPartial.Authority)),
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    private static async Task<SslStream> ConnectAsync(ConnectInfo server, IPAddress phone)
    {
        Socket socket = await ConnectSocketAsync(server, phone);
        SslStream connection = new(new NetworkStream(socket, ownsSocket: true), false,
            (_, certificate, _, _) => HasFingerprint(certificate, server));
        await connection.AuthenticateAsClientAsync(new Uri(server.Url).Host);
        return connection;
    }

    private static async Task<Socket> ConnectSocketAsync(ConnectInfo server, IPAddress phone)
    {
        Uri address = new(server.Url);
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(phone, 0));
        await socket.ConnectAsync(address.Host, address.Port);
        return socket;
    }

    // The same comparison that the user has to make on the phone
    private static bool HasFingerprint(X509Certificate? certificate, ConnectInfo server)
    {
        return certificate?.GetCertHashString(HashAlgorithmName.SHA256) == server.CertificateFingerprint;
    }

    private static byte[] CreateImage(string extension, int width, int height)
    {
        using Mat image = new(height, width, MatType.CV_8UC3, new Scalar(0, 120, 255));
        Cv2.ImEncode(extension, image, out byte[] file);
        return file;
    }

    /// <summary>
    /// Changes only the size that is stored in the file.
    /// </summary>
    private static byte[] WithSize(byte[] jpeg, ushort width, ushort height)
    {
        byte[] changed = [.. jpeg];
        int frame = changed.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, 0xC0]);
        Assert.True(frame > 0);
        BinaryPrimitives.WriteUInt16BigEndian(changed.AsSpan(frame + 5), height);
        BinaryPrimitives.WriteUInt16BigEndian(changed.AsSpan(frame + 7), width);
        return changed;
    }
}
