using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Time.Testing;
using NEXA.Infrastructure.Adapters.Output;
using NEXA.Infrastructure.Adapters.Output.Native;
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

    [Fact]
    public void SpeakersAndMicrophone_AreControlledSeparately()
    {
        Win32AudioSink sink = CreateSink();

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
        CreateSink().SetMasterVolume(volume);

        Assert.Equal(expected, _speakers.Volume);
    }

    [Fact]
    public void WhenTheDeviceStopsResponding_ItIsOpenedAgainAndTheActionIsRepeated()
    {
        Win32AudioSink sink = CreateSink();
        _speakers.FailuresLeft = 1;

        sink.SetMasterVolume(0.8f);

        Assert.Equal([AudioDeviceType.Speakers, AudioDeviceType.Speakers], _opened);
        Assert.Equal(0.8f, _speakers.Volume);
    }

    [Fact]
    public void WhenTheDeviceKeepsFailing_NothingIsThrown()
    {
        Win32AudioSink sink = CreateSink();
        _speakers.FailuresLeft = int.MaxValue;

        sink.SetMasterVolume(0.8f);

        Assert.Equal(0.8f, sink.GetMasterVolume());
    }

    // Trying it again with every frame would slow down NEXA and fill the log
    [Fact]
    public void ADeviceThatKeepsFailing_IsTriedAgainLater()
    {
        Win32AudioSink sink = CreateSink();
        _speakers.FailuresLeft = int.MaxValue;
        sink.SetMasterVolume(0.8f);
        _opened.Clear();

        _time.Advance(Win32AudioSink.RetryInterval);
        sink.SetMasterVolume(0.7f);
        Assert.Empty(_opened);

        _speakers.FailuresLeft = 0;
        _time.Advance(TimeSpan.FromMilliseconds(1));
        sink.SetMasterVolume(0.6f);

        Assert.Equal([AudioDeviceType.Speakers], _opened);
        Assert.Equal(0.6f, _speakers.Volume);
    }

    // The old device still works here, for example when headphones are connected to a PC with speakers.
    [Fact]
    public void WhenTheDefaultDeviceChanges_TheNextActionUsesTheNewDevice()
    {
        Win32AudioSink sink = CreateSink();
        sink.SetMasterVolume(0.8f);
        FakeEndpoint oldDevice = _speakers;

        _speakers = new FakeEndpoint { Volume = 0.1f };
        _reportChange!(AudioDeviceType.Speakers);

        Assert.Equal(0.1f, sink.GetMasterVolume());
        sink.ToggleMute();
        Assert.True(_speakers.IsMuted);
        Assert.False(oldDevice.IsMuted);
        Assert.Equal(0.8f, oldDevice.Volume);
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
                throw new COMException("The device was removed");
            }
        }
    }
}
