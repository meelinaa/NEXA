using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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

    private readonly FakeEndpoint _speakers = new() { Volume = 0.4f };
    private readonly FakeEndpoint _microphone = new();
    private readonly HashSet<AudioDeviceType> _missing = [];
    private int _openCount;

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
        sink.SetMute(true);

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
        int openCount = _openCount;
        _speakers.FailuresLeft = 1;

        sink.SetMasterVolume(0.8f);

        Assert.Equal(openCount + 1, _openCount);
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

    private Win32AudioSink CreateSink()
    {
        return new Win32AudioSink(type =>
        {
            _openCount++;
            if (_missing.Contains(type))
            {
                throw new COMException("Element not found", DeviceNotFound);
            }

            return type == AudioDeviceType.Speakers ? _speakers : _microphone;
        });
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
