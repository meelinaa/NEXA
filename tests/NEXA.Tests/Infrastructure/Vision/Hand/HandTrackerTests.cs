using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Configuration;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Hand;

/// <summary>
/// Tests when <see cref="HandTracker"/> searches for hands and which parts of the image it examines.
/// </summary>
public sealed class HandTrackerTests : IDisposable
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(20);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeHandModels _models = new();
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
    private readonly HandTracker _tracker;
    private List<TrackedHand> _hands = [];

    public HandTrackerTests()
    {
        _tracker = new HandTracker(_models, _models, new FilterOptions(), _time) { SmoothingEnabled = false };
    }

    public void Dispose()
    {
        _tracker.Dispose();
        _frame.Dispose();
    }

    // Before, every frame was searched. This takes longer than examining one hand.
    [Fact]
    public void KnownHands_AreOnlySearchedEvery100Milliseconds()
    {
        _models.Hands.Add(FakeHandModels.CreateHand(400));
        _models.Hands.Add(FakeHandModels.CreateHand(900, isLeft: true));

        List<int> searches = [];
        for (int i = 0; i <= 10; i++)
        {
            ProcessFrame();
            searches.Add(_models.SearchCount);

            Assert.Equal(2, _hands.Count);
            Assert.Equal(2, _models.Examined.Count); // The search does not examine known hands again
        }

        Assert.Equal([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1], searches);
    }

    [Fact]
    public void WhileNoHandIsKnown_EveryFrameIsSearched()
    {
        for (int i = 0; i < 10; i++)
        {
            ProcessFrame();

            Assert.Equal(1, _models.SearchCount);
            Assert.Empty(_hands);
        }
    }

    // Otherwise, small differences change the examined part of the image, and this changes the landmarks again.
    // In a photo, the landmarks of a still hand moved by up to 3.7 pixels in every frame.
    [Fact]
    public void AStillHand_IsAlwaysExaminedInTheSamePartOfTheImage()
    {
        MoveHandTo(FakeHandModels.CreateHand(600));
        MoveHandTo(FakeHandModels.CreateHand(600));
        PalmDetectionResult first = Assert.Single(_models.Examined);

        for (int i = 0; i < 10; i++)
        {
            MoveHandTo(FakeHandModels.CreateHand(600 + i % 2 * 4, rotation: i % 3, size: 100 + i % 4));

            Assert.Same(first, Assert.Single(_models.Examined));
        }
    }

    // A search can find a less suitable part of the image. In a test image, a still pointing hand was recognized as a
    // fist for as long as this part was used.
    [Fact]
    public void ThePartOfTheImageFromASearch_IsOnlyUsedOnce()
    {
        PalmDetectionResult searchResult = FakeHandModels.CreatePalm(FakeHandModels.CreateHand(603));
        _models.Hands.Add(FakeHandModels.CreateHand(600));
        _models.SearchResults = [searchResult];

        ProcessFrame();
        Assert.Same(searchResult, Assert.Single(_models.Examined));
        Vector2 first = PalmPose.Of(Assert.Single(_hands).RawResult).Center;

        ProcessFrame();
        Assert.Equal(first, PalmPose.Of(Assert.Single(_models.Examined)).Center);
    }

    // Otherwise, NEXA would search again and use the same less suitable part of the image in every frame.
    [Fact]
    public void BetterLandmarksAfterASearch_AreNotAMovement()
    {
        _models.SearchError = 20;
        MoveHandTo(FakeHandModels.CreateHand(600));
        Assert.Equal(620, Assert.Single(_hands).SmoothedLandmarks2D[9].X, 1);

        // The landmarks change by 18 pixels. With a palm size of 100 pixels, that would be a fast movement.
        MoveHandTo(FakeHandModels.CreateHand(600));
        Assert.Equal(1, _models.SearchCount);
        Assert.Single(_models.Examined);
        Assert.Equal(602, Assert.Single(_hands).SmoothedLandmarks2D[9].X, 1);

        MoveHandTo(FakeHandModels.CreateHand(600));
        Assert.Equal(0, _models.SearchCount);
        Assert.Equal(600, Assert.Single(_hands).SmoothedLandmarks2D[9].X, 0.5);
    }

    // The changes are 35, 17.5, 8.75, 4.375 pixels and so on. Each step must build on the previous one.
    [Fact]
    public void LandmarksThatGetBetterInSeveralSteps_AreNotAMovement()
    {
        _models.SearchError = 70;
        _models.ErrorShare = 0.5f;
        MoveHandTo(FakeHandModels.CreateHand(600));
        List<double> errors = [];

        for (int i = 0; i < 5; i++)
        {
            MoveHandTo(FakeHandModels.CreateHand(600));
            errors.Add(Assert.Single(_hands).SmoothedLandmarks2D[9].X - 600);
        }

        Assert.Equal([35, 17.5, 8.75, 4.375, 4.375], errors.Select(error => Math.Round(error, 3)));
    }

    [Fact]
    public void AMovementAfterASearch_IsSearchedAgain()
    {
        _models.SearchError = 20;
        MoveHandTo(FakeHandModels.CreateHand(600));

        MoveHandTo(FakeHandModels.CreateHand(580));

        Assert.Equal(1, _models.SearchCount);
        Assert.Equal(2, _models.Examined.Count);
        Assert.Equal(600, Assert.Single(_hands).SmoothedLandmarks2D[9].X, 1); // Based on the search
    }

    [Fact]
    public void AMovingHand_IsExaminedAtItsLastPosition()
    {
        MoveHandTo(FakeHandModels.CreateHand(600));

        for (int i = 1; i <= 4; i++)
        {
            Vector2 last = PalmPose.Of(Assert.Single(_hands).RawResult).Center;
            MoveHandTo(FakeHandModels.CreateHand(600 + i * 12));

            Assert.Equal(last, PalmPose.Of(Assert.Single(_models.Examined)).Center);
            Assert.Equal(0, _models.SearchCount);
        }
    }

    // If the examined part of the image no longer fits, the landmarks are less accurate.
    [Theory]
    [InlineData(13, 0, 100, false)]
    [InlineData(17, 0, 100, true)]
    [InlineData(0, 8, 100, false)]
    [InlineData(0, 9, 100, true)]
    [InlineData(0, 0, 114, false)]
    [InlineData(0, 0, 116, true)]
    [InlineData(0, 0, 86, false)]
    [InlineData(0, 0, 84, true)]
    public void AFastHand_IsSearchedAgainInTheSameFrame(float move, double rotation, float size, bool isSearched)
    {
        HandLandmarkResult hand = FakeHandModels.CreateHand(600 + move, 360, size, rotation);
        MoveHandTo(FakeHandModels.CreateHand(600));

        MoveHandTo(hand);

        Assert.Equal(isSearched ? 1 : 0, _models.SearchCount);
        Assert.Equal(isSearched ? 2 : 1, _models.Examined.Count);
        bool isExact = Vector2.Distance(hand.Landmarks2D[9], Assert.Single(_hands).SmoothedLandmarks2D[9]) < 0.01f;
        Assert.True(isExact || !isSearched);
    }

    // Examining its old position as well would only take more time.
    [Fact]
    public void WhileAHandIsFast_ItIsSearchedInEveryFrameAndOnlyExaminedOnce()
    {
        MoveHandTo(FakeHandModels.CreateHand(300));
        MoveHandTo(FakeHandModels.CreateHand(350));

        for (int i = 1; i <= 5; i++)
        {
            MoveHandTo(FakeHandModels.CreateHand(350 + i * 120));

            Assert.Equal(1, _models.SearchCount);
            Assert.Single(_models.Examined);
            Assert.Equal(350 + i * 120, Assert.Single(_hands).SmoothedLandmarks2D[9].X, 2);
        }

        MoveHandTo(FakeHandModels.CreateHand(950)); // The hand stops
        MoveHandTo(FakeHandModels.CreateHand(950));
        Assert.Equal(0, _models.SearchCount);
        Assert.Single(_models.Examined);
    }

    // For example, the search often misses a fist or a hand at the edge of the image.
    [Fact]
    public void AFastHand_IsKeptEvenIfTheSearchDoesNotFindIt()
    {
        MoveHandTo(FakeHandModels.CreateHand(600));
        int id = Assert.Single(_hands).Id;
        _models.IsSearchBlind = true;

        for (int i = 1; i <= 5; i++)
        {
            MoveHandTo(FakeHandModels.CreateHand(600 + i * 40));

            Assert.Equal(1, _models.SearchCount);
            Assert.Equal(id, Assert.Single(_hands).Id);
        }
    }

    [Theory]
    [InlineData(145, 1)]
    [InlineData(155, 2)]
    public void AFastHand_IsOnlyExpectedNearItsLastPosition(float distance, int expectedPalms)
    {
        MoveHandTo(FakeHandModels.CreateHand(300));
        MoveHandTo(FakeHandModels.CreateHand(350));

        MoveHandTo(FakeHandModels.CreateHand(350 + distance));

        Assert.Equal(expectedPalms, _models.Examined.Count);
        Assert.Equal(350 + distance, Assert.Single(_hands).SmoothedLandmarks2D[9].X, 2);
    }

    // The fast hand must not take the palm of the other hand.
    [Fact]
    public void AFastHandNextToACalmHand_KeepsItsOwnPosition()
    {
        _models.Hands.Add(FakeHandModels.CreateHand(600));
        _models.Hands.Add(FakeHandModels.CreateHand(900, isLeft: true));
        ProcessFrame();

        for (int i = 1; i <= 5; i++)
        {
            _models.Hands[1] = FakeHandModels.CreateHand(900 - i * 50, isLeft: true);
            ProcessFrame();

            Assert.Equal([600, 900 - i * 50], _hands.Select(hand => (int)Math.Round(hand.SmoothedLandmarks2D[9].X)).Order());
        }
    }

    [Fact]
    public void AVeryFastHand_IsFoundInTheSameFrameAndKeepsItsNumber()
    {
        MoveHandTo(FakeHandModels.CreateHand(300));
        int id = Assert.Single(_hands).Id;

        MoveHandTo(FakeHandModels.CreateHand(600));

        TrackedHand hand = Assert.Single(_hands);
        Assert.Equal(id, hand.Id);
        Assert.Equal(600, hand.SmoothedLandmarks2D[9].X, 2);
    }

    // After 300 ms, the missing hand is forgotten.
    [Fact]
    public void WhileAHandIsMissing_EveryFrameIsSearched()
    {
        _models.Hands.Add(FakeHandModels.CreateHand(400));
        _models.Hands.Add(FakeHandModels.CreateHand(900, isLeft: true));
        ProcessFrame();

        _models.Hands.RemoveAt(1);
        int searches = 0;
        for (TimeSpan missing = FrameTime; missing <= HandTrackManager.MaxMissingTime; missing += FrameTime)
        {
            ProcessFrame();
            searches += _models.SearchCount;
            Assert.Equal(1, _models.SearchCount);
        }

        Assert.Equal(15, searches);

        ProcessFrames(10);
        Assert.InRange(_models.SearchCount, 2, 3);
    }

    [Fact]
    public void AMissingHandThatComesBack_KeepsItsNumber()
    {
        MoveHandTo(FakeHandModels.CreateHand(600));
        int id = Assert.Single(_hands).Id;

        _models.Hands.Clear();
        ProcessFrame();
        Assert.Empty(_hands);

        MoveHandTo(FakeHandModels.CreateHand(650));
        Assert.Equal(id, Assert.Single(_hands).Id);
    }

    [Fact]
    public void ASecondHand_IsFoundWithin100Milliseconds()
    {
        _models.Hands.Add(FakeHandModels.CreateHand(400));
        ProcessFrame();
        ProcessFrame();

        _models.Hands.Add(FakeHandModels.CreateHand(900, isLeft: true));
        int frames = 0;
        while (_hands.Count < 2 && frames < 10)
        {
            frames++;
            ProcessFrame();
        }

        Assert.InRange(frames * FrameTime, TimeSpan.Zero, HandTracker.SearchInterval);
        Assert.Equal(2, _models.Examined.Count);
    }

    // After a fast movement, the old part of the image can show the other hand. In a video, the right hand counted
    // twice in one frame, once as the left hand. The real left hand then got a new number.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHandThatMovesAwayFromTheOtherOne_DoesNotJumpToIt(bool isSearchBlind)
    {
        _models.Hands.Add(FakeHandModels.CreateHand(600, isLeft: true));
        _models.Hands.Add(FakeHandModels.CreateHand(660));
        ProcessFrame();
        Dictionary<string, int> ids = _hands.ToDictionary(hand => hand.Handedness, hand => hand.Id);

        _models.Hands[0] = FakeHandModels.CreateHand(500, isLeft: true);
        _models.IsSearchBlind = isSearchBlind;
        ProcessFrame();

        Assert.Equal(
            isSearchBlind ? [("Right", ids["Right"], 660)] : [("Left", ids["Left"], 500), ("Right", ids["Right"], 660)],
            _hands.Select(hand => (hand.Handedness, hand.Id, (int)Math.Round(hand.SmoothedLandmarks2D[9].X))).Order());
        Assert.Equal(isSearchBlind ? 2 : 3, _models.Examined.Count);
    }

    // In another video, the landmarks stayed on an elbow for two frames, while the hand moved on next to it.
    [Theory]
    [InlineData(630, 0.9f)] // Something else looks like the hand, but it has moved too far
    [InlineData(605, 0.79f)] // It is at the same place, but uncertain
    public void ASimilarObjectAtTheOldPosition_DoesNotCountIfTheSearchFindsTheHand(float x, float confidence)
    {
        MoveHandTo(FakeHandModels.CreateHand(600));
        int id = Assert.Single(_hands).Id;

        _models.Hands.Clear();
        _models.Hands.Add(FakeHandModels.CreateHand(720));
        _models.SimilarObject = FakeHandModels.CreateHand(x, confidence: confidence);
        ProcessFrame();

        TrackedHand hand = Assert.Single(_hands);
        Assert.Equal(id, hand.Id);
        Assert.Equal(720, hand.SmoothedLandmarks2D[9].X, 2);
    }

    // For example, a hand at the edge of the image. Otherwise, it would disappear whenever the search misses it.
    [Theory]
    [InlineData(0.79f, 1)]
    [InlineData(0.81f, 0)]
    public void AnUncertainHand_IsSearchedButKept(float confidence, int expectedSearches)
    {
        MoveHandTo(FakeHandModels.CreateHand(600));
        int id = Assert.Single(_hands).Id;
        _models.IsSearchBlind = true;

        for (int i = 0; i < 4; i++)
        {
            MoveHandTo(FakeHandModels.CreateHand(600, confidence: confidence));

            Assert.Equal(expectedSearches, _models.SearchCount);
            Assert.Single(_models.Examined);
            Assert.Equal(id, Assert.Single(_hands).Id);
        }
    }

    // The search can return the palm of the new hand first. It must not count as the palm of the known hand.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASecondHandVeryCloseToTheFirst_IsFound(bool isNewHandFirst)
    {
        _models.Hands.Add(FakeHandModels.CreateHand(600));
        ProcessFrame();

        _models.Hands.Insert(isNewHandFirst ? 0 : 1, FakeHandModels.CreateHand(640, isLeft: true));
        ProcessFrames(5);

        Assert.Equal(["Left", "Right"], _hands.Select(hand => hand.Handedness).Order());
    }

    [Fact]
    public void AHandThatIsFoundTwice_IsFollowedOnce()
    {
        _models.OtherPalms.Add(FakeHandModels.CreatePalm(FakeHandModels.CreateHand(610)));
        _models.Hands.Add(FakeHandModels.CreateHand(600));
        ProcessFrame();
        Assert.Equal(2, _models.Examined.Count);

        ProcessFrame();

        Assert.Single(_models.Examined);
        Assert.Single(_hands);
    }

    // This limits the time per frame. Failed attempts take just as long.
    [Fact]
    public void AtMostSixPalmsAreExaminedPerFrame()
    {
        for (int i = 0; i < HandTrackManager.MaxHands; i++)
        {
            _models.Hands.Add(FakeHandModels.CreateHand(200 + 250 * i, size: 50));
        }

        ProcessFrame();
        Assert.Equal(HandTrackManager.MaxHands, _hands.Count);

        // All known hands disappear, and the search finds many other palms
        _models.Hands.Clear();
        for (int i = 0; i < 10; i++)
        {
            _models.OtherPalms.Add(FakeHandModels.CreatePalm(FakeHandModels.CreateHand(100 + 110 * i, 600, 50)));
        }

        ProcessFrame();
        Assert.Equal(6, _models.Examined.Count);

        ProcessFrame();
        Assert.Equal(6, _models.Examined.Count);
    }

    // After the camera is changed, the old positions mean nothing.
    [Fact]
    public void WhenTheImageSizeChanges_TheHandsAreSearchedAgain()
    {
        _models.Hands.Add(FakeHandModels.CreateHand(400));
        ProcessFrame();

        using Mat otherFrame = new(480, 640, MatType.CV_8UC3, Scalar.All(0));
        ProcessFrame(otherFrame);

        Assert.Equal(1, _models.SearchCount);
        Assert.Single(_models.Examined);
    }

    // Otherwise, a palm that causes an error would cause it in every frame.
    [Fact]
    public void AfterAnError_TheHandsAreSearchedAgain()
    {
        _models.Hands.Add(FakeHandModels.CreateHand(400));
        ProcessFrame();

        _models.NextError = new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => ProcessFrame());
        ProcessFrame();

        Assert.Equal(1, _models.SearchCount);
        Assert.Single(_models.Examined);
        Assert.Single(_hands);
    }

    [Fact]
    public void WithoutModels_NoHandsAreFound()
    {
        using HandTracker tracker = new();

        Assert.Empty(tracker.ProcessFrame(_frame));
    }

    private void MoveHandTo(HandLandmarkResult hand)
    {
        _models.Hands.Clear();
        _models.Hands.Add(hand);
        ProcessFrame();
    }

    private void ProcessFrames(int count)
    {
        int searches = 0;
        for (int i = 0; i < count; i++)
        {
            ProcessFrame();
            searches += _models.SearchCount;
        }

        _models.SearchCount = searches;
    }

    /// <summary>
    /// Processes one frame. Afterwards, the models only contain the searches and palms of this frame.
    /// </summary>
    private void ProcessFrame(Mat? frame = null)
    {
        _time.Advance(FrameTime);
        _models.SearchCount = 0;
        _models.Examined.Clear();
        _hands = _tracker.ProcessFrame(frame ?? _frame);
    }
}
