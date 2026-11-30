using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="TwoHandGestureDetector"/> including Maximize, Minimize, Screenshot, and Clap Play/Pause gestures.
/// </summary>
public class TwoHandGestureDetectorTests
{
    private static readonly WindowId Window = new(12345);

    [Fact]
    public void TwoHand_MaximizeGesture_TriggersSuccessfully()
    {
        TwoHandGestureDetector testTwoHand = new();
        FakeInputSink inputSink = new();
        inputSink.LastFocusedWindow = new WindowId(12345);

        Assert.False(testTwoHand.State.IsWindowActive, "2-Hand window should be inactive before fist release.");

        testTwoHand.NotifyFistReleased();
        Assert.True(testTwoHand.State.IsWindowActive, "2-Hand window should be active after fist release.");

        TrackedHand h1 = new();
        TrackedHand h2 = new();
        h1.SmoothedLandmarks2D[8] = new Vector2(600, 300);
        h2.SmoothedLandmarks2D[8] = new Vector2(615, 300);
        h1.SmoothedLandmarks2D[0] = new Vector2(600, 400);
        h1.SmoothedLandmarks2D[9] = new Vector2(600, 350);
        h2.SmoothedLandmarks2D[0] = new Vector2(615, 400);
        h2.SmoothedLandmarks2D[9] = new Vector2(615, 350);

        List<TrackedHand> twoHandsList = [h1, h2];
        testTwoHand.Update(twoHandsList, inputSink);
        testTwoHand.Update(twoHandsList, inputSink);
        Assert.True(testTwoHand.State.IsTouchActive, "Touch anchor should be active.");

        h1.SmoothedLandmarks2D[8] = new Vector2(500, 300);
        h2.SmoothedLandmarks2D[8] = new Vector2(720, 300);
        TwoHandAction? action = testTwoHand.Update(twoHandsList, inputSink);

        Assert.Equal(new MaximizeAction(inputSink.LastFocusedWindow!.Value), action);
        Assert.True(testTwoHand.State.InCooldown, "Cooldown should be active after trigger.");
    }

    [Fact]
    public void TwoHand_CameraFrameScreenshot_TriggersAfterHold()
    {
        FakeTimeProvider time = new();
        TwoHandGestureDetector testScreenDetector = new(time: time);
        FakeInputSink inputSink = new();

        List<TrackedHand> dualLHands = [HandPoses.Create(HandPose.L, 560), HandPoses.Create(HandPose.L, 600)];

        testScreenDetector.Update(dualLHands, inputSink);
        time.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Null(testScreenDetector.Update(dualLHands, inputSink));
        time.Advance(TimeSpan.FromSeconds(0.2));
        TwoHandAction? action = testScreenDetector.Update(dualLHands, inputSink);

        Assert.Equal(new ScreenshotAction(), action);
        Assert.True(testScreenDetector.State.IsScreenshotBlocked, "Screenshot cooldown should engage.");
    }

    [Fact]
    public void TwoHand_ClapPlayPause_TriggersMediaToggle()
    {
        TwoHandGestureDetector testPlayPauseDetector = new();
        FakeInputSink inputSink = new();

        List<TrackedHand> dualPalmHands = [HandPoses.Create(HandPose.Open, 500), HandPoses.Create(HandPose.Open, 515)];

        testPlayPauseDetector.Update(dualPalmHands, inputSink);
        TwoHandAction? action = testPlayPauseDetector.Update(dualPalmHands, inputSink);

        Assert.Equal(new PlayPauseAction(), action);
        Assert.True(testPlayPauseDetector.State.IsMediaPlayPauseInCooldown, "Play/Pause cooldown should engage.");
    }

    // The fingers count as touching up to 38 px. Only from 57 px are they clearly apart.
    [Fact]
    public void Maximize_WhileTheFingersAreNotClearlyApart_DoesNotTrigger()
    {
        TwoHandGestureDetector detector = CreateReadyDetector(new FakeTimeProvider(), out FakeInputSink inputSink);

        detector.Update(CreatePointingHands(10), inputSink);
        detector.Update(CreatePointingHands(10), inputSink);

        Assert.Null(detector.Update(CreatePointingHands(22), inputSink));
        Assert.Null(detector.Update(CreatePointingHands(38), inputSink));
        Assert.Null(detector.Update(CreatePointingHands(45), inputSink));
        Assert.Equal(new MaximizeAction(Window), detector.Update(CreatePointingHands(58), inputSink));
    }

    // The HUD and the animation show the last action for a moment.
    [Fact]
    public void TheLastAction_StaysKnownUntilTheNextOne()
    {
        TwoHandGestureDetector detector = CreateReadyDetector(new FakeTimeProvider(), out FakeInputSink inputSink);
        Assert.Null(detector.State.LastAction);

        detector.Update(CreatePointingHands(10), inputSink);
        detector.Update(CreatePointingHands(10), inputSink);
        detector.Update(CreatePointingHands(200), inputSink);
        Assert.Null(detector.Update([], inputSink));
        Assert.Equal(new MaximizeAction(Window), detector.State.LastAction);

        List<TrackedHand> clappingHands = [HandPoses.Create(HandPose.Open, 500), HandPoses.Create(HandPose.Open, 515)];
        detector.Update(clappingHands, inputSink);
        detector.Update(clappingHands, inputSink);
        Assert.Equal(new PlayPauseAction(), detector.State.LastAction);
    }

