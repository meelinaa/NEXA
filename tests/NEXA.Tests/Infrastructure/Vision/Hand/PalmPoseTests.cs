using System;
using System.Linq;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Hand;

/// <summary>
/// Unit tests for <see cref="PalmPose"/> and for calculating a palm from landmarks.
/// </summary>
public class PalmPoseTests
{
    [Fact]
    public void APalmFromLandmarks_HasTheSamePose()
    {
        HandLandmarkResult hand = FakeHandModels.CreateHand(500, 300, 80, rotation: 30);

        PalmDetectionResult palm = PalmDetectionResult.FromLandmarks(hand);

        Assert.Equal(PalmPose.Of(hand), PalmPose.Of(palm));
        Assert.Equal(80, PalmPose.Of(palm).Size, 1);
        Assert.True(palm.IsFromLandmarks);
        Assert.False(new PalmDetectionResult().IsFromLandmarks);
    }

    // The palm model finds these points in this order.
    [Fact]
    public void APalmFromLandmarks_HasTheSameKeypointsAsThePalmModel()
    {
        HandLandmarkResult hand = FakeHandModels.CreateHand(500);

        PalmDetectionResult palm = PalmDetectionResult.FromLandmarks(hand);

        Assert.Equal(
            new[] { 0, 5, 9, 13, 17, 1, 2 }.Select(index => hand.Landmarks2D[index]),
            palm.Keypoints.Select(point => new Vector2(point.X, point.Y)));
    }

    [Fact]
    public void TheBox_EnclosesAllKeypoints()
    {
        PalmDetectionResult palm = PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(500, rotation: 45));

        Assert.Equal(palm.Keypoints.Min(point => point.X), palm.Box.Left, 2);
        Assert.Equal(palm.Keypoints.Max(point => point.X), palm.Box.Right, 2);
        Assert.Equal(palm.Keypoints.Min(point => point.Y), palm.Box.Top, 2);
        Assert.Equal(palm.Keypoints.Max(point => point.Y), palm.Box.Bottom, 2);
    }

    [Fact]
    public void ForAPalmWithoutSize_TheBoxIsNotEmpty()
    {
        PalmDetectionResult palm = PalmDetectionResult.FromLandmarks(new HandLandmarkResult());

        Assert.Equal(new Rect2f(0, 0, 1, 1), palm.Box);
    }

    [Theory]
    [InlineData(9, 100, 0, true)]
    [InlineData(11, 100, 0, false)]
    [InlineData(0, 109, 0, true)]
    [InlineData(0, 111, 0, false)]
    [InlineData(0, 91, 0, true)]
    [InlineData(0, 89, 0, false)]
    [InlineData(0, 100, 5.7, true)]
    [InlineData(0, 100, 5.8, false)]
    [InlineData(0, 100, -5.8, false)]
    public void Similarity_DependsOnPositionSizeAndRotation(float distance, float size, double degrees, bool isSimilar)
    {
        PalmPose pose = new(new Vector2(500, 300), 100, 1);
        PalmPose other = new(pose.Center + new Vector2(0, distance), size, 1 + degrees * Math.PI / 180);

        Assert.Equal(isSimilar, pose.IsSimilarTo(other, 0.1));
    }

    // Both hands point to the left, but their angles are 179 and -179 degrees.
    [Fact]
    public void AHandThatPointsLeft_IsSimilarToItself()
    {
        PalmPose pose = new(Vector2.Zero, 100, 179 * Math.PI / 180);
        PalmPose other = new(Vector2.Zero, 100, -179 * Math.PI / 180);

        Assert.True(pose.IsSimilarTo(other, 0.04));
        Assert.False(pose.IsSimilarTo(other, 0.03));
    }
}
