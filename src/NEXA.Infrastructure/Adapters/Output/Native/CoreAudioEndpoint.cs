using System;
using System.Runtime.InteropServices;

namespace NEXA.Infrastructure.Adapters.Output.Native;

/// <summary>
/// The types of audio devices. The values match the Windows enumeration <c>EDataFlow</c>.
/// </summary>
internal enum AudioDeviceType
{
    /// <summary>The default device for sound output.</summary>
    Speakers = 0,

    /// <summary>The default device for recording.</summary>
    Microphone = 1
}

/// <summary>
/// The volume and the mute state of an audio device.
/// </summary>
internal interface IAudioEndpoint
{
    /// <summary>
    /// Gets or sets the volume from 0 to 1.
    /// </summary>
    float Volume { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the device is muted.
    /// </summary>
    bool IsMuted { get; set; }
}

/// <summary>
/// Accesses an audio device through the Windows Core Audio API.
/// </summary>
internal sealed class CoreAudioEndpoint : IAudioEndpoint
{
    private const int MultimediaRole = 1;
    private const int AllServerContexts = 23; // CLSCTX_ALL

    private readonly IAudioEndpointVolume _volume;

    private CoreAudioEndpoint(IAudioEndpointVolume volume)
    {
        _volume = volume;
    }

    /// <inheritdoc/>
    public float Volume
    {
        get
        {
            _volume.GetMasterVolumeLevelScalar(out float level);
            return level;
        }
        set
        {
            Guid context = Guid.Empty;
            _volume.SetMasterVolumeLevelScalar(value, ref context);
        }
    }

    /// <inheritdoc/>
    public bool IsMuted
    {
        get
        {
            _volume.GetMute(out bool isMuted);
            return isMuted;
        }
        set
        {
            Guid context = Guid.Empty;
            _volume.SetMute(value, ref context);
        }
    }

    /// <summary>
    /// Opens the default device.
    /// </summary>
    /// <param name="type">The type of device.</param>
    /// <returns>The opened device.</returns>
    /// <exception cref="COMException">There is no such device, or it cannot be opened.</exception>
    public static CoreAudioEndpoint OpenDefault(AudioDeviceType type)
    {
        IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint((int)type, MultimediaRole, out IMMDevice device);

        Guid interfaceId = typeof(IAudioEndpointVolume).GUID;
        device.Activate(ref interfaceId, AllServerContexts, IntPtr.Zero, out object volume);

        return new CoreAudioEndpoint((IAudioEndpointVolume)volume);
    }

    // The methods return void, so .NET turns every error code into an exception. The order must match the Windows
    // interfaces. Methods that NEXA does not use are only needed to keep this order.
    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid interfaceId, int context, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);

        void UnregisterControlChangeNotify(IntPtr notify);

        void GetChannelCount(out int channelCount);

        void SetMasterVolumeLevel(float levelDb, ref Guid eventContext);

        void SetMasterVolumeLevelScalar(float level, ref Guid eventContext);

        void GetMasterVolumeLevel(out float levelDb);

        void GetMasterVolumeLevelScalar(out float level);

        void SetChannelVolumeLevel(int channelNumber, float levelDb, ref Guid eventContext);

        void SetChannelVolumeLevelScalar(int channelNumber, float level, ref Guid eventContext);

        void GetChannelVolumeLevel(int channelNumber, out float levelDb);

        void GetChannelVolumeLevelScalar(int channelNumber, out float level);

        void SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, ref Guid eventContext);

        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
    }
}
