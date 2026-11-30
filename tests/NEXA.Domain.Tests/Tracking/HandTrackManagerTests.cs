using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Tracking;

/// <summary>
/// Unit tests for <see cref="HandTrackManager"/>, which follows hands from frame to frame.
/// </summary>
public class HandTrackManagerTests
{
    private const float Left = 0.1f;
    private const float Right = 0.9f;

    private static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1.0 / 30.0);

    private readonly FakeTimeProvider _time = new();
    private readonly HandTrackManager _tracks;
    private readonly List<TrackedHand> _hands = [];

    public HandTrackManagerTests()
    {
        _tracks = new HandTrackManager(time: _time);
    }

    // With shared filters, the positions of two hands were mixed by more than 40 pixels.
    [Fact]
    public void TwoStillHands_KeepTheirExactPositions()
    {
        HandLandmarkResult left = CreateDetection(300, Left);
        HandLandmarkResult right = CreateDetection(900, Right);

        for (int i = 0; i < 60; i++)
        {
            Update(left, right);
        }

        Assert.Equal(2, _hands.Count);
        AssertSameLandmarks(left, _hands.Single(hand => hand.Handedness == "Left"));
        AssertSameLandmarks(right, _hands.Single(hand => hand.Handedness == "Right"));
    }

    // The order of the detections changes randomly, because their scores are almost the same.
    [Fact]
    public void ChangingDetectionOrder_KeepsTheNumbersAndThePrimaryHand()
    {
        HandLandmarkResult left = CreateDetection(300, Left);
        HandLandmarkResult right = CreateDetection(900, Right);
        Update(left, right);
        (int Id, string Side)[] expected = _hands.Select(hand => (hand.Id, hand.Handedness)).ToArray();

        for (int i = 0; i < 120; i++)
        {
            left.Confidence = i % 2 == 0 ? 0.91f : 0.93f;
            right.Confidence = i % 3 == 0 ? 0.90f : 0.94f;
            Update(i % 2 == 0 ? [left, right] : [right, left]);

            Assert.Equal(expected, _hands.Select(hand => (hand.Id, hand.Handedness)));
            Assert.Equal([true, false], _hands.Select(hand => hand.IsPrimary));
        }
    }

    [Fact]
    public void MovingHands_KeepTheirNumbers()
    {
        Update(CreateDetection(300, Left), CreateDetection(900, Right));
        Dictionary<string, int> ids = _hands.ToDictionary(hand => hand.Handedness, hand => hand.Id);

        for (int i = 1; i <= 10; i++)
        {
            Update(CreateDetection(900 - 60 * i, Right), CreateDetection(300 - 20 * i, Left));

            Assert.Equal(ids["Left"], _hands.Single(hand => hand.Handedness == "Left").Id);
            Assert.Equal(ids["Right"], _hands.Single(hand => hand.Handedness == "Right").Id);
        }
    }

    [Fact]
    public void WhenThePrimaryHandIsMissingForAMoment_NoOtherHandTakesOver()
    {
        Update(CreateDetection(300, Left, 0.99f));
        Update(CreateDetection(300, Left), CreateDetection(900, Right));
        int primaryId = _hands.Single(hand => hand.IsPrimary).Id;

        for (int i = 0; i < 5; i++)
        {
            Update(CreateDetection(900, Right));
            Assert.False(Assert.Single(_hands).IsPrimary);
        }

        Update(CreateDetection(900, Right), CreateDetection(310, Left));
        Assert.Equal(primaryId, _hands[0].Id);
        Assert.True(_hands[0].IsPrimary);
    }

    [Fact]
    public void WhenThePrimaryHandIsGone_TheOtherHandTakesOver()
    {
        Update(CreateDetection(300, Left, 0.99f), CreateDetection(900, Right));

        for (TimeSpan missing = TimeSpan.Zero; missing <= HandTrackManager.MaxMissingTime; missing += FrameTime)
        {
            Update(CreateDetection(900, Right));
        }

        TrackedHand hand = Assert.Single(_hands);
        Assert.Equal("Right", hand.Handedness);
        Assert.True(hand.IsPrimary);
    }

    // While a hand is missing, the recognition searches for it in every frame.
    [Fact]
    public void AMissingHand_IsReportedUntilItIsForgotten()
    {
        Assert.False(_tracks.HasMissingHands);
        Update(CreateDetection(300, Left), CreateDetection(900, Right));
        Assert.False(_tracks.HasMissingHands);

        TimeSpan missing = TimeSpan.Zero;
        do
        {
            Update(CreateDetection(900, Right));
            missing += FrameTime;
            Assert.True(_tracks.HasMissingHands);
        }
        while (missing + FrameTime <= HandTrackManager.MaxMissingTime);

        Update(CreateDetection(900, Right));
        Assert.False(_tracks.HasMissingHands);

        Update();
        Assert.True(_tracks.HasMissingHands);
        Update(CreateDetection(900, Right));
        Assert.False(_tracks.HasMissingHands);
    }

    // Distances measured for real duplicates: up to 1.06 times the palm size.
    [Theory]
    [InlineData(10)]
    [InlineData(106)]
    public void AHandDetectedTwice_CountsOnce(float distance)
    {
        Update(CreateDetection(600, Right, 0.8f), CreateDetection(600 + distance, Right, 0.95f));

        Assert.Equal(0.95f, Assert.Single(_hands).Confidence);
    }

    // Smallest distance measured between two real hands: 1.66 times the palm size.
    [Fact]
    public void TwoHandsOfTheSameSideNextToEachOther_BothCount()
    {
        Update(CreateDetection(500, Right), CreateDetection(666, Right));

        Assert.Equal(2, _hands.Count);
    }

    // The model sometimes mixes up left and right, especially for small or blurry hands. A single hand counted as two
    // then, which could even look like a clap.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(74, 1)]
    [InlineData(76, 2)]
    public void AHandDetectedWithBothSides_CountsOnce(float distance, int expected)
    {
        Update(CreateDetection(600, Right));

        for (int i = 0; i < 5; i++)
        {
            Update(CreateDetection(600, Right, 0.95f), CreateDetection(600 + distance, Left));
            Assert.Equal(expected, _hands.Count);
            Assert.Equal("Right", _hands[0].Handedness);
        }
    }

    // When clapping, the left and the right hand are very close together. Before, both were visible nearby.
    [Theory]
    [InlineData(199, 2)]
    [InlineData(201, 1)]
    public void KnownHandsThatMoveTogether_BothCount(float distance, int expected)
    {
        Update(CreateDetection(600 - distance, Left), CreateDetection(600 + distance, Right));

        for (int i = 0; i < 5; i++)
        {
            Update(CreateDetection(590, Left), CreateDetection(610, Right));
            Assert.Equal(expected, _hands.Count);
        }
    }

    // While two hands touch, one can be hidden behind the other for a moment.
    [Fact]
    public void AHandThatIsHiddenWhileBothTouch_CountsAgain()
    {
        Update(CreateDetection(500, Left), CreateDetection(700, Right));
        int[] ids = [.. _hands.Select(hand => hand.Id)];

        Update(CreateDetection(600, Left));
        Update(CreateDetection(600, Left), CreateDetection(610, Right));

        Assert.Equal(ids, _hands.Select(hand => hand.Id));
    }

    [Fact]
    public void AReturningHandAfterALongTime_IsNewAndStartsWithoutDelay()
    {
        Update(CreateDetection(300, Left));
        int firstId = Assert.Single(_hands).Id;

        _time.Advance(TimeSpan.FromSeconds(1));
        HandLandmarkResult returned = CreateDetection(700, Left);
        Update(returned);

        TrackedHand hand = Assert.Single(_hands);
        Assert.NotEqual(firstId, hand.Id);
        Assert.True(hand.IsPrimary);
        AssertSameLandmarks(returned, hand);
    }

    [Fact]
    public void TooManyHands_AreLimited()
    {
        HandLandmarkResult[] detections = Enumerable.Range(0, 6).Select(i => CreateDetection(i * 200, Right)).ToArray();

        Update(detections);

        Assert.Equal(HandTrackManager.MaxHands, _hands.Count);
        Assert.Single(_hands, hand => hand.IsPrimary);
    }

    [Fact]
    public void FramesWithTheSameTimestamp_AreHandledSeparately()
    {
        _tracks.Update([CreateDetection(300, Left)], _hands);
        _tracks.Update([], _hands);

        Assert.Empty(_hands);
    }

    [Fact]
    public void WithoutSmoothing_TheOriginalPositionsAreUsed()
    {
        _tracks.SmoothingEnabled = false;
        Update(CreateDetection(300, Left));

        HandLandmarkResult moved = CreateDetection(400, Left);
        Update(moved);

        AssertSameLandmarks(moved, Assert.Single(_hands));
    }

    [Fact]
    public void WithSmoothing_FastMovementsAreFollowedGradually()
    {
        Update(CreateDetection(300, Left));
        Update(CreateDetection(400, Left));

        float x = Assert.Single(_hands).PalmCenter.X;
        Assert.InRange(x, 301f, 399f);
    }

    private void Update(params HandLandmarkResult[] detections)
    {
        _time.Advance(FrameTime);
        _tracks.Update(detections, _hands);
    }

    /// <summary>
    /// Creates a detection with a palm size of 100 pixels.
    /// </summary>
    private static HandLandmarkResult CreateDetection(float x, float handedness, float confidence = 0.9f)
    {
        Vector2[] landmarks = HandPoses.Create(HandPose.Open, x).SmoothedLandmarks2D;
        return new HandLandmarkResult
        {
            Confidence = confidence,
            HandednessScore = handedness,
            Landmarks2D = landmarks,
            Landmarks = Array.ConvertAll(landmarks, point => new Vector3(point.X, point.Y, 0f))
        };
    }

    private static void AssertSameLandmarks(HandLandmarkResult expected, TrackedHand actual)
    {
        for (int i = 0; i < expected.Landmarks2D.Length; i++)
        {
            double distance = Vector2.Distance(expected.Landmarks2D[i], actual.SmoothedLandmarks2D[i]);
            Assert.True(distance < 0.01, $"Landmark {i} is {distance:F2} pixels away from its real position.");
        }
    }
}
