using System.Numerics;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Tracking;

/// <summary>
/// Unit tests for <see cref="TrackedHand"/>.
/// </summary>
public class TrackedHandTests
{
    // These hands face the camera or are seen from the side. By default, their palms are 100 pixels long.
    [Theory]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.EdgeOn)]
    public void ThePalmSize_IsSimilarForAllPoses(HandPose pose)
    {
        Assert.InRange(HandPoses.Create(pose).PalmSize, 97, 105);
        Assert.Equal(HandPoses.Create(pose).PalmSize * 2, HandPoses.Create(pose, size: 200).PalmSize, 2);
    }

    // A hand that is tilted towards the camera looks much shorter, but just as wide.
    [Fact]
    public void ATiltedHand_HasTheSameSize()
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open, 0, 0);
        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            hand.SmoothedLandmarks2D[i] *= new Vector2(1f, 0.5f);
        }

        Assert.True(hand.Distance(0, 9) < 55);
        Assert.InRange(hand.PalmSize, 98, 102);
    }

    [Fact]
    public void WithoutLandmarks_TheSizeIsZero()
    {
        Assert.Equal(0, new TrackedHand().PalmSize);
    }
}
