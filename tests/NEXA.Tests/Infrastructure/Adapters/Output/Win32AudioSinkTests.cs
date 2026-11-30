using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Volume;
using NEXA.Infrastructure.Adapters.Output;
using NEXA.Infrastructure.Adapters.Output.Native;
using NEXA.Presentation.Gestures.Volume;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output;

/// <summary>
/// Unit tests for <see cref="Win32AudioSink"/> with simulated devices. They never change the real sound settings.
/// </summary>
public class Win32AudioSinkTests
{
    // Windows reports this error if there is no such device.
    private const int DeviceNotFound = unchecked((int)0x80070490);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeEndpoint _microphone = new();
    private readonly HashSet<AudioDeviceType> _missing = [];
    private readonly List<AudioDeviceType> _opened = [];
    private FakeEndpoint _speakers = new() { Volume = 0.4f };
    private Action<AudioDeviceType>? _reportChange;
    private Action? _whileOpening;

    /// <summary>
    /// Error codes of Windows. .NET turns them into different exceptions.
    /// </summary>
    public static TheoryData<uint> ErrorCodes => new()
    {
        0x88890004, // The device is no longer available: COMException
        0x80070005, // UnauthorizedAccessException
        0x80070002, // FileNotFoundException
        0x80070003, // DirectoryNotFoundException
        0x80070057, // ArgumentException
        0x80004001, // NotImplementedException
        0x80004003 // NullReferenceException
    };

    [Fact]
    public void SpeakersAndMicrophone_AreControlledSeparately()
    {
        Win32AudioSink sink = CreateSink();
        Assert.Equal(0.4f, sink.GetMasterVolume());

        sink.SetMasterVolume(0.7f);
        sink.ToggleMicrophoneMute();

        Assert.Equal(0.7f, _speakers.Volume);
        Assert.False(_speakers.IsMuted);
        Assert.True(_microphone.IsMuted);
        Assert.True(sink.IsMicrophoneMuted());
        Assert.False(sink.IsMuted());
    }

    // A missing microphone used to disable the speaker control, too.
    [Fact]
    public void WithoutAMicrophone_TheSpeakersStillWork()
    {
        _missing.Add(AudioDeviceType.Microphone);
        Win32AudioSink sink = CreateSink();

        Assert.Equal(0.4f, sink.GetMasterVolume());
        sink.SetMasterVolume(0.9f);
        sink.ToggleMute();

        Assert.Equal(0.9f, _speakers.Volume);
        Assert.True(_speakers.IsMuted);
        Assert.False(sink.IsMicrophoneMuted());
    }

    [Fact]
    public void WithoutSpeakers_TheMicrophoneStillWorks()
    {
        _missing.Add(AudioDeviceType.Speakers);
        Win32AudioSink sink = CreateSink();

        sink.ToggleMicrophoneMute();

        Assert.True(_microphone.IsMuted);
    }

    [Fact]
    public void WithoutAnyDevice_TheLastValuesAreRemembered()
    {
        _missing.Add(AudioDeviceType.Speakers);
        _missing.Add(AudioDeviceType.Microphone);
        Win32AudioSink sink = CreateSink();

        sink.SetMasterVolume(0.2f);
        sink.ToggleMute();

        Assert.Equal(0.2f, sink.GetMasterVolume());
        Assert.True(sink.IsMuted());
        Assert.False(sink.IsMicrophoneMuted());
    }

