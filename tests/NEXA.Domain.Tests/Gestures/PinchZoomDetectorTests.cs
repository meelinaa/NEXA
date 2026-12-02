using System;
using System.Collections.Generic;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Zoom;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="PinchZoomDetector"/>, which zooms with two pinching hands.
/// </summary>
public class PinchZoomDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private readonly FakeTimeProvider _time = new();
    private readonly PinchZoomDetector _detector;

    public PinchZoomDetectorTests()
    {
        _detector = new PinchZoomDetector(_time);
    }

    [Fact]
    public void ThePinchPose_IsAPinch()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Pinch);

        Assert.True(PinchZoomDetector.IsPinch(hand));
        Assert.Equal((hand.SmoothedLandmarks2D[4] + hand.SmoothedLandmarks2D[8]) / 2f, PinchZoomDetector.GetPinchPoint(hand));
    }

    // A closed pinch has no other extended finger, but it is a pinch too
    [Theory]
    [InlineData(HandGesture.Pinch, true)]
    [InlineData(HandGesture.PinchClosed, true)]
    [InlineData(HandGesture.L, false)]
    [InlineData(HandGesture.Pointing, false)]
    [InlineData(HandGesture.Fist, false)]
    [InlineData(HandGesture.OpenPalm, false)]
    public void OnlyBothKindsOfPinch_Count(HandGesture gesture, bool isPinch)
    {
        TrackedHand hand = HandPoses.Create(HandPose.Pinch);
        hand.Gesture = gesture;

        Assert.Equal(isPinch, PinchZoomDetector.IsPinch(hand));
    }

    // Two hands that hold still must never zoom, also when they tremble a little
    [Fact]
    public void TwoStillHands_NeverZoom()
    {
        List<int> steps = [];
        for (int i = 0; i < 120; i++)
        {
            float tremble = i % 2 == 0 ? 0f : 15f; // 0.15 palm sizes per hand, 0.3 together
            steps.Add(Update(Pinch(400 - tremble), Pinch(800 + tremble)));
        }

        Assert.All(steps, step => Assert.Equal(0, step));
        Assert.True(_detector.IsZooming);
        Assert.Equal(0, _detector.TotalSteps);
    }

    [Theory]
    [InlineData(11f, 1)]
    [InlineData(-11f, -1)]
    public void MovingThePinchesApart_ZoomsIn(float step, int sign)
    {
        Hold(400, 800);

        // Each hand moves 11 pixels per frame, so the distance changes by 0.22 palm sizes per frame
        List<int> steps = [];
        for (int i = 1; i <= 10; i++)
        {
            steps.Add(Update(Pinch(400 - step * i), Pinch(800 + step * i)));
        }

        Assert.Equal([0, sign, 0, sign, 0, sign, 0, sign, 0, sign], steps);
        Assert.Equal(5 * sign, _detector.TotalSteps);
    }

    // The distance is measured in palm sizes, so the user can sit near the camera or far away
    [Theory]
    [InlineData(50f, 0.41, 1)]
    [InlineData(50f, 0.39, 0)]
    [InlineData(200f, 0.41, 1)]
    [InlineData(200f, 0.39, 0)]
    public void TheDistance_IsMeasuredInPalmSizes(float size, double palmSizes, int expected)
    {
        double palmSize = HandPoses.Create(HandPose.Pinch, size: size).PalmSize;
        Hold(400, 800, size);

        int steps = Update(Pinch(400, size), Pinch(800 + (float)(palmSizes * palmSize), size));

        Assert.Equal(expected, steps);
    }

    // The palm size is the average of both hands. Hands of different sizes are common, because one is nearer.
    [Theory]
    [InlineData(0.3, 0)]
    [InlineData(0.45, 1)]
    public void ThePalmSize_IsTheAverageOfBothHands(double palmSizes, int expected)
    {
        double average = (HandPoses.Create(HandPose.Pinch, size: 100).PalmSize + HandPoses.Create(HandPose.Pinch, size: 200).PalmSize) / 2;
        for (int i = 0; i < 8; i++)
        {
            Update(Pinch(400, 100), Pinch(800, 200));
        }

        int steps = Update(Pinch(400, 100), Pinch(800 + (float)(palmSizes * average), 200));

        Assert.Equal(expected, steps);
    }

    // The zoom starts after 150 ms, with the distance at that time
    [Fact]
    public void MovementsBeforeTheStart_DoNotZoom()
    {
        Assert.Equal(0, Update(Pinch(400), Pinch(800)));
        _time.Advance(TimeSpan.FromMilliseconds(117));
        Assert.Equal(0, Update(Pinch(300), Pinch(900)));
        Assert.False(_detector.IsZooming);
        Assert.True(_detector.IsPinching);

        Assert.Equal(0, Update(Pinch(300), Pinch(900)));
        Assert.True(_detector.IsZooming);
        Assert.Equal(0, Update(Pinch(300), Pinch(900)));
    }

    // A jump of the hand tracking would otherwise zoom far too much
    [Fact]
    public void AJump_ZoomsAtMostTwoSteps_AndCountsFromThere()
    {
        Hold(400, 800);

        Assert.Equal(2, Update(Pinch(200), Pinch(1000)));
        Assert.Equal(0, Update(Pinch(200), Pinch(1000)));
        Assert.Equal(-2, Update(Pinch(375), Pinch(825)));
        Assert.Equal(0, Update(Pinch(375), Pinch(825)));
    }

    // The remainder of a step is kept, so slow movements also zoom
    [Fact]
    public void TheRemainderOfAStep_IsKept()
    {
        Hold(400, 800);

        Assert.Equal(1, Update(Pinch(400), Pinch(860)));
        Assert.Equal(1, Update(Pinch(400), Pinch(890)));
        Assert.Equal(-1, Update(Pinch(400), Pinch(820)));
    }

    [Fact]
    public void ReleasingAPinch_EndsTheZoom_AndANewZoomStartsWithoutAJump()
    {
        Hold(400, 800);
        Assert.Equal(2, Update(Pinch(300), Pinch(900)));

        Assert.Equal(0, Update(Pinch(400), HandPoses.Create(HandPose.Open, 800)));
        Assert.False(_detector.IsPinching);
        Assert.False(_detector.IsZooming);

        Hold(200, 1000);
        Assert.Equal(0, Update(Pinch(200), Pinch(1000)));
        Assert.Equal(0, _detector.TotalSteps);
    }

    [Theory]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.L)]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Fist)]
    public void OnlyTwoPinches_Zoom(HandPose pose)
    {
        Hold(400, 800);

        Assert.Equal(0, Update(Pinch(200), HandPoses.Create(pose, 1000)));
        Assert.Equal(0, Update(HandPoses.Create(pose, 200), Pinch(1000)));
        Assert.False(_detector.IsPinching);
    }

    // With a third hand, it is unclear which two belong together
    [Fact]
    public void OneOrThreeHands_DoNotZoom()
    {
        Hold(400, 800);

        Assert.Equal(0, Update(Pinch(200)));
        Assert.Equal(0, Update(Pinch(200), Pinch(1000), Pinch(640)));
        Assert.False(_detector.IsPinching);
    }

    [Fact]
    public void WhenSwitchedOff_NothingHappens()
    {
        _detector.Enabled = false;

        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(0, Update(Pinch(400 - 30 * i), Pinch(800 + 30 * i)));
        }

        Assert.False(_detector.IsPinching);
        Assert.False(_detector.IsZooming);
    }

    [Fact]
    public void Reset_StartsAgain()
    {
        Hold(400, 800);

        _detector.Reset();

        Assert.False(_detector.IsZooming);
        Assert.Equal(0, Update(Pinch(200), Pinch(1000)));
        Assert.False(_detector.IsZooming);
    }

    [Fact]
    public void ThePoints_AreThePinchesOfBothHands()
    {
        TrackedHand left = Pinch(400);
        TrackedHand right = Pinch(800);

        Update(left, right);

        Assert.Equal(PinchZoomDetector.GetPinchPoint(left), _detector.Points.First);
        Assert.Equal(PinchZoomDetector.GetPinchPoint(right), _detector.Points.Second);
    }

    private static TrackedHand Pinch(float x, float size = 100)
    {
        return HandPoses.Create(HandPose.Pinch, x, 360, size);
    }

    // Holds both pinches until the zoom has started
    private void Hold(float left, float right, float size = 100)
    {
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(0, Update(Pinch(left, size), Pinch(right, size)));
        }

        Assert.True(_detector.IsZooming);
    }

    private int Update(params TrackedHand[] hands)
    {
        _time.Advance(FrameTime);
        return _detector.Update(hands);
    }
}
