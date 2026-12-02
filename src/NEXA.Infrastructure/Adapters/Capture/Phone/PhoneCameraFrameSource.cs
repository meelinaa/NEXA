using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using OpenCvSharp;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Uses the camera of a phone. The phone opens a website that NEXA provides in the local network.
/// The website then sends the camera images to NEXA.
/// </summary>
public sealed class PhoneCameraFrameSource : IFrameSource
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly ILogger Logger = Log.ForContext<PhoneCameraFrameSource>();

    private readonly Func<IPAddress?> _findAddress;
    private readonly RemoteControl? _remote;
    private readonly object _lock = new(); // Monitor.Wait does not support the newer Lock type
    private PhoneCameraServer? _server;
    private Mat? _newest;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhoneCameraFrameSource"/> class.
    /// </summary>
    /// <param name="remote">Optional remote control, so that the phone can see the state and stop all gestures.</param>
    public PhoneCameraFrameSource(RemoteControl? remote = null)
        : this(LocalNetwork.FindAddress, remote)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PhoneCameraFrameSource"/> class.
    /// </summary>
    /// <param name="findAddress">Returns the address of this PC in the local network, or <c>null</c> if there is none.</param>
    /// <param name="remote">Optional remote control.</param>
    internal PhoneCameraFrameSource(Func<IPAddress?> findAddress, RemoteControl? remote = null)
    {
        _findAddress = findAddress;
        _remote = remote;
    }

    /// <inheritdoc/>
    public string Name => "phone camera";

    /// <inheritdoc/>
    /// <remarks>
    /// After a phone has connected, no other one can connect. The QR code is then no longer shown, not even if
    /// the connection is lost.
    /// </remarks>
    public ConnectInfo? ConnectInfo => _server is { HasPhone: false } ? _server.ConnectInfo : null;

    /// <inheritdoc/>
    public bool Open()
    {
        IPAddress? address = _findAddress();
        if (address == null)
        {
            Logger.Error("This PC is not connected to a local network. Connect it to the same network as the phone.");
            return false;
        }

        try
        {
            _server = new PhoneCameraServer(address, StoreFrame, remote: _remote);
            return true;
        }
        catch (Exception ex) when (ex is IOException or SocketException)
        {
            Logger.Error(ex, "The receiver for the phone camera could not be started at {Address}", address);
            return false;
        }
    }

    /// <inheritdoc/>
    public bool Read(Mat image)
    {
        lock (_lock)
        {
            if (_newest == null)
            {
                Monitor.Wait(_lock, ReadTimeout);
            }

            if (_newest == null)
            {
                return false;
            }

            // Every image is only returned once. If the phone stops sending, the last one must not be used forever.
            _newest.CopyTo(image);
            _newest.Dispose();
            _newest = null;
            return true;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _server?.Dispose();
        _server = null;

        lock (_lock)
        {
            _newest?.Dispose();
            _newest = null;
        }
    }

    private void StoreFrame(Mat frame)
    {
        lock (_lock)
        {
            _newest?.Dispose();
            _newest = frame;
            Monitor.Pulse(_lock);
        }
    }
}
