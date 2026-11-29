using System;
using System.Runtime.InteropServices;
using Serilog;
using static NEXA.Infrastructure.Adapters.Output.Native.CoreAudioInterop;

namespace NEXA.Infrastructure.Adapters.Output.Native;

/// <summary>
/// Reports when Windows uses another default device for sound or recording, for example after headphones were
/// connected. Asking Windows for the current device before every action would be too slow (about 1 ms).
/// </summary>
internal sealed class DefaultAudioDeviceWatcher : IMMNotificationClient, IDisposable
{
    private static readonly ILogger Logger = Log.ForContext<DefaultAudioDeviceWatcher>();

    private readonly Action<AudioDeviceType> _changed;
    private IMMDeviceEnumerator? _enumerator; // Windows only reports changes as long as this object exists

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAudioDeviceWatcher"/> class. It does not report anything yet.
    /// </summary>
    /// <param name="changed">Called with the type of the changed device, on a thread that belongs to Windows.
    /// It must return quickly and must not use any audio devices.</param>
    internal DefaultAudioDeviceWatcher(Action<AudioDeviceType> changed)
    {
        _changed = changed;
    }

    /// <summary>
    /// Starts reporting changes.
    /// </summary>
    /// <param name="changed">Called with the type of the changed device (see the constructor).</param>
    /// <returns>An object that stops the reports when it is disposed, or <c>null</c> if Windows does not report changes.</returns>
    public static IDisposable? TryStart(Action<AudioDeviceType> changed)
    {
        try
        {
            DefaultAudioDeviceWatcher watcher = new(changed);
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            enumerator.RegisterEndpointNotificationCallback(watcher);
            watcher._enumerator = enumerator;
            return watcher;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            Logger.Warning(ex, "Changes of the audio devices cannot be detected");
            return null;
        }
    }

    /// <inheritdoc/>
    public void OnDefaultDeviceChanged(int dataFlow, int role, string? deviceId)
    {
        // Windows reports every change once for each role
        if (role == MultimediaRole && Enum.IsDefined((AudioDeviceType)dataFlow))
        {
            _changed((AudioDeviceType)dataFlow);
        }
    }

    /// <inheritdoc/>
    public void OnDeviceStateChanged(string deviceId, int newState)
    {
    }

    /// <inheritdoc/>
    public void OnDeviceAdded(string deviceId)
    {
    }

    /// <inheritdoc/>
    public void OnDeviceRemoved(string deviceId)
    {
    }

    /// <inheritdoc/>
    public void OnPropertyValueChanged(string deviceId, PropertyKey key)
    {
    }

    /// <summary>
    /// Stops reporting changes.
    /// </summary>
    public void Dispose()
    {
        try
        {
            _enumerator?.UnregisterEndpointNotificationCallback(this);
        }
        catch (COMException ex)
        {
            Logger.Warning(ex, "Reporting changes of the audio devices could not be stopped");
        }

        _enumerator = null;
    }
}
