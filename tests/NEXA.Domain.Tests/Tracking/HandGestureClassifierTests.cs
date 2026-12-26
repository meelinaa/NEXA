using System;
using System.Linq;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Tracking;

/// <summary>
/// Unit tests for <see cref="HandGestureClassifier"/>. Most hands come from real photos. For gestures without a
/// photo, single fingers of a real hand are changed.
/// </summary>
public class HandGestureClassifierTests
{
    private static readonly int[] Index = [5, 6, 7, 8];
    private static readonly int[] Middle = [9, 10, 11, 12];
    private static readonly int[] Ring = [13, 14, 15, 16];
    private static readonly int[] Pinky = [17, 18, 19, 20];

    [Theory]
    [InlineData(HandPose.Pointing, HandGesture.Pointing)]
    [InlineData(HandPose.Fist, HandGesture.Fist)]
    [InlineData(HandPose.Open, HandGesture.HandUp)]
    [InlineData(HandPose.OpenSideways, HandGesture.HandDown)]
    [InlineData(HandPose.Peace, HandGesture.Peace)]
    [InlineData(HandPose.ThumbsUp, HandGesture.ThumbsUp)]
    [InlineData(HandPose.L, HandGesture.L)]
    [InlineData(HandPose.FourFingers, HandGesture.HandUp)]
    [InlineData(HandPose.Claw, HandGesture.Other)]
    public void Poses_AreRecognized(HandPose pose, HandGesture expected)
    {
        Assert.Equal(expected, HandPoses.Create(pose).Gesture);
    }

