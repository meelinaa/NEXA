using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using OpenCvSharp;
using PuppeteerSharp;
using Xunit;
using ProtocolType = System.Net.Sockets.ProtocolType;

namespace NEXA.BrowserTests;

/// <summary>
/// Tests the website for the phone camera in Chrome. It comes from the real HTTPS server, which is only
/// reachable from this PC. The status texts are part of the tests, because they tell the user what to do.
/// </summary>
public sealed class PhoneWebsiteTests : IClassFixture<ChromeFixture>, IAsyncLifetime, IDisposable
{
    private static readonly TimeSpan MaxWaitingTime = TimeSpan.FromSeconds(15);

    private static readonly PageState Connected = new(
        "Connected. The camera images are sent to NEXA.", IsError: false, IsButtonVisible: false, IsCameraOn: true);

    private readonly ChromeFixture _fixture;
    private readonly PhoneCameraServer _server;
    private readonly ConcurrentQueue<Size> _images = new();
    private readonly ConcurrentQueue<string> _errors = new();
    private readonly ManualResetEventSlim _canAnswer = new(initialState: true);
    private IBrowserContext _window = null!;
    private IPage _page = null!;
    private volatile bool _hasServerError;
    private volatile bool _holdsAllAnswers;
    private volatile bool _holdsOnlyOneAnswer;

    public PhoneWebsiteTests(ChromeFixture fixture)
    {
        _fixture = fixture;
        _server = new PhoneCameraServer(IPAddress.Loopback, ReceiveImage);
    }

    public async Task InitializeAsync()
    {
        _window = await _fixture.Browser.CreateBrowserContextAsync();
        _page = await _window.NewPageAsync();
        _page.PageError += (_, e) => _errors.Enqueue(e.Message);
    }

    public async Task DisposeAsync()
    {
        _canAnswer.Set();
        await _window.CloseAsync();
        Assert.Empty(_errors);
    }

    // Runs after DisposeAsync
    public void Dispose()
    {
        _server.Dispose();
        _canAnswer.Dispose();
    }

    // ---------------------------------------------------------------- Images

    [ChromeTheory]
    [InlineData(true)]
    [InlineData(false)] // Older browsers do not report new images
    public async Task TheCameraImages_AreSentToNexa(bool reportsNewImages)
    {
        if (!reportsNewImages)
        {
            await _page.EvaluateFunctionOnNewDocumentAsync("() => { delete HTMLVideoElement.prototype.requestVideoFrameCallback; }");
        }

        await OpenAsync();
        await StartCameraAsync();
        await WaitForNewImagesAsync(10);

        await WaitForAsync(Connected);
        Assert.All(_images, size => Assert.Equal(new Size(1280, 720), size));
    }

    // Larger images would only take longer to send.
    [ChromeTheory]
    [InlineData(1920, 1080, 1280, 720)]
    [InlineData(1080, 1920, 720, 1280)]
    [InlineData(640, 480, 640, 480)]
    public async Task LargeImages_AreMadeSmaller(int width, int height, int expectedWidth, int expectedHeight)
    {
        await _page.EvaluateFunctionOnNewDocumentAsync(
            """
            (width, height) => {
                const canvas = Object.assign(document.createElement("canvas"), { width, height });
                const drawing = canvas.getContext("2d");
                setInterval(() => {
                    drawing.fillStyle = `hsl(${Date.now() % 360} 80% 50%)`;
                    drawing.fillRect(0, 0, width, height);
                }, 30);
                navigator.mediaDevices.getUserMedia = async () => canvas.captureStream();
            }
            """,
            width,
            height);

        await OpenAsync();
        await StartCameraAsync();
        await WaitForNewImagesAsync(3);

        Assert.All(_images, size => Assert.Equal(new Size(expectedWidth, expectedHeight), size));
    }

