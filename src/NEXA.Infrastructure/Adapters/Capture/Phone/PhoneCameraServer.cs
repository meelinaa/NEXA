using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using OpenCvSharp;
using Serilog;
using BadHttpRequestException = Microsoft.AspNetCore.Http.BadHttpRequestException;

namespace NEXA.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// A small HTTPS server that receives the camera images of a phone.
/// <para>
/// The images control the mouse and the windows, so nobody else may send any. These rules protect the server:
/// </para>
/// <list type="bullet">
/// <item>It only accepts images with a random access code, which is part of the QR code. Every start creates a new one.</item>
/// <item>The first phone that sends a valid image is the only one until NEXA is restarted.</item>
/// <item>NEXA shows the fingerprint of its certificate. If it matches the one on the phone, nobody is intercepting the connection.</item>
/// <item>It rejects requests from other websites and requests with a different host name (DNS rebinding).</item>
/// <item>It limits the file size and the image size, and it only accepts JPEG files.</item>
/// <item>It is only reachable at one address in the local network.</item>
/// </list>
/// </summary>
internal sealed class PhoneCameraServer : IDisposable
{
    /// <summary>
    /// The largest accepted file. Typical images are much smaller than 300 KB.
    /// </summary>
    public const int MaxFileSize = 2 * 1024 * 1024;

    /// <summary>
    /// The largest accepted width and height. The website sends at most 1280 pixels.
    /// </summary>
    public const int MaxImageSide = 1920;

    private const int AccessCodeBytes = 16; // 128 random bits cannot be guessed
    private const string JpegType = "image/jpeg";

    // The browser may only load and contact this server, and other websites cannot embed the page
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; " +
        "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    private static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);
    private static readonly ILogger Logger = Log.ForContext<PhoneCameraServer>();

    private static readonly Dictionary<string, WebFile> Files = new()
    {
        ["/"] = WebFile.Load("index.html", "text/html; charset=utf-8"),
        ["/phone.css"] = WebFile.Load("phone.css", "text/css; charset=utf-8"),
        ["/phone.js"] = WebFile.Load("phone.js", "text/javascript; charset=utf-8")
    };

    /// <summary>
    /// How often an open status connection gets a sign of life, so that it is not closed.
    /// </summary>
    internal static readonly TimeSpan StatusHeartbeat = TimeSpan.FromSeconds(5);

    private readonly Action<Mat> _frameReceived;
    private readonly RemoteControl? _remote;
    private readonly X509Certificate2 _certificate;
    private readonly WebApplication _app;
    private readonly byte[] _expectedAuthorization;
    private readonly string _host;
    private IPAddress? _phoneAddress;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhoneCameraServer"/> class and starts it on a free port.
    /// </summary>
    /// <param name="address">The address of this PC that the phone can reach.</param>
    /// <param name="frameReceived">Receives every valid image and has to dispose it. It is called on different threads.</param>
    /// <param name="idleTimeout">Optional time after which an unused connection is closed. The default is 10 seconds.</param>
    /// <param name="remote">Optional remote control. The phone can then see the state and stop all gestures.</param>
    public PhoneCameraServer(IPAddress address, Action<Mat> frameReceived, TimeSpan? idleTimeout = null, RemoteControl? remote = null)
    {
        _frameReceived = frameReceived;
        _remote = remote;

        string accessCode = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(AccessCodeBytes));
        _expectedAuthorization = Encoding.ASCII.GetBytes($"Bearer {accessCode}");

        _certificate = PhoneCertificate.Create(address, DateTimeOffset.UtcNow);
        _app = CreateApp(address, _certificate, idleTimeout ?? DefaultIdleTimeout);

        try
        {
            _app.Run(HandleAsync);
            _app.StartAsync().GetAwaiter().GetResult();

            string serverAddress = _app.Services.GetRequiredService<IServer>()
                .Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();

            _host = new Uri(serverAddress).Authority;
        }
        catch
        {
            Dispose();
            throw;
        }