    // The result must not depend on the distance from the camera.
    [Theory]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.ThumbsUp)]
    [InlineData(HandPose.L)]
    public void Size_DoesNotChangeTheGesture(HandPose pose)
    {
        HandGesture expected = HandPoses.Create(pose).Gesture;

        foreach (float size in new[] { 15f, 40f, 200f, 400f })
        {
            Assert.Equal(expected, HandPoses.Create(pose, size: size).Gesture);
        }
    }

    // A mirrored left hand looks like a right hand.
    [Theory]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.ThumbsUp)]
    [InlineData(HandPose.L)]
    public void LeftAndRightHands_GiveTheSameGesture(HandPose pose)
    {
        TrackedHand hand = HandPoses.Create(pose);
        HandGesture expected = hand.Gesture;

        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            Vector2 point = hand.SmoothedLandmarks2D[i];
            hand.SmoothedLandmarks2D[i] = new Vector2(1280 - point.X, point.Y);
        }

        Assert.Equal(expected, HandGestureClassifier.Classify(hand));
    }

    // These gestures only depend on the shape of the hand, not on its direction.
    [Theory]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.L)]
    public void Rotation_DoesNotChangeTheGesture(HandPose pose)
    {
        HandGesture expected = HandPoses.Create(pose).Gesture;

        for (int rotation = -180; rotation <= 180; rotation += 45)
        {
            Assert.Equal(expected, HandPoses.Create(pose, rotation: rotation).Gesture);
        }
    }

    [Fact]
    public void OpenHand_DependsOnItsDirection()
    {
        Assert.Equal(HandGesture.HandUp, HandPoses.Create(HandPose.Open, rotation: 0).Gesture);
        Assert.Equal(HandGesture.HandDown, HandPoses.Create(HandPose.Open, rotation: 180).Gesture);

        // There is only a small range between up and down
        HandGesture[] gestures = Enumerable.Range(0, 181).Select(r => HandPoses.Create(HandPose.Open, rotation: r).Gesture).Distinct().ToArray();
        Assert.Equal([HandGesture.HandUp, HandGesture.OpenPalm, HandGesture.HandDown], gestures);
    }

    [Fact]
    public void ThumbsUp_IsOnlyRecognizedIfTheThumbPointsUp()
    {
        Assert.Equal(HandGesture.Fist, HandPoses.Create(HandPose.ThumbsUp, rotation: 180).Gesture);
    }

    [Fact]
    public void IndexAndPinky_AreRecognizedAsRock()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Fold(hand, Middle, Ring);

        Assert.Equal(HandGesture.Rock, HandGestureClassifier.Classify(hand));
    }

    [Fact]
    public void AGapBetweenTheMiddleAndRingFinger_IsRecognizedAsSpock()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Rotate(hand, Index, 12);
        Rotate(hand, Middle, -4);
        Rotate(hand, Ring, 6);
        Rotate(hand, Pinky, -6);

        Assert.Equal(HandGesture.Spock, HandGestureClassifier.Classify(hand));
    }

    // Like the OK sign: thumb and index finger touch, and the other fingers are extended.
    [Fact]
    public void TouchingFingertips_WithOtherFingersExtended_AreAPinch()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open, 0, 0);
        hand.SmoothedLandmarks2D[6] = new Vector2(-50, -30);
        hand.SmoothedLandmarks2D[7] = new Vector2(-68, -25);
        hand.SmoothedLandmarks2D[8] = new Vector2(-85, -8);

        Assert.Equal(HandGesture.Pinch, HandGestureClassifier.Classify(hand));
    }

    [Fact]
    public void TouchingFingertips_WithOtherFingersFolded_AreAClosedPinch()
    {
        TrackedHand hand = HandPoses.Create(HandPose.L);
        Vector2 indexTip = hand.SmoothedLandmarks2D[8];
        hand.SmoothedLandmarks2D[4] = new Vector2(indexTip.X - 10, indexTip.Y + 12);

        Assert.Equal(HandGesture.PinchClosed, HandGestureClassifier.Classify(hand));
    }

    [Fact]
    public void AnUnknownCombination_IsOnlyTracked()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Fold(hand, Middle, Pinky);

        Assert.Equal(HandGesture.Other, HandGestureClassifier.Classify(hand));
    }

    // Three extended fingers used to count as an open hand.
    [Fact]
    public void ThreeExtendedFingers_AreNoOpenHand()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Fold(hand, Pinky);

        Assert.Equal(HandGesture.Other, HandGestureClassifier.Classify(hand));
    }

    // Relaxed hands often look like this. If they counted as a pinch, they would move the pointer.
    [Fact]
    public void TouchingFingertips_WithoutAnExtendedFinger_AreNoPinch()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Claw);
        hand.SmoothedLandmarks2D[4] = hand.SmoothedLandmarks2D[8];

        Assert.Equal(HandGesture.Other, HandGestureClassifier.Classify(hand));
    }

    // This can happen if a detection fails.
    [Fact]
    public void AHandWithoutASize_IsNotClassified()
    {
        Assert.Equal(HandGesture.Unknown, HandGestureClassifier.Classify(new TrackedHand()));
    }

    /// <summary>
    /// Folds fingers of an open hand. The folded fingers come from the L pose, which is based on the same hand.
    /// </summary>
    private static void Fold(TrackedHand hand, params int[][] fingers)
    {
        TrackedHand folded = HandPoses.Create(HandPose.L);
        foreach (int joint in fingers.SelectMany(finger => finger))
        {
            hand.SmoothedLandmarks2D[joint] = folded.SmoothedLandmarks2D[joint];
        }
    }

    /// <summary>
    /// Rotates a finger around its knuckle.
    /// </summary>
    private static void Rotate(TrackedHand hand, int[] finger, double degrees)
    {
        (double sin, double cos) = Math.SinCos(degrees * Math.PI / 180);
        Vector2 knuckle = hand.SmoothedLandmarks2D[finger[0]];

        foreach (int joint in finger[1..])
        {
            double x = hand.SmoothedLandmarks2D[joint].X - knuckle.X;
            double y = hand.SmoothedLandmarks2D[joint].Y - knuckle.Y;
            hand.SmoothedLandmarks2D[joint] = new Vector2((float)(knuckle.X + x * cos - y * sin), (float)(knuckle.Y + x * sin + y * cos));
        }
    }
}
