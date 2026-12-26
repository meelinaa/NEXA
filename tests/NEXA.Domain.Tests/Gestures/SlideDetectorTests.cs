using System;
using System.Collections.Generic;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Presentation;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="SlideDetector"/>, which controls a presentation.
/// </summary>
public class SlideDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private readonly FakeTimeProvider _time = new();
    private readonly SlideDetector _detector;

    public SlideDetectorTests()
    {
        _detector = new SlideDetector(_time);
    }

    // As on a touch screen: a swipe to the left pushes the slide away and brings the next one
    [Theory]
    [InlineData(-40f, SlideAction.Next)]
    [InlineData(40f, SlideAction.Previous)]
    public void AQuickSwipeOfTheOpenHand_ChangesTheSlide(float step, SlideAction expected)
    {
        Show(HandPoses.Create(HandPose.Open, 640), frames: 8);

        List<SlideAction> actions = Swipe(640, step, frames: 6);

        Assert.Equal([expected], actions);
        Assert.Equal(expected, _detector.LastAction);
    }

    [Fact]
    public void TwentySwipes_AreTwentySlides()
    {
        List<SlideAction> actions = [];
        for (int i = 0; i < 20; i++)
        {
            Show(HandPoses.Create(HandPose.Open, 800), frames: 25);
            actions.AddRange(Swipe(800, -40f, frames: 8));
        }

        Assert.Equal(20, actions.Count);
        Assert.All(actions, action => Assert.Equal(SlideAction.Next, action));
    }

    // While talking, relaxed hands move fast in all directions, and open hands move slowly or up and down.
    // None of that changes a slide. Only a quick, deliberate swipe of the open hand does.
    [Fact]
    public void HandsThatMoveWhileTalking_NeverChangeASlide()
    {
        HandPose[] relaxed = [HandPose.HalfClosed, HandPose.Claw, HandPose.L, HandPose.Peace, HandPose.Pointing, HandPose.Fist];
        HandPose[] open = [HandPose.Open, HandPose.OpenSideways, HandPose.FourFingers];
        Random random = new(1);
        List<SlideAction> actions = [];

        for (int i = 0; i < 1500; i++)
        {
            TrackedHand hand = i / 30 % 2 == 0
                ? HandPoses.Create(relaxed[random.Next(relaxed.Length)], 640 + (float)(Math.Sin(i * 0.31) * 150), 360 + (float)(Math.Cos(i * 0.37) * 100))
                : HandPoses.Create(open[i / 60 % open.Length], 640 + (float)(Math.Sin(i * 0.05) * 60), 360 + (float)(Math.Cos(i * 0.4) * 80));
            actions.AddRange(Show(hand, frames: 1));
        }

        Assert.Empty(actions);
    }

    // 0.72 palm sizes within 300 ms are too slow, even though the hand moves 2 palm sizes in total
    [Fact]
    public void ASlowMovement_DoesNotChangeTheSlide()
    {
        Show(HandPoses.Create(HandPose.Open, 800), frames: 8);

        Assert.Empty(Swipe(800, -8f, frames: 25));
    }

    // A hand that opens while it moves is a talking hand, not a swipe
    [Fact]
    public void AHandThatOpensDuringTheMovement_DoesNotChangeTheSlide()
    {
        Show(HandPoses.Create(HandPose.HalfClosed, 800), frames: 5);

        List<SlideAction> actions = Swipe(760, -40f, frames: 6);

        Assert.Empty(actions);
    }

    [Theory]
    [InlineData(0.35, true)]
    [InlineData(0.45, false)]
    public void TheHand_MayOnlyMoveALittleUpOrDown(double drift, bool changes)
    {
        Show(HandPoses.Create(HandPose.Open, 640), frames: 8);
        double palmSize = HandPoses.Create(HandPose.Open).PalmSize;
        float down = (float)(drift * palmSize / 4);

        List<SlideAction> actions = [];
        for (int i = 1; i <= 4; i++)
        {
            actions.AddRange(Show(HandPoses.Create(HandPose.Open, 640 - 30 * i, 360 + down * i), frames: 1));
        }

        Assert.Equal(changes, actions.Count == 1);
    }

    [Theory]
    [InlineData(21f, true)]
    [InlineData(19f, false)]
    public void TheSwipe_MustBeLongEnough(float step, bool changes)
    {
        Show(HandPoses.Create(HandPose.Open, 640), frames: 8);

        List<SlideAction> actions = Swipe(640, -step, frames: 5);

        Assert.Equal(changes, actions.Count == 1);
    }

    [Fact]
    public void AfterAChange_TheHandMustWaitBeforeTheNextOne()
    {
        Show(HandPoses.Create(HandPose.Open, 800), frames: 8);
        Assert.Single(Swipe(800, -40f, frames: 6));

        Assert.Empty(Swipe(560, 40f, frames: 18)); // 600 ms
        _time.Advance(TimeSpan.FromMilliseconds(200));

        Show(HandPoses.Create(HandPose.Open, 560), frames: 8);
        Assert.Equal([SlideAction.Previous], Swipe(560, 40f, frames: 6));
    }

    [Fact]
    public void AHeldFist_BlacksOutTheSlideOnce_AndTheNextFistShowsItAgain()
    {
        List<SlideAction> actions = Show(HandPoses.Create(HandPose.Fist), frames: 15);
        Assert.Empty(actions);
        Assert.InRange(_detector.BlackoutProgress, 0.7f, 0.9f);

        actions = Show(HandPoses.Create(HandPose.Fist), frames: 60);
        Assert.Equal([SlideAction.ToggleBlackout], actions);
        Assert.True(_detector.IsBlackedOut);
        Assert.Equal(0f, _detector.BlackoutProgress);

        Show(HandPoses.Create(HandPose.Open), frames: 3);
        actions = Show(HandPoses.Create(HandPose.Fist), frames: 25);

        Assert.Equal([SlideAction.ToggleBlackout], actions);
        Assert.False(_detector.IsBlackedOut);
    }

    [Fact]
    public void ThePointingFinger_IsTheLightDot()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Pointing, 500, 300);

        Show(hand, frames: 1);
        Assert.Equal(hand.SmoothedLandmarks2D[8], _detector.LightDot);

        Show(HandPoses.Create(HandPose.Open), frames: 1);
        Assert.Null(_detector.LightDot);
    }

    [Fact]
    public void WithoutAHand_OrWhenSwitchedOff_NothingHappens()
    {
        Show(HandPoses.Create(HandPose.Pointing), frames: 1);
        Assert.Empty(Show(null, frames: 1));
        Assert.Null(_detector.LightDot);

        _detector.Enabled = false;
        Show(HandPoses.Create(HandPose.Open, 800), frames: 8);
        Assert.Empty(Swipe(800, -40f, frames: 6));
        Assert.Empty(Show(HandPoses.Create(HandPose.Fist), frames: 40));
    }

    [Fact]
    public void Suspend_ForgetsTheFist_ButTheSlideStaysBlackedOut()
    {
        Show(HandPoses.Create(HandPose.Fist), frames: 25);
        Assert.True(_detector.IsBlackedOut);

        _detector.Suspend();
        Show(HandPoses.Create(HandPose.Fist), frames: 10);

        Assert.True(_detector.IsBlackedOut);
        Assert.True(_detector.BlackoutProgress > 0f);
    }

    private List<SlideAction> Swipe(float startX, float step, int frames)
    {
        List<SlideAction> actions = [];
        for (int i = 1; i <= frames; i++)
        {
            actions.AddRange(Show(HandPoses.Create(HandPose.Open, startX + step * i), frames: 1));
        }

        return actions;
    }

    private List<SlideAction> Show(TrackedHand? hand, int frames)
    {
        List<SlideAction> actions = [];
        for (int i = 0; i < frames; i++)
        {
            _time.Advance(FrameTime);
            if (_detector.Update(hand) is { } action)
            {
                actions.Add(action);
            }
        }

        return actions;
    }
}
