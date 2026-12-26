using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Volume;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="VolumeDetector"/>.
/// </summary>
public class VolumeDetectorTests
{
    private readonly FakeAudioSink _audio = new();
    private readonly FakeTimeProvider _time = new();
    private readonly VolumeDetector _detector;

    public VolumeDetectorTests()
    {
        _detector = new VolumeDetector(_time);
    }

    // The volume only changes when the hand turns by at least 2 degrees.
    [Theory]
    [InlineData(1.9, 0.5)]
    [InlineData(-1.9, 0.5)]
    [InlineData(2.1, 0.5 + 2.1 / 75)]
    [InlineData(-2.1, 0.5 - 2.1 / 75)]
    public void SmallTurns_AreIgnored(double degrees, double expected)
    {
        _audio.SetMasterVolume(0.5f);
        Turn(0);

        Turn(degrees, frames: 60);

        Assert.Equal(expected, _audio.GetMasterVolume(), 3);
    }

    [Theory]
    [InlineData(0.9f, 60, 1.0)]
    [InlineData(0.1f, -60, 0.0)]
    public void TheVolume_StaysBetween0And1(float start, double degrees, double expected)
    {
        _audio.SetMasterVolume(start);
        Turn(0);

        Turn(degrees, frames: 120);

        Assert.Equal(expected, _audio.GetMasterVolume(), 3);
    }

    // When turning past 180 degrees, the angle jumps to -180 degrees. This must not count as a full turn.
    [Theory]
    [InlineData(10)]
    [InlineData(-10)]
    public void TurningPast180Degrees_IsASmallTurn(double degrees)
    {
        double start = 180 - GetIndexAngle();
        Assert.True(Math.Sign(GetIndexAngle(start - 5)) != Math.Sign(GetIndexAngle(start + 5)));
        _audio.SetMasterVolume(0.5f);
        Turn(start - degrees / 2);

        Turn(start + degrees / 2, frames: 60);

        Assert.Equal(0.5 + degrees / 75, _audio.GetMasterVolume(), 3);
    }

    // For example, when Windows switches to headphones. Otherwise, they would suddenly become as loud as the speakers.
    [Theory]
    [InlineData(0.8f, 0.2f)]
    [InlineData(0.2f, 0.8f)]
    public void IfSomethingElseChangesTheVolume_TheGestureContinuesFromThere(float before, float after)
    {
        _audio.SetMasterVolume(before);
        Turn(0);
        Turn(5, frames: 30);

        _audio.SetMasterVolume(after);
        Turn(5, frames: 30);
        Assert.Equal(after, _audio.GetMasterVolume());

        Turn(5 + 7.5, frames: 60);
        Assert.Equal(after + 0.1, _audio.GetMasterVolume(), 3);
    }

    // Single frames can be recognized incorrectly. The gesture must not start over, because the turn so far would be lost.
    [Fact]
    public void AShortInterruption_IsIgnored()
    {
        _audio.SetMasterVolume(0.5f);
        Turn(0);

        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Null(_detector.Update(HandPoses.Create(HandPose.HalfClosed), _audio));
        Assert.True(_detector.State.IsActive);

        Turn(15, frames: 60);
        Assert.Equal(0.7, _audio.GetMasterVolume(), 3);
    }

    [Fact]
    public void AfterALongerInterruption_TheGestureStartsOver()
    {
        _audio.SetMasterVolume(0.5f);
        Turn(0);

        _time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Null(_detector.Update(HandPoses.Create(HandPose.HalfClosed), _audio));
        Assert.False(_detector.State.IsActive);

        Turn(15, frames: 60);
        Assert.Equal(0.5, _audio.GetMasterVolume(), 3);
    }

    // Setting the same volume again could undo a change that something else has just made.
    [Fact]
    public void WhenTheGestureStarts_TheVolumeIsNotSet()
    {
        Assert.Null(_detector.Update(HandPoses.Create(HandPose.L), _audio));
        Assert.True(_detector.State.IsActive);
    }

    // Some devices round the volume. This must not stop the gesture.
    [Fact]
    public void RoundedValues_DoNotStopTheGesture()
    {
        _audio.SetMasterVolume(0.5f);
        Turn(0);

        for (int i = 0; i < 60; i++)
        {
            float? volume = _detector.Update(HandPoses.Create(HandPose.L, rotation: 15), _audio);
            Assert.NotNull(volume);
            _audio.SetMasterVolume(MathF.Round(volume.Value * 25) / 25); // Only every 4 percentage points
        }

        Assert.Equal(0.7, _detector.State.SmoothedVolume, 3);
    }

    private static double GetIndexAngle(double rotation = 0)
    {
        Vector2[] landmarks = HandPoses.Create(HandPose.L, rotation: rotation).SmoothedLandmarks2D;
        return Math.Atan2(landmarks[8].Y - landmarks[5].Y, landmarks[8].X - landmarks[5].X) * 180 / Math.PI;
    }

    private void Turn(double rotation, int frames = 1)
    {
        for (int i = 0; i < frames; i++)
        {
            float previous = _audio.GetMasterVolume();
            float volume = _detector.Update(HandPoses.Create(HandPose.L, rotation: rotation), _audio) ?? previous;

            Assert.True(_detector.State.IsActive);
            Assert.InRange(volume, previous - VolumeDetector.MaxChangePerFrame - 1e-4f, previous + VolumeDetector.MaxChangePerFrame + 1e-4f);
            _audio.SetMasterVolume(volume);
        }
    }
}
