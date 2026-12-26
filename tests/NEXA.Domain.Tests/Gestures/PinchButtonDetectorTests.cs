using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="PinchButtonDetector"/>, which turns pinches into mouse buttons.
/// </summary>
public class PinchButtonDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(30);

    private readonly FakeTimeProvider _time = new();
    private readonly PinchButtonDetector _detector;

    public PinchButtonDetectorTests()
    {
        _detector = new PinchButtonDetector(_time);
    }

    [Fact]
    public void TheTestPoses_AreWhatTheirNamesSay()
    {
        Assert.Equal(HandGesture.PinchClosed, HandPoses.Create(HandPose.PointingPinch).Gesture);
        Assert.True(PinchButtonDetector.IsRightClickPose(HandPoses.Create(HandPose.ThumbOnMiddle)));
    }

    [Fact]
    public void AShortPinch_Clicks()
    {
        List<MouseButtonAction> actions = Show(Pinch(), TimeSpan.FromMilliseconds(200));
        Assert.True(_detector.IsPinching);
        actions.AddRange(Show(Point(), FrameTime));

        Assert.Equal([MouseButtonAction.Click], Actions(actions));
        Assert.False(_detector.IsPinching);
    }

    [Fact]
    public void TwoShortPinches_AreADoubleClick_AndAThirdOneClicksAgain()
    {
        List<MouseButtonAction> actions = [];
        for (int i = 0; i < 3; i++)
        {
            actions.AddRange(Show(Pinch(), TimeSpan.FromMilliseconds(120)));
            actions.AddRange(Show(Point(), TimeSpan.FromMilliseconds(120)));
        }

        Assert.Equal([MouseButtonAction.Click, MouseButtonAction.DoubleClick, MouseButtonAction.Click], Actions(actions));
    }

    [Theory]
    [InlineData(150, true)]
    [InlineData(420, false)]
    public void ADoubleClick_NeedsBothPinchesWithinTheTime(int pauseMilliseconds, bool isDouble)
    {
        List<MouseButtonAction> actions = Show(Pinch(), TimeSpan.FromMilliseconds(90));
        actions.AddRange(Show(Point(), TimeSpan.FromMilliseconds(pauseMilliseconds)));
        actions.AddRange(Show(Pinch(), TimeSpan.FromMilliseconds(90)));
        actions.AddRange(Show(Point(), FrameTime));

        MouseButtonAction second = isDouble ? MouseButtonAction.DoubleClick : MouseButtonAction.Click;
        Assert.Equal([MouseButtonAction.Click, second], Actions(actions));
    }

    [Fact]
    public void AHeldPinch_PressesTheButton_AndOpeningItReleasesIt()
    {
        List<MouseButtonAction> actions = Show(Pinch(), TimeSpan.FromMilliseconds(330));
        Assert.Empty(Actions(actions));
        Assert.InRange(_detector.DragProgress, 0.85f, 0.95f);

        actions = Show(Pinch(), TimeSpan.FromSeconds(2));
        Assert.Equal([MouseButtonAction.Press], Actions(actions));
        Assert.True(_detector.IsDragging);
        Assert.Equal(0f, _detector.DragProgress);

        actions = Show(Point(), FrameTime);
        Assert.Equal([MouseButtonAction.Release], Actions(actions));
        Assert.False(_detector.IsDragging);
    }

    // A trembling pinch must not open and close again and again
    [Theory]
    [InlineData(0.3, true)]
    [InlineData(0.45, false)]
    public void AnOpeningPinch_StaysClosedUntilTheReleaseDistance(double palmSizes, bool staysClosed)
    {
        Show(Pinch(), TimeSpan.FromMilliseconds(100));

        List<MouseButtonAction> actions = Show(Point(palmSizes), FrameTime);

        Assert.Equal(staysClosed, _detector.IsPinching);
        Assert.Equal(staysClosed ? [] : [MouseButtonAction.Click], Actions(actions));
    }

    [Theory]
    [InlineData(0.2, true)]
    [InlineData(0.3, false)]
    public void APinch_StartsBelowTheTouchDistance(double palmSizes, bool isPinch)
    {
        Show(Point(palmSizes), FrameTime);

        Assert.Equal(isPinch, _detector.IsPinching);
    }

    // The hand tracking loses a hand for a moment now and then. That must not drop what is being dragged.
    [Theory]
    [InlineData(150, false)]
    [InlineData(240, true)]
    public void WhileDragging_AShortlyLostHandKeepsTheButton(int lostMilliseconds, bool releases)
    {
        Show(Pinch(), TimeSpan.FromMilliseconds(400));

        List<MouseButtonAction> actions = Show(null, TimeSpan.FromMilliseconds(lostMilliseconds));

        Assert.Equal(releases ? [MouseButtonAction.Release] : [], Actions(actions));
        Assert.Equal(!releases, _detector.IsDragging);
    }

    // Each loss of the hand gets its own time
    [Fact]
    public void WhileDragging_TwoShortLossesInARow_KeepTheButton()
    {
        Show(Pinch(), TimeSpan.FromMilliseconds(400));

        List<MouseButtonAction> actions = Show(null, TimeSpan.FromMilliseconds(150));
        actions.AddRange(Show(Pinch(), TimeSpan.FromMilliseconds(60)));
        actions.AddRange(Show(null, TimeSpan.FromMilliseconds(150)));

        Assert.Empty(Actions(actions));
        Assert.True(_detector.IsDragging);
    }

    [Fact]
    public void ALostHand_DoesNotClick()
    {
        List<MouseButtonAction> actions = Show(Pinch(), TimeSpan.FromMilliseconds(100));
        actions.AddRange(Show(null, TimeSpan.FromMilliseconds(500)));
        actions.AddRange(Show(Point(), TimeSpan.FromMilliseconds(100)));

        Assert.Empty(Actions(actions));
    }

    [Fact]
    public void Suspend_TellsWhetherTheButtonMustBeReleased()
    {
        Assert.False(_detector.Suspend());

        Show(Pinch(), TimeSpan.FromMilliseconds(400));
        Assert.True(_detector.Suspend());
        Assert.False(_detector.IsDragging);
        Assert.False(_detector.Suspend());

        // The suspended pinch neither clicks nor drags
        List<MouseButtonAction> actions = Show(Point(), FrameTime);
        Assert.Empty(Actions(actions));
    }

    [Fact]
    public void SwitchingOff_ReleasesTheButtonOnce()
    {
        Show(Pinch(), TimeSpan.FromMilliseconds(400));

        _detector.Enabled = false;
        List<MouseButtonAction> actions = Show(Pinch(), TimeSpan.FromSeconds(1));

        Assert.Equal([MouseButtonAction.Release], Actions(actions));
        Assert.False(_detector.IsPinching);
    }

    [Fact]
    public void TheThumbOnTheMiddleFinger_ClicksRightOnce_UntilItIsLifted()
    {
        List<MouseButtonAction> actions = Show(HandPoses.Create(HandPose.ThumbOnMiddle), TimeSpan.FromSeconds(1));
        Assert.Equal([MouseButtonAction.RightClick], Actions(actions));

        actions = Show(Point(), TimeSpan.FromMilliseconds(60));
        actions.AddRange(Show(HandPoses.Create(HandPose.ThumbOnMiddle), FrameTime));

        Assert.Equal([MouseButtonAction.RightClick], Actions(actions));
    }

    // In a pointing hand, the folded middle finger lies near the thumb. That must never click.
    [Fact]
    public void APointingHand_NeverClicksRight()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Pointing);
        hand.SmoothedLandmarks2D[4] = hand.SmoothedLandmarks2D[12] + new Vector2(3f, 3f);

        Assert.Equal(FingerState.Folded, HandShape.Of(hand).Middle);
        Assert.False(PinchButtonDetector.IsRightClickPose(hand));
        Assert.Empty(Actions(Show(hand, TimeSpan.FromSeconds(1))));
    }

    [Fact]
    public void WithoutAnExtendedIndexFinger_ItIsNoRightClick()
    {
        TrackedHand hand = HandPoses.Create(HandPose.ThumbOnMiddle);
        hand.SmoothedLandmarks2D[7] = hand.SmoothedLandmarks2D[5] + new Vector2(-6f, -14f);
        hand.SmoothedLandmarks2D[8] = hand.SmoothedLandmarks2D[5] + new Vector2(4f, 4f);

        Assert.NotEqual(FingerState.Extended, HandShape.Of(hand).Index);
        Assert.False(PinchButtonDetector.IsRightClickPose(hand));
    }

    // The thumb touches the middle finger, but the index fingertip is so close that it might be a pinch
    [Fact]
    public void WithTheIndexFingertipNearTheThumb_ItIsNoRightClick()
    {
        TrackedHand hand = HandPoses.Create(HandPose.ThumbOnMiddle);
        Vector2 wrist = hand.SmoothedLandmarks2D[0];
        Vector2 thumb = hand.SmoothedLandmarks2D[4];
        hand.SmoothedLandmarks2D[8] = thumb + Vector2.Normalize(thumb - wrist) * 39f;

        Assert.Equal(FingerState.Extended, HandShape.Of(hand).Index);
        Assert.InRange(hand.Distance(4, 8) / hand.PalmSize, 0.3, 0.4);
        Assert.False(PinchButtonDetector.IsRightClickPose(hand));
    }

    [Fact]
    public void ThePinchPoint_LiesBetweenTheThumbAndTheIndexFinger()
    {
        TrackedHand hand = Pinch();

        Show(hand, FrameTime);

        Assert.Equal((hand.SmoothedLandmarks2D[4] + hand.SmoothedLandmarks2D[8]) / 2f, _detector.PinchPoint);
    }

    [Fact]
    public void TheLastAction_IsShownForAMoment()
    {
        Show(Pinch(), FrameTime);
        Show(Point(), FrameTime);

        Assert.Equal(MouseButtonAction.Click, _detector.LastAction);
        Assert.True(_detector.SinceLastAction.IsWithin(TimeSpan.FromMilliseconds(1)));
    }

    private static TrackedHand Pinch()
    {
        return HandPoses.Create(HandPose.PointingPinch);
    }

    // A pointing hand whose thumb tip is the given number of palm sizes away from the index fingertip
    private static TrackedHand Point(double palmSizes = 1.0)
    {
        TrackedHand hand = HandPoses.Create(HandPose.Pointing);
        Vector2 indexTip = hand.SmoothedLandmarks2D[8];
        hand.SmoothedLandmarks2D[4] = indexTip + new Vector2(0f, (float)(palmSizes * hand.PalmSize));
        return hand;
    }

    private static List<MouseButtonAction> Actions(List<MouseButtonAction> actions)
    {
        return actions.FindAll(action => action != MouseButtonAction.None);
    }

    private List<MouseButtonAction> Show(TrackedHand? hand, TimeSpan duration)
    {
        List<MouseButtonAction> actions = [];
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            actions.Add(_detector.Update(hand));
        }

        return actions;
    }
}