    // Otherwise, a frozen hand could continue to control the PC.
    [ChromeFact]
    public async Task WhileTheCameraIsFrozen_NothingIsSent()
    {
        await OpenAsync();
        await StartCameraAsync();
        await WaitForNewImagesAsync(3);

        await _page.EvaluateExpressionAsync("""document.getElementById("preview").pause()""");
        await Task.Delay(500); // The last image can still be on its way
        int count = _images.Count;
        await Task.Delay(1000);
        Assert.Equal(count, _images.Count);

        await _page.EvaluateExpressionAsync("""document.getElementById("preview").play()""");
        await WaitForNewImagesAsync(3);
    }

    // ---------------------------------------------------------------- Camera

    [ChromeFact]
    public async Task IfTheCameraCannotBeStarted_TheUserCanTryAgain()
    {
        await _page.EvaluateFunctionOnNewDocumentAsync(
            """
            () => {
                const getUserMedia = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
                navigator.mediaDevices.getUserMedia = async constraints => {
                    navigator.mediaDevices.getUserMedia = getUserMedia;
                    throw new Error("Test");
                };
            }
            """);

        await OpenAsync();
        await StartCameraAsync();
        await WaitForAsync(CreateError("The camera could not be started: Test", isButtonVisible: true));

        await StartCameraAsync();
        await WaitForAsync(Connected);
    }

    // For example, another app uses the camera. The answer to the last image only arrives when the restarted camera
    // is already waiting for its next image. This used to stop all images, but the website still said "Connected".
    // It needs the right moment, so the test tries it several times.
    [ChromeFact]
    public async Task IfTheCameraIsRestartedWhileAnImageIsSent_NewImagesAreSent()
    {
        await OpenAsync();
        await StartCameraAsync();
        await WaitForNewImagesAsync(3);

        for (int i = 0; i < 3; i++)
        {
            _canAnswer.Reset();
            _holdsOnlyOneAnswer = true;
            await WaitUntilAsync(() => !_holdsOnlyOneAnswer);
            await StopCameraAsync();
            await WaitForAsync(CreateError("The phone has stopped the camera.", isButtonVisible: true));

            await StartCameraAsync();
            await WaitForNewImagesAsync(3);
            _canAnswer.Set();

            await WaitForNewImagesAsync(10);
            await WaitForAsync(Connected);
        }
    }

    // ------------------------------------------------------------ Connection

    [ChromeFact]
    public async Task WhileNexaCannotBeReached_TheWebsiteTriesAgain()
    {
        await OpenAsync();
        await StartCameraAsync();
        await WaitForAsync(Connected);

        await _page.SetOfflineModeAsync(true);
        await WaitForAsync(CreateError("NEXA cannot be reached. Trying again...", isCameraOn: true));

        await _page.SetOfflineModeAsync(false);
        await WaitForAsync(Connected);
        await WaitForNewImagesAsync(3);
    }

    // Without a time limit, the browser could wait for minutes.
    [ChromeFact]
    public async Task IfNexaDoesNotAnswer_TheWebsiteTriesAgainAfterThreeSeconds()
    {
        await OpenAsync();
        await StartCameraAsync();
        await WaitForAsync(Connected);

        _canAnswer.Reset();
        _holdsAllAnswers = true;
        Stopwatch time = Stopwatch.StartNew();
        await WaitForAsync(CreateError("NEXA cannot be reached. Trying again...", isCameraOn: true));
        Assert.InRange(time.Elapsed.TotalSeconds, 2, 5);

        _holdsAllAnswers = false;
        _canAnswer.Set();
        await WaitForAsync(Connected);
    }

    [ChromeFact]
    public async Task AnUnexpectedError_IsShownAndTheWebsiteTriesAgain()
    {
        await OpenAsync();
        _hasServerError = true;
        await StartCameraAsync();
        await WaitForAsync(CreateError("NEXA rejected the image (error 500).", isCameraOn: true));

        _hasServerError = false;
        await WaitForAsync(Connected);
    }

    // ----------------------------------------------------------- Access code

    [ChromeFact]
    public async Task WithoutAnAccessCode_TheCameraCannotBeStarted()
    {
        await OpenAsync(fragment: string.Empty);

        await WaitForAsync(CreateError("The access code is missing. Scan the QR code in the NEXA window."));
    }

