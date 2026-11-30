using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.HearNoEvil;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="HearNoEvilDetector"/>, which toggles the speakers when both hands are held at the ears.
/// </summary>
public class HearNoEvilDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private static readonly TrackedFace Face = new()
    {
        LeftEar = new Vector2(750, 400),
        RightEar = new Vector2(450, 400),
        EarRadius = 60f
    };

    private readonly FakeTimeProvider _time = new();
    private readonly HearNoEvilDetector _detector;

    public HearNoEvilDetectorTests()
    {
        _detector = new HearNoEvilDetector(_time);
    }

    [Fact]
    public void HandsAtTheEars_ToggleTheSoundAfterTwoSeconds()
    {
        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(1.9), HandsAtEars(), Face));
        Assert.Equal(1, CountToggles(TimeSpan.FromSeconds(0.3), HandsAtEars(), Face));
        Assert.True(_detector.State.InCooldown);
    }

    [Fact]
    public void AfterAToggle_TheNextOneNeedsFiveSecondsAndANewHold()
    {
        CountToggles(TimeSpan.FromSeconds(2.2), HandsAtEars(), Face);

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(4.5), HandsAtEars(), Face));
        Assert.Equal(1, CountToggles(TimeSpan.FromSeconds(3), HandsAtEars(), Face));
    }

    // Without a face, the ears used to be calculated from the hands, so any two hands were always "at the ears".
    [Theory]
    [InlineData(300, 800)]
    [InlineData(450, 750)]
    [InlineData(200, 1100)]
    public void WithoutAFace_TwoHandsNeverToggleTheSound(float leftX, float rightX)
    {
        List<TrackedHand> hands = [CreateHand(leftX, 300), CreateHand(rightX, 300)];

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(6), hands, face: null));
        Assert.False(_detector.State.IsInProximity);
    }

    // The hands often cover the face while they move to the ears.
    [Fact]
    public void WhenTheFaceWasJustVisible_AHoldCanStartAndFinish()
    {
        _detector.Update([], Face);

        Assert.Equal(1, CountToggles(TimeSpan.FromSeconds(2.2), HandsAtEars(), face: null));
    }

    [Fact]
    public void WhenTheFaceWasVisibleTooLongAgo_NoHoldStarts()
    {
        _detector.Update([], Face);
        _time.Advance(HearNoEvilDetector.MaxFaceAge + FrameTime);

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(3), HandsAtEars(), face: null));
    }

    [Fact]
    public void AfterALongInterruption_TheHoldStartsOver()
    {
        CountToggles(TimeSpan.FromSeconds(1.5), HandsAtEars(), Face);

        _time.Advance(TimeSpan.FromSeconds(0.5));

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(1.5), HandsAtEars(), Face));
        Assert.Equal(1, CountToggles(TimeSpan.FromSeconds(0.7), HandsAtEars(), Face));
    }

    [Fact]
    public void HandsAwayFromTheEars_DoNothing()
    {
        List<TrackedHand> hands = [CreateHand(740, 650), CreateHand(460, 650)];

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(3), hands, Face));
    }

    [Fact]
    public void OneHandAtAnEar_DoesNothing()
    {
        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(3), [CreateHand(740, 410)], Face));
        Assert.False(_detector.State.IsInProximity);
    }

    // If the face is far away, one hand can be close to both ears.
    [Fact]
    public void OneHandAtBothEars_DoesNothing()
    {
        TrackedFace smallFace = new() { LeftEar = new Vector2(620, 400), RightEar = new Vector2(580, 400), EarRadius = 60f };
        List<TrackedHand> hands = [CreateHand(600, 400), CreateHand(1000, 650)];

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(3), hands, smallFace));
        Assert.False(_detector.State.IsInProximity);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(1, 0, 2)]
    [InlineData(2, 0, 1)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 1, 0)]
    public void TheOrderOfTheHands_DoesNotMatter(params int[] order)
    {
        TrackedHand[] hands = [CreateHand(740, 410), CreateHand(460, 410), CreateHand(1100, 650)];

        Assert.Equal(1, CountToggles(TimeSpan.FromSeconds(2.2), [.. order.Select(index => hands[index])], Face));
    }

    // Two touching hands in front of the face are a screenshot frame.
    [Fact]
    public void TouchingHands_DoNothing()
    {
        List<TrackedHand> hands = [CreateHand(600, 400), CreateHand(610, 400)];

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(3), hands, Face));
    }

    // With a small face, the hands used to be accepted too far away from the ears.
    [Theory]
    [InlineData(0.4f, 1.34, true)]
    [InlineData(1.0f, 1.34, true)]
    [InlineData(2.5f, 1.34, true)]
    [InlineData(0.4f, 1.36, false)]
    [InlineData(1.0f, 1.36, false)]
    [InlineData(2.5f, 1.36, false)]
    public void TheDistanceToTheEars_DependsOnTheFace(float scale, double distance, bool isAtEars)
    {
        TrackedFace face = new()
        {
            LeftEar = new Vector2(1000, 400) * scale,
            RightEar = new Vector2(400, 400) * scale,
            EarRadius = 60 * scale
        };
        float offset = (float)(distance * 60);

        // Only the wrists are close enough to the ears
        List<TrackedHand> hands =
        [
            CreateHandWithWristAt(new Vector2(1000, 400 + offset) * scale, 100 * scale),
            CreateHandWithWristAt(new Vector2(400, 400 + offset) * scale, 100 * scale)
        ];
        _detector.Update(hands, face);

        Assert.Equal(isAtEars, _detector.State.IsInProximity);
    }

    [Theory]
    [InlineData(40f, 1.25, true)]
    [InlineData(250f, 1.25, true)]
    [InlineData(40f, 1.15, false)]
    [InlineData(250f, 1.15, false)]
    public void TouchingHands_AreDetectedInAnySize(float size, double palmDistance, bool isAtEars)
    {
        float distance = (float)(palmDistance * HandPoses.Create(HandPose.Open, size: size).PalmSize);
        TrackedFace face = new()
        {
            LeftEar = new Vector2(600 + distance, 400),
            RightEar = new Vector2(600, 400),
            EarRadius = size
        };

        _detector.Update([CreateHand(600 + distance, 400, size), CreateHand(600, 400, size)], face);

        Assert.Equal(isAtEars, _detector.State.IsInProximity);
    }

    private int CountToggles(TimeSpan duration, List<TrackedHand> hands, TrackedFace? face)
    {
        int toggles = 0;
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            if (_detector.Update(hands, face))
            {
                toggles++;
            }
        }

        return toggles;
    }

    private static List<TrackedHand> HandsAtEars()
    {
        return [CreateHand(740, 410), CreateHand(460, 410)];
    }

    private static TrackedHand CreateHand(float x, float y, float size = 100)
    {
        return HandPoses.Create(HandPose.Open, x, y, size);
    }

    /// <summary>
    /// Creates a hand that points down, so that its wrist is its highest point.
    /// </summary>
    private static TrackedHand CreateHandWithWristAt(Vector2 position, float size)
    {
        Vector2 wrist = HandPoses.Create(HandPose.Open, 0, 0, size, rotation: 180).SmoothedLandmarks2D[0];
        return HandPoses.Create(HandPose.Open, position.X - wrist.X, position.Y - wrist.Y, size, rotation: 180);
    }
}
