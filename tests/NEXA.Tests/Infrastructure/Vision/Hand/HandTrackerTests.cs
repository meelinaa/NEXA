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

    // The first change is small, so nothing is searched. Only the second one looks like a movement, and NEXA goes back
    // to the first position. This used to repeat forever, so a still hand kept jumping between three positions.
    [Fact]
    public void TheSameChangeAgain_IsNotAMovement()
    {
        ShowStillHand(600, 610, 630);

        List<int> positions = [];
        for (int i = 0; i < 12; i++)
        {
            ProcessFrame();
            positions.Add(GetPosition(Assert.Single(_hands)));
        }

        Assert.Equal([600, 610, 600, 610, .. Enumerable.Repeat(630, 8)], positions);
    }

    // A real movement never repeats exactly, so only an almost identical change (up to 5 %) counts.
    [Theory]
    [InlineData(634, 634)]
    [InlineData(636, 600)]
    public void AChangeThatIsDifferentFromBefore_CanBeAMovement(int newPosition, int expected)
    {
        ShowStillHand(600, 610, 630);
        ProcessFrames(4);

        ShowStillHand(600, 610, newPosition);
        ProcessFrame();

        Assert.Equal(expected, GetPosition(Assert.Single(_hands)));
    }

    // If the hand is uncertain in its old part of the image, this part no longer fits.
    [Theory]
    [InlineData(0.79f, 600)]
    [InlineData(0.81f, 620)]
    public void WhileAHandIsStill_OnlyACertainChangeCounts(float confidence, int expected)
    {
        HandLandmarkResult hand = FakeHandModels.CreateHand(600);
        _models.Hands.Add(hand);
        _models.GetLandmarks = palm => palm.IsFromLandmarks ? FakeHandModels.CreateHand(620, confidence: confidence) : hand;
        ProcessFrame();

        ProcessFrame();

        Assert.Equal(1, _models.SearchCount);
        Assert.Equal(expected, GetPosition(Assert.Single(_hands)));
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

    // The model sometimes mixes up both sides. At almost the same place, it is still the same hand.
    [Fact]
    public void AFastHandWithTheWrongSide_IsOnlyExaminedOnce()
    {
        MoveHandTo(FakeHandModels.CreateHand(300));
        MoveHandTo(FakeHandModels.CreateHand(350));

        MoveHandTo(FakeHandModels.CreateHand(390, isLeft: true));

        Assert.Single(_hands);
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
        ShowTouchingHands(600, 660);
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
    [InlineData(540, 0.9f)] // It is on the other side. From there, the hand would be too far away.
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

    // The search can return the palms in any order. Each hand must get its own palm.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoHandsThatTouch_AreBothFollowed(bool isOrderReversed)
    {
        ShowTouchingHands(600, 660);
        if (isOrderReversed)
        {
            _models.Hands.Reverse();
        }

        for (int i = 0; i < 10; i++)
        {
            ProcessFrame();

            Assert.Equal(["Left", "Right"], _hands.Select(hand => hand.Handedness).Order());
            Assert.Equal(2, _models.Examined.Count);
        }
    }

    // It could also be the first hand, recognized with the wrong side.
    [Theory]
    [InlineData(70, 1)]
    [InlineData(80, 2)]
    public void ASecondHand_OnlyCountsIfItIsFarEnoughAway(float distance, int expected)
    {
        _models.Hands.Add(FakeHandModels.CreateHand(600));
        ProcessFrame();

        _models.Hands.Add(FakeHandModels.CreateHand(600 + distance, isLeft: true));
        ProcessFrames(10);

        Assert.Equal(expected, _hands.Count);
    }

    // For small or blurry hands, the search can return a palm that is too far away. In this part of the image, the
    // model then sees the other side. A single hand counted as two, which could even look like a clap.
    [Theory]
    [InlineData(95, 1)]
    [InlineData(105, 2)]
    public void APalmNextToItsHand_IsNotASecondHand(float distance, int expectedExaminations)
    {
        _models.ErrorShare = 0;
        MoveHandTo(FakeHandModels.CreateHand(600));
        int id = Assert.Single(_hands).Id;
        _models.SearchResults = [FakeHandModels.CreatePalm(FakeHandModels.CreateHand(600 + distance))];
        _models.SearchRange = 2;

        int mostExaminations = 0;
        for (int i = 0; i < 20; i++)
        {
            ProcessFrame();

            TrackedHand hand = Assert.Single(_hands);
            Assert.Equal((id, "Right"), (hand.Id, hand.Handedness));
            mostExaminations = Math.Max(mostExaminations, _models.Examined.Count);
        }

        Assert.Equal(expectedExaminations, mostExaminations);
    }

    // The search misses the known hand and finds a new one next to it. The new hand must not take over.
    [Theory]
    [InlineData(true, 140, true)]
    [InlineData(false, 140, false)] // The same side: It is the known hand
    public void ANewHandNextToAnUncertainHand_DoesNotReplaceIt(bool isOtherSide, float distance, bool areBothVisible)
    {
        MoveHandTo(FakeHandModels.CreateHand(600));
        int id = Assert.Single(_hands).Id;

        _models.Hands.Clear();
        _models.Hands.Add(FakeHandModels.CreateHand(600, confidence: 0.75f));
        _models.Hands.Add(FakeHandModels.CreateHand(600 + distance, isLeft: isOtherSide));
        _models.SearchResults = [FakeHandModels.CreatePalm(_models.Hands[1])];
        ProcessFrame();

        Assert.Equal(
            areBothVisible ? [600, 600 + (int)distance] : [600 + (int)distance],
            _hands.Select(GetPosition).Order());
        Assert.Equal(id, _hands[0].Id);

        // Only a hand that has really moved this far is searched again
        _models.Hands[0].Confidence = 0.9f;
        ProcessFrame();
        Assert.Equal(areBothVisible ? 0 : 1, _models.SearchCount);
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

    private static int GetPosition(TrackedHand hand)
    {
        return (int)Math.Round(hand.SmoothedLandmarks2D[9].X);
    }

    /// <summary>
    /// Shows a still hand whose landmarks get better. The search always finds the first position. Each position then
    /// leads to the next one.
    /// </summary>
    private void ShowStillHand(params int[] positions)
    {
        HandLandmarkResult[] steps = Array.ConvertAll(positions, x => FakeHandModels.CreateHand(x));

        _models.Hands.Clear();
        _models.Hands.Add(steps[0]);
        _models.GetLandmarks = palm =>
        {
            HandLandmarkResult closest = steps.MinBy(step => Vector2.Distance(PalmPose.Of(step).Center, PalmPose.Of(palm).Center))!;
            return palm.IsFromLandmarks ? steps[Math.Min(Array.IndexOf(steps, closest) + 1, steps.Length - 1)] : steps[0];
        };
    }

    /// <summary>
    /// Shows a left and a right hand that move together. At the end, they are still.
    /// </summary>
    private void ShowTouchingHands(float left, float right)
    {
        for (int distance = 100; distance >= 0; distance -= 10)
        {
            _models.Hands.Clear();
            _models.Hands.Add(FakeHandModels.CreateHand(left - distance, isLeft: true));
            _models.Hands.Add(FakeHandModels.CreateHand(right + distance));
            ProcessFrame();
        }

        ProcessFrame();
        Assert.Equal(2, _hands.Count);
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