    [Fact]
    public void Maximize_AfterALongTouch_StillTriggers()
    {
        FakeTimeProvider time = new();
        TwoHandGestureDetector detector = CreateReadyDetector(time, out FakeInputSink inputSink);

        for (int i = 0; i < 60; i++)
        {
            Assert.Null(detector.Update(CreatePointingHands(10), inputSink));
            time.Advance(TimeSpan.FromMilliseconds(33));
        }

        Assert.Equal(new MaximizeAction(Window), detector.Update(CreatePointingHands(200), inputSink));
    }

    // The fingertips may touch for any length of time, but then they must move apart within 600 ms.
    [Theory]
    [InlineData(100, 599, true)]
    [InlineData(100, 601, false)]
    [InlineData(100, 799, false)]
    [InlineData(100, 801, false)]
    [InlineData(599, 100, true)]
    [InlineData(601, 100, true)]
    [InlineData(799, 100, true)]
    [InlineData(801, 100, true)]
    public void Maximize_OnlyTheTimeAfterTheTouchIsLimited(int touchTime, int separationTime, bool isTriggered)
    {
        FakeTimeProvider time = new();
        TwoHandGestureDetector detector = CreateReadyDetector(time, out FakeInputSink inputSink);
        Assert.Null(detector.Update(CreatePointingHands(10), inputSink));
        time.Advance(TimeSpan.FromMilliseconds(touchTime));
        Assert.Null(detector.Update(CreatePointingHands(10), inputSink));

        time.Advance(TimeSpan.FromMilliseconds(separationTime));

        Assert.Equal(isTriggered, detector.Update(CreatePointingHands(200), inputSink) != null);
    }

    [Fact]
    public void Maximize_WithoutAWindow_DoesNothing()
    {
        TwoHandGestureDetector detector = CreateReadyDetector(new FakeTimeProvider(), out FakeInputSink inputSink);
        inputSink.LastFocusedWindow = null;

        Assert.Null(TouchAndSeparate(detector, inputSink));
    }

    // After a screenshot, the hands are close together and then move apart.
    [Fact]
    public void Maximize_RightAfterAScreenshot_DoesNothing()
    {
        FakeTimeProvider time = new();
        TwoHandGestureDetector detector = CreateReadyDetector(time, out FakeInputSink inputSink);
        detector.State.SinceLastScreenshot.Restart();

        time.Advance(TimeSpan.FromSeconds(1.99));
        Assert.Null(TouchAndSeparate(detector, inputSink));

        time.Advance(TimeSpan.FromSeconds(0.02));
        Assert.Equal(new MaximizeAction(Window), TouchAndSeparate(detector, inputSink));
    }

    // With other distances, the hands do not belong together. The palm size is 100 px.
    [Theory]
    [InlineData(79, false)]
    [InlineData(81, true)]
    [InlineData(399, true)]
    [InlineData(401, false)]
    public void Minimize_DependsOnTheDistanceBetweenTheHands(float distance, bool isMinimized)
    {
        FakeTimeProvider time = new();
        TwoHandGestureDetector detector = CreateReadyDetector(time, out FakeInputSink inputSink);
        TwoHandAction? action = null;

        for (int i = 0; i < 5; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(33));
            action ??= detector.Update([CreateHandAt(500, i * 20), CreateHandAt(500 + distance, i * 20)], inputSink);
        }

        Assert.Equal(isMinimized ? new MinimizeAction(Window) : null, action);
    }

    [Fact]
    public void Suspend_DiscardsTheTouch()
    {
        TwoHandGestureDetector detector = CreateReadyDetector(new FakeTimeProvider(), out FakeInputSink inputSink);
        detector.Update(CreatePointingHands(10), inputSink);
        detector.Update(CreatePointingHands(10), inputSink);
        Assert.True(detector.State.IsTouchActive);

        detector.Suspend();

        Assert.False(detector.State.IsTouchActive);
        Assert.True(detector.State.IsWindowActive);
        Assert.Null(detector.Update(CreatePointingHands(200), inputSink));
    }

    private static TwoHandGestureDetector CreateReadyDetector(FakeTimeProvider time, out FakeInputSink inputSink)
    {
        inputSink = new FakeInputSink { LastFocusedWindow = Window };
        TwoHandGestureDetector detector = new(time: time);
        detector.NotifyFistReleased();
        return detector;
    }

    private static TwoHandAction? TouchAndSeparate(TwoHandGestureDetector detector, FakeInputSink inputSink)
    {
        detector.Update(CreatePointingHands(10), inputSink);
        detector.Update(CreatePointingHands(10), inputSink);
        return detector.Update(CreatePointingHands(200), inputSink);
    }

    private static TrackedHand CreateHandAt(float x, float y)
    {
        TrackedHand hand = new();
        hand.SmoothedLandmarks2D[0] = new Vector2(x, y + 100);
        hand.SmoothedLandmarks2D[9] = new Vector2(x, y);
        hand.SmoothedLandmarks2D[8] = new Vector2(x, y - 100);
        return hand;
    }

    /// <summary>
    /// Creates two hands with a palm size of 100 px and the given distance between the index fingertips.
    /// </summary>
    private static List<TrackedHand> CreatePointingHands(float fingerDistance)
    {
        return [CreatePointingHand(500, 600), CreatePointingHand(800, 600 + fingerDistance)];
    }

    private static TrackedHand CreatePointingHand(float wristX, float fingertipX)
    {
        TrackedHand hand = new() { Gesture = HandGesture.Pointing };
        hand.SmoothedLandmarks2D[0] = new Vector2(wristX, 500);
        hand.SmoothedLandmarks2D[9] = new Vector2(wristX, 400);
        hand.SmoothedLandmarks2D[8] = new Vector2(fingertipX, 300);
        return hand;
    }
}
