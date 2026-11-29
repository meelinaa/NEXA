using System;
using System.Runtime.InteropServices;

namespace NEXA.Infrastructure.Adapters.Output.Native;

/// <summary>
/// The interfaces of the Windows Core Audio API.
/// <para>
/// The methods return void, so .NET turns every error code into an exception. The order must match the Windows
/// interfaces. Methods that NEXA does not use are only needed to keep this order.
/// </para>
/// </summary>
internal static class CoreAudioInterop
{
    /// <summary>
    /// The role of a device. NEXA uses the default device for music and videos.
    /// </summary>
    public const int MultimediaRole = 1;

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    public class MMDeviceEnumerator
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);

        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);

        void RegisterEndpointNotificationCallback(IMMNotificationClient client);

        void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDevice
    {
        void Activate(ref Guid interfaceId, int context, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    /// <summary>
    /// Windows calls these methods on its own threads when an audio device changes.
    /// </summary>
    [ComImport]
    [Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClient
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int newState);

        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);

        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);

        void OnDefaultDeviceChanged(int dataFlow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);

        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PropertyKey key);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolume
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

    /// <summary>
    /// The name of a changed property. NEXA does not use it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid FormatId;
        public int PropertyId;
    }
}