    [Theory]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 1f)]
    public void InvalidVolume_IsLimited(float volume, float expected)
    {
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();

        sink.SetMasterVolume(volume);

        Assert.Equal(expected, _speakers.Volume);
    }

    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public void WhenTheDeviceStopsResponding_ItIsOpenedAgainAndTheActionIsRepeated(uint error)
    {
        Win32AudioSink sink = CreateSink();
        _microphone.Error = error;
        _microphone.FailuresLeft = 1;

        sink.ToggleMicrophoneMute();

        Assert.Equal([AudioDeviceType.Microphone, AudioDeviceType.Microphone], _opened);
        Assert.True(_microphone.IsMuted);
    }

    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public void WhenTheDeviceKeepsFailing_NothingIsThrown(uint error)
    {
        Win32AudioSink sink = CreateSink();
        _speakers.Error = error;
        _speakers.FailuresLeft = int.MaxValue;

        Assert.Equal(0.5f, sink.GetMasterVolume());
        sink.SetMasterVolume(0.8f);

        Assert.Equal(0.8f, sink.GetMasterVolume());
    }

    // A device can disappear while it is being opened. The old one must not be used any longer.
    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public void IfTheNewDeviceCannotBeOpened_TheOldOneStaysTheSame(uint error)
    {
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();
        FakeEndpoint oldDevice = _speakers;
        _whileOpening = () => throw CreateException(error);
        _reportChange!(AudioDeviceType.Speakers);

        sink.GetMasterVolume();
        sink.SetMasterVolume(0.9f);
        sink.ToggleMute();
        Assert.Equal((0.4f, false), (oldDevice.Volume, oldDevice.IsMuted));

        _whileOpening = null;
        _speakers = new FakeEndpoint { Volume = 0.1f };
        _time.Advance(Win32AudioSink.RetryInterval + TimeSpan.FromMilliseconds(1));
        Assert.Equal(0.1f, sink.GetMasterVolume());
    }

    // Trying it again with every frame would slow down NEXA and fill the log
    [Fact]
    public void ADeviceThatKeepsFailing_IsTriedAgainLater()
    {
        Win32AudioSink sink = CreateSink();
        _speakers.FailuresLeft = int.MaxValue;
        sink.ToggleMute();
        _opened.Clear();

        _time.Advance(Win32AudioSink.RetryInterval);
        sink.ToggleMute();
        Assert.Empty(_opened);

        _speakers.FailuresLeft = 0;
        _time.Advance(TimeSpan.FromMilliseconds(1));
        sink.ToggleMute();

        Assert.Equal([AudioDeviceType.Speakers], _opened);
        Assert.True(_speakers.IsMuted);
    }

    // NEXA tries to open a missing device every 2 seconds. Once it has worked, a new error is logged again.
    [Fact]
    public void ADeviceThatKeepsFailing_IsOnlyLoggedOnce()
    {
        using LogEntries log = LogEntries.Collect();
        Win32AudioSink sink = CreateSink();
        _missing.Add(AudioDeviceType.Speakers);

        for (int i = 0; i < 3; i++)
        {
            sink.GetMasterVolume();
            _time.Advance(Win32AudioSink.RetryInterval + TimeSpan.FromMilliseconds(1));
        }

        Assert.Single(log.All);

        _missing.Clear();
        sink.GetMasterVolume();
        _speakers.FailuresLeft = int.MaxValue;
        sink.GetMasterVolume();

        Assert.Equal(2, log.All.Count);
    }

    // It can be read, but not changed. Opening it again for every frame would slow down NEXA.
    [Fact]
    public void ADeviceWhoseVolumeCannotBeChanged_IsOpenedAgainLater()
    {
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();
        _opened.Clear();
        _speakers.FailuresLeft = 1;

        sink.SetMasterVolume(0.8f);
        sink.GetMasterVolume();
        Assert.Empty(_opened);

        _time.Advance(Win32AudioSink.RetryInterval + TimeSpan.FromMilliseconds(1));
        Assert.Equal(0.4f, sink.GetMasterVolume());
        Assert.Equal([AudioDeviceType.Speakers], _opened);
    }

    // The volume was calculated for the old device. On the new one, it could be far too loud.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AVolumeForTheOldDevice_IsNotUsedForTheNewOne(bool isReported)
    {
        _speakers.Volume = 0.8f;
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();

        FakeEndpoint oldDevice = _speakers;
        _speakers = new FakeEndpoint { Volume = 0.1f };
        if (isReported)
        {
            _reportChange!(AudioDeviceType.Speakers);
        }
        else
        {
            oldDevice.FailuresLeft = 1; // It was unplugged, and Windows has not reported the change yet
        }

        sink.SetMasterVolume(0.9f);
        Assert.Equal((0.8f, 0.1f), (oldDevice.Volume, _speakers.Volume));

        _time.Advance(Win32AudioSink.RetryInterval + TimeSpan.FromMilliseconds(1));
        Assert.Equal(0.1f, sink.GetMasterVolume());
    }

    // The same from the hand to the device. The change can also happen while the L is not recognized for a moment.
    [Theory]
    [InlineData(HandPose.L)]
    [InlineData(HandPose.HalfClosed)]
    public void ADeviceThatChangesDuringTheVolumeGesture_KeepsItsVolume(HandPose poseAfterTheChange)
    {
        _speakers.Volume = 0.8f;
        VolumeController controller = new(CreateSink(), new VolumeDetector(_time));
        controller.Update(HandPoses.Create(HandPose.L));
        controller.Update(HandPoses.Create(HandPose.L));

        _speakers = new FakeEndpoint { Volume = 0.1f };
        _reportChange!(AudioDeviceType.Speakers);
        controller.Update(HandPoses.Create(poseAfterTheChange));
        controller.Update(HandPoses.Create(HandPose.L));
        controller.Update(HandPoses.Create(HandPose.L));

        Assert.True(controller.IsEngaged);
        Assert.Equal(0.1f, _speakers.Volume);
    }

    // The old device still works here, for example when headphones are connected to a PC with speakers.
    [Fact]
    public void WhenTheDefaultDeviceChanges_TheNextActionUsesTheNewDevice()
    {
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();
        FakeEndpoint oldDevice = _speakers;

        _speakers = new FakeEndpoint { Volume = 0.1f };
        _reportChange!(AudioDeviceType.Speakers);

        Assert.Equal(0.1f, sink.GetMasterVolume());
        sink.SetMasterVolume(0.2f);
        sink.ToggleMute();
        Assert.Equal((0.2f, true), (_speakers.Volume, _speakers.IsMuted));
        Assert.Equal((0.4f, false), (oldDevice.Volume, oldDevice.IsMuted));
    }

    [Fact]
    public void AChange_OnlyAffectsDevicesOfTheSameType()
    {
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();
        sink.IsMicrophoneMuted();
        _opened.Clear();

        _reportChange!(AudioDeviceType.Microphone);
        sink.GetMasterVolume();
        sink.IsMicrophoneMuted();
        sink.IsMicrophoneMuted();

        Assert.Equal([AudioDeviceType.Microphone], _opened);
    }

    [Fact]
    public void AChangeWhileTheDeviceIsBeingOpened_IsNotLost()
    {
        Win32AudioSink sink = CreateSink();
        _whileOpening = () =>
        {
            _whileOpening = null;
            _reportChange!(AudioDeviceType.Speakers);
        };
        sink.GetMasterVolume(); // Opens the device that has just been replaced
        _speakers = new FakeEndpoint { Volume = 0.1f };

        Assert.Equal(0.1f, sink.GetMasterVolume());
    }

    [Fact]
    public void ADeviceThatIsConnectedLater_IsUsedImmediately()
    {
        _missing.Add(AudioDeviceType.Speakers);
        Win32AudioSink sink = CreateSink();
        Assert.Equal(0.5f, sink.GetMasterVolume());

        _missing.Clear();
        _reportChange!(AudioDeviceType.Speakers);

        Assert.Equal(0.4f, sink.GetMasterVolume());
    }

    [Fact]
    public void WithoutReports_AMissingDeviceIsOpenedAfterAWhile()
    {
        _missing.Add(AudioDeviceType.Speakers);
        Win32AudioSink sink = CreateSink();
        sink.GetMasterVolume();
        _missing.Clear();
        _opened.Clear();

        _time.Advance(Win32AudioSink.RetryInterval);
        Assert.Equal(0.5f, sink.GetMasterVolume());
        Assert.Empty(_opened);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(0.4f, sink.GetMasterVolume());
    }

    [Fact]
    public void Dispose_StopsTheReports()
    {
        Win32AudioSink sink = CreateSink();
        Assert.NotNull(_reportChange);

        sink.Dispose();

        Assert.Null(_reportChange);
    }

    private Win32AudioSink CreateSink()
    {
        return new Win32AudioSink(Open, Watch, _time);
    }

    private FakeEndpoint Open(AudioDeviceType type)
    {
        _opened.Add(type);
        FakeEndpoint result = type == AudioDeviceType.Speakers ? _speakers : _microphone;
        _whileOpening?.Invoke();
        return _missing.Contains(type) ? throw new COMException("Element not found", DeviceNotFound) : result;
    }

    private static Exception CreateException(uint error)
    {
        return Marshal.GetExceptionForHR(unchecked((int)error))!;
    }

    private Subscription Watch(Action<AudioDeviceType> changed)
    {
        _reportChange = changed;
        return new Subscription(() => _reportChange = null);
    }

    private sealed class Subscription(Action end) : IDisposable
    {
        public void Dispose()
        {
            end();
        }
    }

    private sealed class FakeEndpoint : IAudioEndpoint
    {
        private float _volume;
        private bool _isMuted;

        public int FailuresLeft { get; set; }

        public uint Error { get; set; } = 0x88890004; // The device is no longer available

        public float Volume
        {
            get
            {
                ThrowIfFailing();
                return _volume;
            }
            set
            {
                ThrowIfFailing();
                _volume = value;
            }
        }

        public bool IsMuted
        {
            get
            {
                ThrowIfFailing();
                return _isMuted;
            }
            set
            {
                ThrowIfFailing();
                _isMuted = value;
            }
        }

        private void ThrowIfFailing()
        {
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw CreateException(Error);
            }
        }
    }
}
