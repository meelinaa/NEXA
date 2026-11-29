using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.HearNoEvil;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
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

    // Two touching hands in front of the face are a screenshot frame.
    [Fact]
    public void TouchingHands_DoNothing()
    {
        List<TrackedHand> hands = [CreateHand(600, 400), CreateHand(610, 400)];

        Assert.Equal(0, CountToggles(TimeSpan.FromSeconds(3), hands, Face));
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

    private static TrackedHand CreateHand(float x, float y)
    {
        TrackedHand hand = new();
        hand.SmoothedLandmarks2D[0] = new Vector2(x, y);
        hand.SmoothedLandmarks2D[4] = new Vector2(x - 10, y - 10);
        hand.SmoothedLandmarks2D[8] = new Vector2(x, y - 20);
        hand.SmoothedLandmarks2D[9] = new Vector2(x, y);
        return hand;
    }
}
