using System;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Recording;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.EndToEnd;

/// <summary>
/// Records movements in the real main loop and replays them in another one.
/// </summary>
public sealed class ReplayTests : IDisposable
{
    private const int Frames = 130;

    private static readonly Scalar BadgeColor = new(60, 60, 235);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nexa-replay-");

    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    // A recording can be used as a test: it triggers the same actions as the original, and every time
    [Fact]
    public void AReplay_TriggersExactlyTheSameActions()
    {
        string path = Path.Combine(_folder.FullName, "session.jsonl.zst");
        Actions original;
        using (MovementRecorder recorder = MovementRecorder.Create(path))
        using (EngineHarness harness = new(configure: (services, h) =>
            services.AddSingleton<IVisionPipeline>(new RecordingVisionPipeline(h.Vision, recorder, h.Time))))
        {
            harness.Vision.GetHands = Movements;
            harness.Keyboard.GetKey = () => harness.Vision.ProcessedFrames >= Frames ? 'q' : -1;

            Assert.True(harness.Run());
            original = Actions.Of(harness.Input);
            Assert.True(HasBadge(harness.Display.LastImage!), "The image does not show that NEXA records.");
        }

        Assert.Equal(1, original.Clicks);
        Assert.InRange(original.Moves, 20, Frames);
        Assert.NotEqual(0, original.Scrolling);
        Assert.Equal(original, Replay(path, expectBadge: true));
        Assert.Equal(original, Replay(path, expectBadge: true));
    }

    // A pointing hand rests, so that it clicks, and then moves. After that, an open hand swipes up.
    private static TrackedHand[] Movements(int frame) => frame switch
    {
        <= 40 => [HandPoses.CreateAtFingertip(HandPose.Pointing, 640, 360)],
        <= 70 => [HandPoses.CreateAtFingertip(HandPose.Pointing, 640 + 8 * (frame - 40), 360)],
        <= 80 => [HandPoses.Create(HandPose.Open, 640, 460)],
        <= 86 => [HandPoses.Create(HandPose.Open, 640, 460 - 25 * (frame - 80))],
        _ => [HandPoses.Create(HandPose.Open, 640, 310)]
    };

    private static Actions Replay(string path, bool expectBadge)
    {
        MovementRecording recording = MovementRecording.Load(path);
        SteppingPipeline? pipeline = null;
        using EngineHarness harness = new(configure: (services, h) =>
        {
            services.AddSingleton<IFrameSource>(new ReplayFrameSource(recording, h.Time));
            pipeline = new SteppingPipeline(new ReplayVisionPipeline(recording), recording, h.Time);
            services.AddSingleton<IVisionPipeline>(pipeline);
        });
        harness.Keyboard.GetKey = () => pipeline!.Processed >= recording.Count ? 'q' : -1;

        Assert.True(harness.Run());
        Assert.Equal(recording.Count, pipeline!.Processed);
        Assert.Equal(expectBadge, HasBadge(harness.Display.LastImage!));
        return Actions.Of(harness.Input);
    }

    private static bool HasBadge(Mat image)
    {
        using Mat corner = new(image, new Rect(image.Width - 300, 0, 300, 60));
        using Mat mask = new();
        Cv2.InRange(corner, BadgeColor, BadgeColor, mask);
        return Cv2.CountNonZero(mask) > 20;
    }

    private sealed record Actions(int Clicks, int Moves, int X, int Y, int Scrolling)
    {
        public static Actions Of(FakeInputSink input) => new(input.ClickCount, input.CursorMoveCount, input.CursorX, input.CursorY, input.TotalScrollDelta);
    }

    /// <summary>
    /// Moves the simulated clock to the time of the next frame, as the simulated recognition does while recording.
    /// </summary>
    private sealed class SteppingPipeline(ReplayVisionPipeline inner, MovementRecording recording, FakeTimeProvider time) : IVisionPipeline
    {
        public int Processed { get; private set; }

        public bool SmoothingEnabled { get; set; } = true;

        public string? Status => inner.Status;

        public VisionResult Process(Mat frame)
        {
            int number = ReplayFrameSource.GetFrameNumber(frame) ?? throw new InvalidOperationException("Not an image of the replay.");
            VisionResult result = inner.Process(frame);
            time.Advance(number + 1 < recording.Count ? recording.GetTime(number + 1) - recording.GetTime(number) : GestureSimulator.FrameTime);
            Processed++;
            return result;
        }

        public void WarmUp()
        {
        }
    }
}