        // The browser keeps the part after # to itself. It never appears in requests or logs.
        ConnectInfo = new ConnectInfo(
            $"https://{_host}/#{accessCode}", _certificate.GetCertHashString(HashAlgorithmName.SHA256));
        Logger.Information("Waiting for the phone at {Host}. SHA-256 fingerprint of the certificate: {Fingerprint}",
            _host, ConnectInfo.CertificateFingerprint);
    }

    /// <summary>
    /// Gets the address for the phone and the fingerprint of the certificate.
    /// </summary>
    public ConnectInfo ConnectInfo { get; }

    /// <summary>
    /// Gets a value indicating whether a phone has sent a valid image. From then on, no other phone can send any.
    /// </summary>
    public bool HasPhone => Volatile.Read(ref _phoneAddress) != null;

    /// <summary>
    /// Stops the server and deletes the certificate.
    /// </summary>
    public void Dispose()
    {
        using (CancellationTokenSource timeout = new(StopTimeout))
        {
            _app.StopAsync(timeout.Token).GetAwaiter().GetResult();
        }

        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _certificate.Dispose();
    }

    private static WebApplication CreateApp(IPAddress address, X509Certificate2 certificate, TimeSpan idleTimeout)
    {
        // The empty builder does not read any settings or environment variables
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Services.AddSingleton<IHostLifetime, ManualLifetime>();
        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = MaxFileSize;
            options.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
            options.Limits.MaxConcurrentConnections = 50;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
            options.Limits.KeepAliveTimeout = idleTimeout; // Too many unused connections would keep the phone from connecting
            options.Listen(address, port: 0, listen => // 0 selects a free port
            {
                listen.Protocols = HttpProtocols.Http1;
                listen.UseHttps(certificate);
            });
        });

        return builder.Build();
    }

    private async Task HandleAsync(HttpContext context)
    {
        try
        {
            AddSecurityHeaders(context.Response.Headers);
            await AnswerAsync(context).ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex)
        {
            Reject(context.Response, ex.StatusCode);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            Logger.Debug(ex, "The connection to the phone was interrupted");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "A request from the phone could not be processed");
            Reject(context.Response, StatusCodes.Status500InternalServerError);
        }
    }

    private async Task AnswerAsync(HttpContext context)
    {
        HttpRequest request = context.Request;
        HttpResponse response = context.Response;

        // Another domain can also point to this address. This check keeps its pages from using the server.
        if (!string.Equals(request.Host.Value, _host, StringComparison.OrdinalIgnoreCase))
        {
            Reject(response, StatusCodes.Status421MisdirectedRequest);
        }
        else if (request.Path == "/frame")
        {
            await ReceiveFrameAsync(context).ConfigureAwait(false);
        }
        else if (request.Path == "/stop" && _remote != null)
        {
            Stop(context, _remote);
        }
        else if (request.Path == "/status" && _remote != null)
        {
            await SendStatusAsync(context, _remote).ConfigureAwait(false);
        }
        else if (!Files.TryGetValue(request.Path.Value ?? string.Empty, out WebFile? file))
        {
            Reject(response, StatusCodes.Status404NotFound);
        }
        else if (!HttpMethods.IsGet(request.Method))
        {
            RejectMethod(response, HttpMethods.Get);
        }
        else
        {
            response.ContentType = file.ContentType;
            response.ContentLength = file.Content.Length;
            await response.Body.WriteAsync(file.Content, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private async Task ReceiveFrameAsync(HttpContext context)
    {
        HttpRequest request = context.Request;
        HttpResponse response = context.Response;
        IPAddress phoneAddress = context.Connection.RemoteIpAddress!; // Always known for a network connection

        if (!HttpMethods.IsPost(request.Method))
        {
            RejectMethod(response, HttpMethods.Post);
            return;
        }

        // These checks only need the headers. A rejected file is never read.
        int error = CheckHeaders(request, phoneAddress);
        if (error != 0)
        {
            Reject(response, error);
            return;
        }

        int length = (int)request.ContentLength!.Value;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            await request.Body.ReadExactlyAsync(buffer.AsMemory(0, length), context.RequestAborted).ConfigureAwait(false);

            if (!TryDecode(buffer.AsSpan(0, length), out Mat? frame))
            {
                Reject(response, StatusCodes.Status400BadRequest);
            }
            else if (!TryUsePhone(phoneAddress))
            {
                frame.Dispose();
                Reject(response, StatusCodes.Status409Conflict);
            }
            else
            {
                _frameReceived(frame);
                response.StatusCode = StatusCodes.Status204NoContent;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // The phone may stop the gestures, but there is no way to switch them on again
    private void Stop(HttpContext context, RemoteControl remote)
    {
        HttpRequest request = context.Request;
        if (!HttpMethods.IsPost(request.Method))
        {
            RejectMethod(context.Response, HttpMethods.Post);
            return;
        }

        string origin = request.Headers.Origin.ToString();
        if (origin.Length > 0 && !string.Equals(origin, $"https://{_host}", StringComparison.OrdinalIgnoreCase))
        {
            Reject(context.Response, StatusCodes.Status403Forbidden);
            return;
        }

        if (!IsAuthorized(request))
        {
            Reject(context.Response, StatusCodes.Status401Unauthorized);
            return;
        }

        remote.Stop();
        Logger.Information("The phone {Address} has stopped all gestures", context.Connection.RemoteIpAddress);
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    // Server-Sent Events: the page gets every change at once, without asking again and again
    private async Task SendStatusAsync(HttpContext context, RemoteControl remote)
    {
        HttpResponse response = context.Response;
        if (!HttpMethods.IsGet(context.Request.Method))
        {
            RejectMethod(response, HttpMethods.Get);
            return;
        }

        if (!IsAuthorized(context.Request))
        {
            Reject(response, StatusCodes.Status401Unauthorized);
            return;
        }

        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-store";
        SemaphoreSlim changed = new(0);
        void OnChanged(NexaStatus status) => changed.Release();
        remote.StatusChanged += OnChanged;
        try
        {
            while (!context.RequestAborted.IsCancellationRequested)
            {
                await response.WriteAsync($"data: {remote.Status}\n\n", context.RequestAborted).ConfigureAwait(false);
                await response.Body.FlushAsync(context.RequestAborted).ConfigureAwait(false);
                await changed.WaitAsync(StatusHeartbeat, context.RequestAborted).ConfigureAwait(false);
            }
        }
        finally
        {
            remote.StatusChanged -= OnChanged;
            changed.Dispose();
        }
    }

    /// <summary>
    /// Returns the HTTP status code for the first problem, or 0 if the image may be read.
    /// </summary>
    private int CheckHeaders(HttpRequest request, IPAddress phoneAddress)
    {
        // Browsers always send the origin with a POST request, and websites cannot change it
        string origin = request.Headers.Origin.ToString();
        if (origin.Length > 0 && !string.Equals(origin, $"https://{_host}", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCodes.Status403Forbidden;
        }

        if (!IsAuthorized(request))
        {
            return StatusCodes.Status401Unauthorized;
        }

        if (HasPhone && !_phoneAddress!.Equals(phoneAddress))
        {
            return StatusCodes.Status409Conflict;
        }

        if (!string.Equals(request.ContentType, JpegType, StringComparison.OrdinalIgnoreCase))
        {
            return StatusCodes.Status415UnsupportedMediaType;
        }

        return request.ContentLength switch
        {
            null => StatusCodes.Status411LengthRequired,
            > MaxFileSize => StatusCodes.Status413PayloadTooLarge,
            _ => 0
        };
    }

    private bool IsAuthorized(HttpRequest request)
    {
        // The comparison always takes the same time, so it does not reveal how much of a wrong code was correct
        byte[] authorization = Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString());
        return CryptographicOperations.FixedTimeEquals(authorization, _expectedAuthorization);
    }

    /// <summary>
    /// Remembers the first phone that sends a valid image. Someone who has seen the QR code can then no longer
    /// send images from another device.
    /// </summary>
    /// <returns><c>true</c> if the image is from this phone.</returns>
    private bool TryUsePhone(IPAddress address)
    {
        // Two phones can send their first image at the same time, but only one of them is remembered
        IPAddress? phone = Interlocked.CompareExchange(ref _phoneAddress, address, null);
        if (phone == null)
        {
            Logger.Information("The phone {Address} is connected. Other phones are rejected until NEXA is restarted.", address);
            return true;
        }

        return phone.Equals(address);
    }

    private static bool TryDecode(ReadOnlySpan<byte> file, [NotNullWhen(true)] out Mat? frame)
    {
        frame = null;

        if (!JpegHeader.TryReadSize(file, out int width, out int height) || width > MaxImageSide || height > MaxImageSide)
        {
            return false;
        }

        Mat image = Cv2.ImDecode(file, ImreadModes.Color | ImreadModes.IgnoreOrientation);
        if (image.Width != width || image.Height != height) // Also covers an empty image, which cannot be decoded
        {
            image.Dispose();
            return false;
        }

        frame = image;
        return true;
    }

    private static void AddSecurityHeaders(IHeaderDictionary headers)
    {
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "no-store";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
    }

    private static void RejectMethod(HttpResponse response, string allowedMethod)
    {
        response.Headers.Allow = allowedMethod;
        Reject(response, StatusCodes.Status405MethodNotAllowed);
    }

    private static void Reject(HttpResponse response, int statusCode)
    {
        if (response.HasStarted)
        {
            return;
        }

        response.StatusCode = statusCode;
        response.Headers.Connection = "close"; // Do not receive the rest of a rejected file
    }

    /// <summary>
    /// A file of the website. It is part of the program file, so nothing on the hard drive can be requested.
    /// </summary>
    private sealed record WebFile(byte[] Content, string ContentType)
    {
        public static WebFile Load(string name, string contentType)
        {
            using Stream stream = typeof(WebFile).Assembly.GetManifestResourceStream($"PhoneWebsite.{name}")
                ?? throw new InvalidOperationException($"The file {name} is missing.");
            using MemoryStream content = new();
            stream.CopyTo(content);
            return new WebFile(content.ToArray(), contentType);
        }
    }

    /// <summary>
    /// The receiver starts and stops together with NEXA. The default class would take over Ctrl+C, so NEXA would not end.
    /// </summary>
    private sealed class ManualLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
