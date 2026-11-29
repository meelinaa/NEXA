using System;
using System.Linq;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using OpenCvSharp;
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
    [InlineData(HandPose.Pointing, "Pointing")]
    [InlineData(HandPose.Fist, "Fist")]
    [InlineData(HandPose.Open, "Hand Up")]
    [InlineData(HandPose.OpenSideways, "Hand Down")]
    [InlineData(HandPose.Peace, "Peace")]
    [InlineData(HandPose.ThumbsUp, "Thumbs Up")]
    [InlineData(HandPose.L, "L")]
    [InlineData(HandPose.FourFingers, "Hand Up")]
    public void Poses_AreRecognized(HandPose pose, string expected)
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
        string expected = HandPoses.Create(pose).Gesture;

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
        string expected = hand.Gesture;

        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            Point2f point = hand.SmoothedLandmarks2D[i];
            hand.SmoothedLandmarks2D[i] = new Point2f(1280 - point.X, point.Y);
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
        string expected = HandPoses.Create(pose).Gesture;

        for (int rotation = -180; rotation <= 180; rotation += 45)
        {
            Assert.Equal(expected, HandPoses.Create(pose, rotation: rotation).Gesture);
        }
    }

    [Fact]
    public void OpenHand_DependsOnItsDirection()
    {
        Assert.Equal("Hand Up", HandPoses.Create(HandPose.Open, rotation: 0).Gesture);
        Assert.Equal("Hand Down", HandPoses.Create(HandPose.Open, rotation: 180).Gesture);

        // There is only a small range between up and down
        string[] gestures = Enumerable.Range(0, 181).Select(r => HandPoses.Create(HandPose.Open, rotation: r).Gesture).Distinct().ToArray();
        Assert.Equal(["Hand Up", "Open Palm", "Hand Down"], gestures);
    }

    [Fact]
    public void ThumbsUp_IsOnlyRecognizedIfTheThumbPointsUp()
    {
        Assert.Equal("Fist", HandPoses.Create(HandPose.ThumbsUp, rotation: 180).Gesture);
    }

    [Fact]
    public void IndexAndPinky_AreRecognizedAsRock()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Fold(hand, Middle, Ring);

        Assert.Equal("Rock", HandGestureClassifier.Classify(hand));
    }

    [Fact]
    public void AGapBetweenTheMiddleAndRingFinger_IsRecognizedAsSpock()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Rotate(hand, Index, 12);
        Rotate(hand, Middle, -4);
        Rotate(hand, Ring, 6);
        Rotate(hand, Pinky, -6);

        Assert.Equal("Spock", HandGestureClassifier.Classify(hand));
    }

    // Like the OK sign: thumb and index finger touch, and the other fingers are extended.
    [Fact]
    public void TouchingFingertips_WithOtherFingersExtended_AreAPinch()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open, 0, 0);
        hand.SmoothedLandmarks2D[6] = new Point2f(-50, -30);
        hand.SmoothedLandmarks2D[7] = new Point2f(-68, -25);
        hand.SmoothedLandmarks2D[8] = new Point2f(-85, -8);

        Assert.Equal("Pinch", HandGestureClassifier.Classify(hand));
    }

    [Fact]
    public void TouchingFingertips_WithOtherFingersFolded_AreAClosedPinch()
    {
        TrackedHand hand = HandPoses.Create(HandPose.L);
        Point2f indexTip = hand.SmoothedLandmarks2D[8];
        hand.SmoothedLandmarks2D[4] = new Point2f(indexTip.X - 10, indexTip.Y + 12);

        Assert.Equal("Pinch Closed", HandGestureClassifier.Classify(hand));
    }

    [Fact]
    public void AnUnknownCombination_IsOnlyTracked()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open);
        Fold(hand, Middle, Pinky);

        Assert.Equal("Tracking", HandGestureClassifier.Classify(hand));
    }

    // This can happen if a detection fails.
    [Fact]
    public void AHandWithoutASize_IsNotClassified()
    {
        Assert.Equal("Hand", HandGestureClassifier.Classify(new TrackedHand()));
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
        Point2f knuckle = hand.SmoothedLandmarks2D[finger[0]];

        foreach (int joint in finger[1..])
        {
            double x = hand.SmoothedLandmarks2D[joint].X - knuckle.X;
            double y = hand.SmoothedLandmarks2D[joint].Y - knuckle.Y;
            hand.SmoothedLandmarks2D[joint] = new Point2f((float)(knuckle.X + x * cos - y * sin), (float)(knuckle.Y + x * sin + y * cos));
        }
    }
}
