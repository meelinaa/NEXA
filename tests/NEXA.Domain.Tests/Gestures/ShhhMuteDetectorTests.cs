using System;
using System.Drawing;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.ShhhMute;
using NEXA.Domain.Tracking.Face;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="ShhhMuteDetector"/>. Four fingers in front of the mouth mute the microphone.
/// </summary>
public class ShhhMuteDetectorTests
{
    private const float MouthX = 600;
    private const float MouthY = 400;

    private readonly FakeTimeProvider _time = new();
    private readonly ShhhMuteDetector _detector;
    private readonly TrackedFace _face = new()
    {
        BoundingBox = new RectangleF(500, 200, 200, 260),
        MouthCenter = new Vector2(MouthX, MouthY),
        MouthRadius = 50
    };

    public ShhhMuteDetectorTests()
    {
        _detector = new ShhhMuteDetector(_time);
    }

    [Fact]
    public void FourFingersAtTheMouth_TriggerAfterTwoSeconds()
    {
        Assert.False(Update(HandPose.FourFingers));
        _time.Advance(TimeSpan.FromSeconds(1.9));
        Assert.False(Update(HandPose.FourFingers));
        _time.Advance(TimeSpan.FromSeconds(0.1));
        Assert.True(Update(HandPose.FourFingers));

        Assert.True(_detector.State.InCooldown);
    }

    // The old rule also accepted half of all claw-like hands. An open hand with a spread thumb means something else.
    [Theory]
    [InlineData(HandPose.Open, 0)]
    [InlineData(HandPose.Claw, 0)]
    [InlineData(HandPose.Peace, 0)]
    [InlineData(HandPose.FourFingers, 180)] // Upside down
    public void OtherPoses_DoNotTrigger(HandPose pose, double rotation)
    {
        Update(pose, rotation);

        Assert.False(_detector.State.IsInProximity);
        Assert.False(_detector.State.HoldTimer.IsRunning);
    }

    // Single frames can be recognized incorrectly.
    [Fact]
    public void AShortInterruption_DoesNotStopTheCountdown()
    {
        Update(HandPose.FourFingers);
        _time.Advance(TimeSpan.FromSeconds(1.9));
        Update(HandPose.FourFingers);

        _time.Advance(TimeSpan.FromSeconds(0.05));
        Assert.False(Update(HandPose.Claw));

        _time.Advance(TimeSpan.FromSeconds(0.05));
        Assert.True(Update(HandPose.FourFingers));
    }

    [Fact]
    public void ALongerInterruption_StopsTheCountdown()
    {
        Update(HandPose.FourFingers);
        _time.Advance(TimeSpan.FromSeconds(1.8));
        Update(HandPose.FourFingers);

        _time.Advance(TimeSpan.FromSeconds(0.2));
        Assert.False(Update(HandPose.Claw));

        Assert.False(Update(HandPose.FourFingers));
        Assert.Equal(TimeSpan.Zero, _detector.State.HoldTimer.Elapsed);
    }

    private bool Update(HandPose pose, double rotation = 0)
    {
        return _detector.Update(HandPoses.CreateAtFingertip(pose, MouthX, MouthY, rotation: rotation), _face);
    }
}
