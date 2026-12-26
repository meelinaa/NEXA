using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NEXA.Infrastructure.Adapters.Output.Native;
using NEXA.Tests.Fakes;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output.Native;

/// <summary>
/// Unit tests for <see cref="DefaultAudioDeviceWatcher"/>. They never change the real devices.
/// </summary>
[SupportedOSPlatform("windows")]
public class DefaultAudioDeviceWatcherTests
{
    private const int Speakers = 0;
    private const int Microphone = 1;
    private const int AllTypes = 2;
    private const int Console = 0;
    private const int Multimedia = 1;
    private const int Communications = 2;

    private readonly List<AudioDeviceType> _changes = [];

    // Windows calls the method through a table of function pointers. With a wrong order or wrong parameters in the
    // interface, it would call another method.
    [Theory]
    [InlineData(Speakers, Multimedia, AudioDeviceType.Speakers)]
    [InlineData(Microphone, Multimedia, AudioDeviceType.Microphone)]
    [InlineData(Speakers, Console, null)]
    [InlineData(Speakers, Communications, null)]
    [InlineData(AllTypes, Multimedia, null)]
    public void ACallFromWindows_ReportsTheChangedDevice(int dataFlow, int role, object? expected)
    {
        DefaultAudioDeviceWatcher watcher = new(_changes.Add);

        Assert.Equal(0, CallLikeWindows(watcher, dataFlow, role, "new device"));

        Assert.Equal(expected == null ? [] : [(AudioDeviceType)expected], _changes);
    }

    // This happens when the last device was removed
    [Fact]
    public void ACallWithoutANewDevice_IsReported()
    {
        DefaultAudioDeviceWatcher watcher = new(_changes.Add);

        Assert.Equal(0, CallLikeWindows(watcher, Speakers, Multimedia, null));

        Assert.Equal([AudioDeviceType.Speakers], _changes);
    }

    // On a PC without the audio service, the result is null.
    [Fact]
    public void Start_NeverFails()
    {
        IDisposable? watcher = DefaultAudioDeviceWatcher.TryStart(_changes.Add);

        watcher?.Dispose();
        watcher?.Dispose(); // A second call does nothing
    }

    // Windows reports an error when a watcher that was never registered is removed. This error would be logged.
    [SpeakersFact]
    public void WithSpeakers_TheWatcherIsRegisteredAndRemoved()
    {
        using LogEntries log = LogEntries.Collect();

        IDisposable? watcher = DefaultAudioDeviceWatcher.TryStart(_changes.Add);

        Assert.NotNull(watcher);
        watcher.Dispose();
        Assert.Empty(log.Messages);
    }

    private static int CallLikeWindows(DefaultAudioDeviceWatcher watcher, int dataFlow, int role, string? deviceId)
    {
        IntPtr pointer = Marshal.GetComInterfaceForObject<DefaultAudioDeviceWatcher, CoreAudioInterop.IMMNotificationClient>(watcher);
        IntPtr id = Marshal.StringToHGlobalUni(deviceId);
        try
        {
            // The first three methods belong to IUnknown, and OnDefaultDeviceChanged is the fourth of the interface
            IntPtr methods = Marshal.ReadIntPtr(pointer);
            IntPtr method = Marshal.ReadIntPtr(methods, (3 + 3) * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer<OnDefaultDeviceChanged>(method)(pointer, dataFlow, role, id);
        }
        finally
        {
            Marshal.FreeHGlobal(id);
            Marshal.Release(pointer);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int OnDefaultDeviceChanged(IntPtr self, int dataFlow, int role, IntPtr deviceId);

    /// <summary>
    /// A test that needs speakers. It must not change them. Without any, for example on a server, it is skipped.
    /// </summary>
    private sealed class SpeakersFactAttribute : FactAttribute
    {
        private static readonly string? Reason = GetReason();

        public SpeakersFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber)
        {
            Skip = Reason;
        }

        private static string? GetReason()
        {
            try
            {
                CoreAudioEndpoint.OpenDefault(AudioDeviceType.Speakers);
                return null;
            }
            catch (Exception ex)
            {
                return $"The default speakers cannot be opened (HRESULT {ex.HResult:X8}).";
            }
        }
    }
}
