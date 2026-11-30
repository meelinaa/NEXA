using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Infrastructure.Vision.Onnx;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Hand;

/// <summary>
/// Tests <see cref="HandTracker"/> with the real models and drawn hands. The camera runs at 30 FPS.
/// </summary>
public sealed class HandTrackerModelTests : IDisposable
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1.0 / 30.0);

    private readonly FakeTimeProvider _time = new();
    private readonly RealSearch _search = new();
    private readonly Mat _image = new(720, 1280, MatType.CV_8UC3, Scalar.All(120));
    private readonly HandTracker _tracker;

    public HandTrackerModelTests()
    {
        HandLandmarkEstimator estimator = new(FindModel("handpose_estimation.onnx"), confThreshold: 0.60f);
        _tracker = new HandTracker(_search, estimator, time: _time);
    }

    public void Dispose()
    {
        _tracker.Dispose();
        _image.Dispose();
    }

    [Theory]
    [InlineData(HandPose.Open, 110f)]
    [InlineData(HandPose.Pointing, 150f)]
    [InlineData(HandPose.Fist, 90f)]
    [InlineData(HandPose.L, 60f)]
    public void ADrawnHand_IsRecognizedWithItsGesture(HandPose pose, float size)
    {
        List<string> sides = [];
        foreach (bool isMirrored in new[] { false, true })
        {
            Clear();
            Vector2[] expected = DrawnHand.Draw(_image, pose, 640, 400, size, isMirrored);

            TrackedHand hand = Assert.Single(ProcessFrame());

            Assert.Equal(HandPoses.Create(pose).Gesture, hand.Gesture);
            Assert.InRange(GetError(hand, expected, size), 0, 0.2);
            sides.Add(hand.Handedness);
            Forget();
        }

        Assert.Equal(["Left", "Right"], sides.Order());
    }

    // With shared filters, the positions of both hands were mixed by more than 40 pixels.
    [Fact]
    public void TwoStillHands_DoNotMove()
    {
        DrawnHand.Draw(_image, HandPose.Open, 350, 400);
        DrawnHand.Draw(_image, HandPose.Open, 930, 400, isMirrored: true);

        // In the first frames, the examined part of the image still gets better, and the smoothing follows
        ProcessFrames(15);
        Vector2[][] start = [.. ProcessFrame().Select(hand => (Vector2[])hand.SmoothedLandmarks2D.Clone())];
        Assert.Equal(2, start.Length);

        for (int i = 0; i < 60; i++)
        {
            List<TrackedHand> hands = ProcessFrame();

            Assert.Equal(2, hands.Count);
            for (int k = 0; k < hands.Count; k++)
            {
                double largest = hands[k].SmoothedLandmarks2D.Zip(start[k], Vector2.Distance).Max();
                Assert.True(largest < 1, $"A landmark of hand {k} moved by {largest:F2} pixels in frame {i}.");
            }
        }
    }

    // The first two hands counted as two in every second frame. With camera noise, similar ones even triggered a clap.
    // The landmarks of the other hands kept jumping between several positions.
    [Theory]
    [InlineData(HandPose.FourFingers, 50f, 260, true, 15)]
    [InlineData(HandPose.FourFingers, 70f, 0, false, 9)]
    [InlineData(HandPose.FourFingers, 60f, 0, true, 0)]
    [InlineData(HandPose.FourFingers, 80f, 10, false, 0)]
    public void AStillHand_IsOneHandThatDoesNotMove(HandPose pose, float size, double rotation, bool isMirrored, int blur)
    {
        DrawnHand.Draw(_image, pose, 640, 400, size, isMirrored, rotation);
        if (blur > 0)
        {
            Cv2.GaussianBlur(_image, _image, new Size(blur, blur), 0);
        }

        // In the first frames, the examined part of the image still gets better
        Vector2[] last = [];
        for (int i = 0; i < 40; i++)
        {
            Vector2[] landmarks = Assert.Single(ProcessFrame()).RawResult.Landmarks2D;
            Assert.True(i < 20 || landmarks.SequenceEqual(last), $"The hand has moved in frame {i}.");
            last = landmarks;
        }
    }

    [Fact]
    public void WithCameraNoise_TheMainHandStaysTheSame()
    {
        DrawnHand.Draw(_image, HandPose.Open, 350, 400);
        DrawnHand.Draw(_image, HandPose.Open, 930, 400, isMirrored: true);
        using Mat image = _image.Clone();
        using Mat noise = new(_image.Size(), MatType.CV_8UC3);
        Cv2.SetTheRNG(1);

        (int Id, bool IsPrimary)[] first = [];
        for (int i = 0; i < 120; i++)
        {
            Cv2.Randn(noise, Scalar.All(20), Scalar.All(8));
            Cv2.Add(image, noise, _image);

            (int Id, bool IsPrimary)[] hands = [.. ProcessFrame().Select(hand => (hand.Id, hand.IsPrimary))];
            first = i == 0 ? hands : first;

            Assert.Equal(2, hands.Length);
            Assert.Equal(first, hands);
        }
    }

    // In blurry photos, the search often found the same hand twice.
    [Fact]
    public void ABlurryHandThatIsFoundTwice_CountsOnce()
    {
        DrawnHand.Draw(_image, HandPose.Open, 640, 400);
        Cv2.GaussianBlur(_image, _image, new Size(21, 21), 0);
        _search.ReportsEveryPalmTwice = true;

        for (int i = 0; i < 10; i++)
        {
            Assert.Single(ProcessFrame());
        }

        Assert.True(_search.Count > 0);
    }

    // At 0.1 palm sizes per frame, the hand is followed. At 0.6, it is searched in almost every frame.
    [Theory]
    [InlineData(0.1f, 1, 12)]
    [InlineData(0.6f, 28, 30)]
    public void AMovingHand_IsFollowedAccurately(float palmSizesPerFrame, int minSearches, int maxSearches)
    {
        const float size = 110;
        int id = 0;

        for (int i = 0; i < 30; i++)
        {
            Clear();
            float angle = i * palmSizesPerFrame * size / 250; // Along a circle with a radius of 250 pixels
            Vector2[] expected = DrawnHand.Draw(_image, HandPose.Open, 640 + 250 * MathF.Cos(angle), 360 + 250 * MathF.Sin(angle), size);

            TrackedHand hand = Assert.Single(ProcessFrame());

            id = i == 0 ? hand.Id : id;
            Assert.Equal(id, hand.Id);
            Assert.InRange(GetError(hand, expected, size), 0, 0.2);
        }

        Assert.InRange(_search.Count, minSearches, maxSearches);
    }

    // Its last position is at the edge of the image, so the part to examine can be completely outside.
    [Theory]
    [InlineData(60, 0)]
    [InlineData(-60, 0)]
    [InlineData(0, 60)]
    [InlineData(0, -60)]
    public void AHandThatLeavesTheImage_Disappears(float moveX, float moveY)
    {
        List<TrackedHand> hands = [];
        for (int i = 0; i < 25; i++)
        {
            Clear();
            DrawnHand.Draw(_image, HandPose.Open, 640 + moveX * i, 360 + moveY * i);
            hands = ProcessFrame();
            Assert.True(i > 2 || hands.Count == 1);
        }

        Assert.Empty(hands);
    }

    private static string FindModel(string name)
    {
        return ModelFile.FindRequired(Path.Combine("models", name));
    }

    /// <summary>
    /// Returns the average distance between the raw landmarks and the drawn ones, in palm sizes.
    /// </summary>
    private static double GetError(TrackedHand hand, Vector2[] expected, float size)
    {
        return hand.RawResult.Landmarks2D.Zip(expected, Vector2.Distance).Average() / size;
    }

    private void Clear()
    {
        _image.SetTo(Scalar.All(120));
    }

    /// <summary>
    /// Waits until the hand has been missing long enough.
    /// </summary>
    private void Forget()
    {
        Clear();
        ProcessFrames(15);
    }

    private void ProcessFrames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            ProcessFrame();
        }
    }

    private List<TrackedHand> ProcessFrame()
    {
        _time.Advance(FrameTime);
        return _tracker.ProcessFrame(_image);
    }

    /// <summary>
    /// Uses the real palm model and counts the searches.
    /// </summary>
    private sealed class RealSearch : IPalmDetector
    {
        private readonly PalmDetector _detector = new(FindModel("palm_detection.onnx"), scoreThreshold: 0.50f, nmsThreshold: 0.3f);

        public int Count { get; private set; }

        public bool ReportsEveryPalmTwice { get; set; }

        public List<PalmDetectionResult> Detect(Mat image)
        {
            Count++;
            List<PalmDetectionResult> palms = _detector.Detect(image);
            return ReportsEveryPalmTwice ? [.. palms, .. palms.Select(Move)] : palms;
        }

        public void WarmUp()
        {
            _detector.WarmUp();
        }

        public void Dispose()
        {
            _detector.Dispose();
        }

        // Further away than the palms that count as the same one
        private static PalmDetectionResult Move(PalmDetectionResult palm)
        {
            Point2f offset = new(palm.Box.Width * 0.6f, palm.Box.Height * 0.1f);
            return new PalmDetectionResult
            {
                Box = new Rect2f(palm.Box.X + offset.X, palm.Box.Y + offset.Y, palm.Box.Width, palm.Box.Height),
                Keypoints = Array.ConvertAll(palm.Keypoints, point => point + offset),
                Score = palm.Score
            };
        }
    }
}
