using System;
using System.Runtime.InteropServices;
using NEXA.Domain.Abstractions;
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
/// Both devices are independent, so the speakers also work on a PC without a microphone.
/// </para>
/// <para>
/// <b>Why it is used:</b> Provides zero-dependency, low-latency, stepless master volume control without third-party NuGet packages.
/// </para>
/// </summary>
public class Win32AudioSink : IAudioSink
{
    private static readonly ILogger Logger = Log.ForContext<Win32AudioSink>();

    private readonly AudioDevice _speakers;
    private readonly AudioDevice _microphone;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32AudioSink"/> class and opens the default audio devices.
    /// </summary>
    public Win32AudioSink()
        : this(CoreAudioEndpoint.OpenDefault)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32AudioSink"/> class with custom devices, for example in tests.
    /// </summary>
    /// <param name="openDevice">Opens a device. It may be called again if the device stops responding.</param>
    internal Win32AudioSink(Func<AudioDeviceType, IAudioEndpoint> openDevice)
    {
        _speakers = new AudioDevice(AudioDeviceType.Speakers, openDevice);
        _microphone = new AudioDevice(AudioDeviceType.Microphone, openDevice);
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
    public void SetMute(bool isMuted)
    {
        _speakers.SetMute(isMuted);
    }

    /// <inheritdoc/>
    public bool IsMuted()
    {
        return _speakers.GetMute();
    }

    /// <inheritdoc/>
    public void ToggleMute()
    {
        SetMute(!IsMuted());
    }

    /// <inheritdoc/>
    public void SetMicrophoneMute(bool isMuted)
    {
        _microphone.SetMute(isMuted);
    }

    /// <inheritdoc/>
    public bool IsMicrophoneMuted()
    {
        return _microphone.GetMute();
    }

    /// <inheritdoc/>
    public void ToggleMicrophoneMute()
    {
        SetMicrophoneMute(!IsMicrophoneMuted());
    }

    /// <summary>
    /// A single audio device. If it is not available, only the remembered values change.
    /// </summary>
    private sealed class AudioDevice
    {
        private const int MaxAttempts = 2;

        private readonly AudioDeviceType _type;
        private readonly Func<AudioDeviceType, IAudioEndpoint> _open;
        private IAudioEndpoint? _endpoint;
        private float _volume = 0.5f;
        private bool _isMuted;

        public AudioDevice(AudioDeviceType type, Func<AudioDeviceType, IAudioEndpoint> open)
        {
            _type = type;
            _open = open;
            _endpoint = TryOpen();
        }

        public float GetVolume()
        {
            TryUse(endpoint => _volume = endpoint.Volume);
            return _volume;
        }

        public void SetVolume(float volume)
        {
            _volume = volume;
            TryUse(endpoint => endpoint.Volume = volume);
        }

        public bool GetMute()
        {
            TryUse(endpoint => _isMuted = endpoint.IsMuted);
            return _isMuted;
        }

        public void SetMute(bool isMuted)
        {
            _isMuted = isMuted;
            TryUse(endpoint => endpoint.IsMuted = isMuted);
        }

        // A device stops responding when it is unplugged, for example. In this case, the new default device
        // is opened and the action is repeated once, so that it is not lost.
        private void TryUse(Action<IAudioEndpoint> action)
        {
            for (int attempt = 1; attempt <= MaxAttempts && _endpoint != null; attempt++)
            {
                try
                {
                    action(_endpoint);
                    return;
                }
                catch (Exception ex) when (IsDeviceError(ex))
                {
                    Logger.Warning(ex, "{Device} did not respond (attempt {Attempt} of {Max})", _type, attempt, MaxAttempts);
                    _endpoint = TryOpen();
                }
            }
        }

        private IAudioEndpoint? TryOpen()
        {
            try
            {
                return _open(_type);
            }
            catch (Exception ex) when (IsDeviceError(ex))
            {
                Logger.Warning(ex, "{Device} is not available (HRESULT {HResult:X8})", _type, ex.HResult);
                return null;
            }
        }

        private static bool IsDeviceError(Exception error)
        {
            return error is COMException or InvalidCastException or UnauthorizedAccessException;
        }
    }
}
