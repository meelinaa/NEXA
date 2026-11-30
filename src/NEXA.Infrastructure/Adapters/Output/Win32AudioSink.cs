using System;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Timing;
using NEXA.Infrastructure.Adapters.Output.Native;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Concrete Windows OS implementation of <see cref="IAudioSink"/> utilizing native Windows Core Audio COM Interop APIs.
/// <para>
/// <b>What it is:</b> The platform-specific volume and mute controller for Windows 10/11 desktops.
/// </para>
/// <para>
/// <b>What it does:</b> Controls the default speakers and the default microphone via <see cref="CoreAudioEndpoint"/>.
/// Both devices are independent, so the speakers also work on a PC without a microphone. When Windows uses another
/// default device, NEXA uses it too.
/// </para>
/// <para>
/// <b>Why it is used:</b> Provides zero-dependency, low-latency, stepless master volume control without third-party NuGet packages.
/// </para>
/// </summary>
public sealed class Win32AudioSink : IAudioSink, IDisposable
{
    /// <summary>
    /// If there is no device, NEXA tries to open one again after this time.
    /// </summary>
    internal static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);

    private static readonly ILogger Logger = Log.ForContext<Win32AudioSink>();

    private readonly AudioDevice _speakers;
    private readonly AudioDevice _microphone;
    private readonly IDisposable? _watcher;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32AudioSink"/> class for the default audio devices.
    /// </summary>
    /// <param name="time">The source of the time.</param>
    public Win32AudioSink(TimeProvider time)
        : this(CoreAudioEndpoint.OpenDefault, DefaultAudioDeviceWatcher.TryStart, time)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32AudioSink"/> class with custom devices, for example in tests.
    /// </summary>
    /// <param name="openDevice">Opens the current default device.</param>
    /// <param name="watchDevices">Calls the given action when the default device changes, possibly on another thread.
    /// The result ends this.</param>
    /// <param name="time">The source of the time.</param>
    internal Win32AudioSink(
        Func<AudioDeviceType, IAudioEndpoint> openDevice,
        Func<Action<AudioDeviceType>, IDisposable?> watchDevices,
        TimeProvider time)
    {
        _speakers = new AudioDevice(AudioDeviceType.Speakers, openDevice, time);
        _microphone = new AudioDevice(AudioDeviceType.Microphone, openDevice, time);
        _watcher = watchDevices(type => (type == AudioDeviceType.Speakers ? _speakers : _microphone).MarkAsOutdated());
    }

    /// <inheritdoc/>
    public float GetMasterVolume()
    {
        return _speakers.GetVolume();
    }

    /// <inheritdoc/>
    public void SetMasterVolume(float volumeLevel)
    {
        _speakers.SetVolume(Math.Clamp(volumeLevel, 0.0f, 1.0f));
    }

    /// <inheritdoc/>
    public bool IsMuted()
    {
        return _speakers.GetMute();
    }

    /// <inheritdoc/>
    public void ToggleMute()
    {
        _speakers.SetMute(!_speakers.GetMute());
    }

    /// <inheritdoc/>
    public bool IsMicrophoneMuted()
    {
        return _microphone.GetMute();
    }

    /// <inheritdoc/>
    public void ToggleMicrophoneMute()
    {
        _microphone.SetMute(!_microphone.GetMute());
    }

    /// <summary>
    /// Stops watching the audio devices.
    /// </summary>
    public void Dispose()
    {
        _watcher?.Dispose();
    }

    /// <summary>
    /// A single audio device. If it is not available, only the remembered values change.
    /// </summary>
    private sealed class AudioDevice(AudioDeviceType type, Func<AudioDeviceType, IAudioEndpoint> open, TimeProvider time)
    {
        private readonly GestureTimer _sinceLastOpen = new(time);
        private IAudioEndpoint? _endpoint;
        private float _volume = 0.5f;
        private bool _isMuted;
        private bool _hasLoggedError;
        private volatile bool _isOutdated = true; // The first use opens the device

        /// <summary>
        /// The next use opens the new default device. This method can be called on any thread.
        /// </summary>
        public void MarkAsOutdated()
        {
            _isOutdated = true;
        }

        public float GetVolume()
        {
            Use(endpoint => _volume = endpoint.Volume);
            return _volume;
        }

        public void SetVolume(float volume)
        {
            _volume = volume;

            // The caller has calculated this value for the device that was read last. For another one, it could be far
            // too loud. This method therefore never opens a device, and it does not repeat the action after an error.
            if (!_isOutdated && _endpoint != null && !TryUse(_endpoint, endpoint => endpoint.Volume = volume))
            {
                _endpoint = null; // Try again later
            }
        }

        public bool GetMute()
        {
            Use(endpoint => _isMuted = endpoint.IsMuted);
            return _isMuted;
        }

        public void SetMute(bool isMuted)
        {
            _isMuted = isMuted;
            Use(endpoint => endpoint.IsMuted = isMuted);
        }

        private void Use(Action<IAudioEndpoint> action)
        {
            // The old device may still respond, but Windows no longer uses it
            if (_isOutdated || (_endpoint == null && !_sinceLastOpen.IsWithin(RetryInterval)))
            {
                Open();
            }

            if (_endpoint == null || TryUse(_endpoint, action))
            {
                return;
            }

            // A device stops responding when it is unplugged, for example. The new default device is opened and
            // the action is repeated once, so that it is not lost.
            Open();
            if (_endpoint != null && !TryUse(_endpoint, action))
            {
                _endpoint = null; // Try again later
            }
        }

        private bool TryUse(IAudioEndpoint endpoint, Action<IAudioEndpoint> action)
        {
            try
            {
                action(endpoint);
                _hasLoggedError = false;
                return true;
            }
            catch (Exception ex) // See Open
            {
                LogError(ex, "{Device} did not respond (HRESULT {HResult:X8})");
                return false;
            }
        }

        private void Open()
        {
            // This must come first. Otherwise, a change that happens while the device is being opened would be lost.
            _isOutdated = false;
            _sinceLastOpen.Restart();
            _endpoint = null;

            try
            {
                _endpoint = open(type);
            }
            catch (Exception ex)
            {
                // .NET turns the error codes of Windows into many different exceptions. For example, if a device
                // disappears while it is being opened, this can be a FileNotFoundException.
                LogError(ex, "{Device} is not available (HRESULT {HResult:X8})");
            }
        }

        // If a device is missing, NEXA keeps trying to open it. Only the first error is logged until it works again.
        private void LogError(Exception error, string message)
        {
            if (!_hasLoggedError)
            {
                _hasLoggedError = true;
                Logger.Warning(error, message, type, error.HResult);
            }
        }
    }
}
