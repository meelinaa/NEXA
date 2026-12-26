using System.Numerics;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Tracking;

/// <summary>
/// Unit tests for <see cref="HandShape"/>. Every limit is tested just above and just below.
/// </summary>
public class HandShapeTests
{
    private const FingerState Half = FingerState.HalfFolded;
    private const FingerState Extended = FingerState.Extended;
    private const FingerState Folded = FingerState.Folded;

    [Theory]
    [InlineData(HandShape.ExtendedLimit + 0.001, Extended)]
    [InlineData(HandShape.ExtendedLimit - 0.001, Half)]
    [InlineData(HandShape.FoldedLimit + 0.001, Half)]
    [InlineData(HandShape.FoldedLimit - 0.001, Folded)]
    public void EveryFinger_UsesTheSameLimits(double ratio, FingerState expected)
    {
        FingerState[] index = GetStates(middleJoint: 6, tip: 8, ratio);
        FingerState[] middle = GetStates(middleJoint: 10, tip: 12, ratio);
        FingerState[] ring = GetStates(middleJoint: 14, tip: 16, ratio);
        FingerState[] pinky = GetStates(middleJoint: 18, tip: 20, ratio);

        // Only the changed finger has the expected state
        Assert.Equal([expected, Half, Half, Half], index);
        Assert.Equal([Half, expected, Half, Half], middle);
        Assert.Equal([Half, Half, expected, Half], ring);
        Assert.Equal([Half, Half, Half, expected], pinky);
    }

    [Theory]
    [InlineData(HandShape.SpreadThumbLimit + 0.001, HandShape.SpreadThumbLimit + 0.001, Extended)]
    [InlineData(HandShape.SpreadThumbLimit - 0.001, 2.0, Half)]
    [InlineData(2.0, HandShape.SpreadThumbLimit - 0.001, Half)]
    [InlineData(HandShape.FoldedThumbLimit + 0.001, 2.0, Half)]
    [InlineData(HandShape.FoldedThumbLimit - 0.001, 2.0, Folded)]
    public void TheThumb_IsComparedWithItsBaseAndWithThePalm(double toBase, double toPalm, FingerState expected)
    {
        TrackedHand hand = new();
        hand.SmoothedLandmarks2D[17] = new Vector2(0, 0);
        hand.SmoothedLandmarks2D[2] = new Vector2(0, 1000);
        hand.SmoothedLandmarks2D[4] = new Vector2(0, (float)(1000 * toBase));
        hand.SmoothedLandmarks2D[9] = new Vector2((float)(1000 * toBase / toPalm), 0);

        Assert.Equal(expected, HandShape.Of(hand).Thumb);
    }

    [Theory]
    [InlineData(HandPose.Open, Extended, Extended, Extended, Extended, Extended)]
    [InlineData(HandPose.OpenSideways, Half, Extended, Extended, Extended, Extended)]
    [InlineData(HandPose.FourFingers, Folded, Extended, Extended, Extended, Extended)]
    [InlineData(HandPose.Pointing, Half, Extended, Folded, Folded, Folded)]
    [InlineData(HandPose.L, Extended, Extended, Folded, Folded, Folded)]
    [InlineData(HandPose.Peace, Folded, Extended, Extended, Folded, Folded)]
    [InlineData(HandPose.Fist, Folded, Folded, Folded, Folded, Folded)]
    [InlineData(HandPose.Claw, Extended, Half, Half, Half, Half)]
    [InlineData(HandPose.ThumbsUp, Extended, Folded, Folded, Folded, Folded)]
    public void Poses_HaveTheExpectedShape(
        HandPose pose, FingerState thumb, FingerState index, FingerState middle, FingerState ring, FingerState pinky)
    {
        HandShape expected = new(thumb, index, middle, ring, pinky);

        Assert.Equal(expected, HandShape.Of(HandPoses.Create(pose)));
    }

    [Theory]
    [InlineData(Extended, Extended, Extended, Extended, true, false, true)]
    [InlineData(Extended, Extended, Extended, Half, false, false, true)]
    [InlineData(Half, Extended, Extended, Extended, false, false, true)]
    [InlineData(Folded, Folded, Folded, Folded, false, true, false)]
    [InlineData(Folded, Folded, Folded, Half, false, false, false)]
    [InlineData(Half, Folded, Folded, Folded, false, false, false)]
    [InlineData(Folded, Folded, Folded, Extended, false, false, true)]
    public void TheWholeHand_DependsOnAllFingersExceptTheThumb(
        FingerState index, FingerState middle, FingerState ring, FingerState pinky, bool isOpen, bool isFist, bool hasExtendedFinger)
    {
        foreach (FingerState thumb in new[] { Half, Extended, Folded })
        {
            HandShape shape = new(thumb, index, middle, ring, pinky);

            Assert.Equal((isOpen, isFist, hasExtendedFinger), (shape.IsOpen, shape.IsFist, shape.HasExtendedFinger));
        }
    }

    // This can happen if a detection fails. Such a hand must not trigger anything.
    [Fact]
    public void AHandWithoutASize_HasNoShape()
    {
        Assert.Equal(default, HandShape.Of(new TrackedHand()));
    }

    /// <summary>
    /// Creates a hand in which only one finger has a length, and returns the states of all fingers except the thumb.
    /// </summary>
    private static FingerState[] GetStates(int middleJoint, int tip, double ratio)
    {
        TrackedHand hand = new();
        hand.SmoothedLandmarks2D[middleJoint] = new Vector2(600, -800);
        hand.SmoothedLandmarks2D[tip] = new Vector2((float)(600 * ratio), (float)(-800 * ratio));

        HandShape shape = HandShape.Of(hand);
        return [shape.Index, shape.Middle, shape.Ring, shape.Pinky];
    }
}