    // For example, after NEXA has been restarted. A new attempt would fail as well.
    [ChromeFact]
    public async Task WithAnOldAccessCode_TheCameraIsStopped()
    {
        await OpenAsync(fragment: "#00000000000000000000000000000000");
        await StartCameraAsync();

        await WaitForAsync(CreateError("This access code is no longer valid. Scan the QR code in the NEXA window again."));
        Assert.Empty(_images);
    }

    [ChromeFact]
    public async Task IfAnotherPhoneIsConnected_TheCameraIsStopped()
    {
        await SendImageFromOtherPhoneAsync();
        Assert.Single(_images);

        await OpenAsync();
        await StartCameraAsync();

        await WaitForAsync(CreateError("NEXA only accepts one phone per start. Restart NEXA to use this one."));
        Assert.Single(_images);
    }

    // --------------------------------------------------------------- Helpers

    private static PageState CreateError(string status, bool isButtonVisible = false, bool isCameraOn = false)
    {
        return new PageState(status, IsError: true, isButtonVisible, isCameraOn);
    }

    private void ReceiveImage(Mat image)
    {
        _images.Enqueue(image.Size());
        image.Dispose();

        if (_hasServerError)
        {
            throw new InvalidOperationException("This error is part of the test.");
        }

        bool isHeld = _holdsAllAnswers || _holdsOnlyOneAnswer;
        _holdsOnlyOneAnswer = false;

        if (isHeld)
        {
            _canAnswer.Wait(MaxWaitingTime);
        }
    }

    private async Task OpenAsync(string? fragment = null)
    {
        Uri address = new(_server.ConnectInfo.Url);
        await _page.GoToAsync(address.GetLeftPart(UriPartial.Path) + (fragment ?? address.Fragment));
    }

    private Task StartCameraAsync()
    {
        return _page.ClickAsync("#start");
    }

    private Task StopCameraAsync()
    {
        return _page.EvaluateExpressionAsync(
            """document.getElementById("preview").srcObject.getVideoTracks()[0].dispatchEvent(new Event("ended"))""");
    }

    private async Task WaitForAsync(PageState expected)
    {
        Stopwatch time = Stopwatch.StartNew();
        PageState state;

        do
        {
            await Task.Delay(50);
            state = await _page.EvaluateFunctionAsync<PageState>(
                """
                () => ({
                    status: document.getElementById("status").textContent,
                    isError: document.getElementById("status").classList.contains("error"),
                    isButtonVisible: !document.getElementById("start").hidden,
                    isCameraOn: document.getElementById("preview").srcObject !== null
                })
                """);
        }
        while (state != expected && time.Elapsed < MaxWaitingTime);

        Assert.Equal(expected, state);
    }

    private async Task WaitForNewImagesAsync(int count)
    {
        int expected = _images.Count + count;
        await WaitUntilAsync(() => _images.Count >= expected);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        Stopwatch time = Stopwatch.StartNew();

        while (!condition() && time.Elapsed < MaxWaitingTime)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    /// <summary>
    /// Sends an image from another address. This PC can use every address that starts with 127.
    /// </summary>
    private async Task SendImageFromOtherPhoneAsync()
    {
        Uri address = new(_server.ConnectInfo.Url);
        using SocketsHttpHandler handler = new()
        {
            ConnectCallback = async (_, cancellationToken) =>
            {
                Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                socket.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
                await socket.ConnectAsync(IPAddress.Loopback, address.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
            certificate?.GetCertHashString(HashAlgorithmName.SHA256) == _server.ConnectInfo.CertificateFingerprint;

        using HttpClient client = new(handler);
        using Mat image = new(480, 640, MatType.CV_8UC3, Scalar.All(90));
        using ByteArrayContent content = new(image.ToBytes(".jpg"));
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", address.Fragment[1..]);

        using HttpResponseMessage response = await client.PostAsync(new Uri(address, "/frame"), content);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>
    /// What the website shows.
    /// </summary>
    private sealed record PageState(string Status, bool IsError, bool IsButtonVisible, bool IsCameraOn);
}
