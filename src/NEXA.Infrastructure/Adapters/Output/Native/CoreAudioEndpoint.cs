using System;
using System.Runtime.InteropServices;
using static NEXA.Infrastructure.Adapters.Output.Native.CoreAudioInterop;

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
    /// <exception cref="Exception">There is no such device, or it cannot be opened. The type depends on the error
    /// code of Windows.</exception>
    public static CoreAudioEndpoint OpenDefault(AudioDeviceType type)
    {
        IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint((int)type, MultimediaRole, out IMMDevice device);

        Guid interfaceId = typeof(IAudioEndpointVolume).GUID;
        device.Activate(ref interfaceId, AllServerContexts, IntPtr.Zero, out object volume);

        return new CoreAudioEndpoint((IAudioEndpointVolume)volume);
    }
}
