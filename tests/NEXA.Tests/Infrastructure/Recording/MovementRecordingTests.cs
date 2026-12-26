using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Recording;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Recording;

/// <summary>
/// Tests the file format of recorded movements, recording and replay.
/// </summary>
public sealed class MovementRecordingTests : IDisposable
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1.0 / 30.0);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nexa-recording-");
    private readonly FakeTimeProvider _time = new();

    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    // The replay must be able to trigger exactly the same actions as the original
    [Fact]
    public void ARecording_ContainsExactlyTheSameValues()
    {
        TrackedHand left = CreateHand(HandPose.Pointing, 400.123f, 0.13f);
        TrackedHand right = CreateHand(HandPose.Open, 812.5f, 0.97f);
        right.IsPrimary = false;
        TrackedFace face = new()
        {
            BoundingBox = new RectangleF(500.5f, 100.25f, 210, 260.75f),
            MouthCenter = new Vector2(605.1f, 300.9f),
            MouthRadius = 30.5f,
            LeftEar = new Vector2(700.3f, 210.7f),
            RightEar = new Vector2(510.6f, 212.2f),
            EarRadius = 42.25f,
            Confidence = 0.875f
        };
        string path = Record(
            (new VisionResult([left, right], face), TimeSpan.Zero),
            (new VisionResult([], null), TimeSpan.FromTicks(333_333)));

        MovementRecording recording = MovementRecording.Load(path);

        Assert.Equal(2, recording.Count);
        Assert.Equal(TimeSpan.FromTicks(333_333), recording.GetTime(1));
        Assert.Equal((1280, 720), recording.GetSize(0));
        VisionResult first = recording.GetResult(0);
        AssertSameHand(left, first.Hands[0]);
        AssertSameHand(right, first.Hands[1]);
        Assert.Equal(face.BoundingBox, first.Face!.BoundingBox);
        Assert.Equal(
            (face.MouthCenter, face.MouthRadius, face.LeftEar, face.RightEar, face.EarRadius, face.Confidence),
            (first.Face.MouthCenter, first.Face.MouthRadius, first.Face.LeftEar, first.Face.RightEar, first.Face.EarRadius, first.Face.Confidence));
        Assert.Empty(recording.GetResult(1).Hands);
        Assert.Null(recording.GetResult(1).Face);
    }

    // Only hands and a few values of the face are saved, never the shape of the face
    [Fact]
    public void TheLandmarksOfTheFace_AreNotSaved()
    {
        TrackedFace face = new() { Confidence = 0.9f };
        Array.Fill(face.Landmarks, new Vector2(123.456f, 654.321f));

        string path = Record((new VisionResult([], face), TimeSpan.Zero));

        Assert.Empty(MovementRecording.Load(path).GetResult(0).Face!.Landmarks);
        Assert.DoesNotContain("123.456", ReadText(path), StringComparison.Ordinal);
    }

    // Gestures change the hands, so a replay must not reuse them
    [Fact]
    public void EveryCall_ReturnsNewHands()
    {
        string path = Record((new VisionResult([CreateHand(HandPose.Fist, 500, 0.5f)], null), TimeSpan.Zero));
        MovementRecording recording = MovementRecording.Load(path);

        TrackedHand first = recording.GetResult(0).Hands[0];
        first.SmoothedLandmarks2D[8] = Vector2.Zero;

        Assert.NotEqual(Vector2.Zero, recording.GetResult(0).Hands[0].SmoothedLandmarks2D[8]);
    }

    [Fact]
    public void AnExistingFile_IsNeverOverwritten()
    {
        string path = Path.Combine(_folder.FullName, "existing.jsonl.zst");
        File.WriteAllText(path, "important");

        IOException error = Assert.Throws<IOException>(() => MovementRecorder.Create(path));

        Assert.Contains("already exists", error.Message, StringComparison.Ordinal);
        Assert.Equal("important", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("not compressed")]
    [InlineData("{\"format\":\"something else\",\"version\":1}")]
    [InlineData("{\"format\":\"NEXA movements\",\"version\":2}")]
    [InlineData("{\"format\":\"NEXA movements\",\"version\":1}")]
    public void AFileThatCannotBeReplayed_IsRejected(string firstLine)
    {
        string path = Path.Combine(_folder.FullName, "other.jsonl.zst");
        if (firstLine == "not compressed")
        {
            File.WriteAllText(path, firstLine);
        }
        else
        {
            WriteCompressed(path, firstLine);
        }

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => MovementRecording.Load(path));

        string expected = firstLine.Contains("\"version\":2", StringComparison.Ordinal) ? "version 2"
            : firstLine.Contains("NEXA", StringComparison.Ordinal) ? "does not contain any frames"
            : "is not a recording";
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"time\":0,\"width\":1280,\"height\":720,\"hands\":[{\"id\":1,\"isPrimary\":true,\"gesture\":\"Unknown\",\"side\":1,\"confidence\":1,\"box\":[0,0,1,1],\"points\":[1,2]}]}")]
    [InlineData("{\"time\":0,\"width\":1280,\"height\":720,\"hands\":[{\"id\":1,\"isPrimary\":true,\"gesture\":\"NoSuchPose\",\"side\":1,\"confidence\":1,\"box\":[0,0,1,1],\"points\":[]}]}")]
    [InlineData("{\"time\":0,\"width\":1280,\"height\":720,\"hands\":[{\"id\":1,\"isPrimary\":true,\"gesture\":99,\"side\":1,\"confidence\":1,\"box\":[0,0,1,1],\"points\":[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]}]}")]
    [InlineData("{\"time\":0,\"width\":0,\"height\":720,\"hands\":[]}")]
    [InlineData("{\"time\":-5,\"width\":1280,\"height\":720,\"hands\":[]}")]
    [InlineData("{\"time\":0,\"width\":1280,\"height\":720,\"hands\":[],\"face\":{\"box\":[0,0,1],\"mouth\":[0,0],\"mouthRadius\":1,\"leftEar\":[0,0],\"rightEar\":[0,0],\"earRadius\":1,\"confidence\":1}}")]
    [InlineData("no JSON")]
    public void ADamagedFrame_IsReportedWithItsLine(string frame)
    {
        string valid = "{\"time\":0,\"width\":1280,\"height\":720,\"hands\":[]}";
        string path = Path.Combine(_folder.FullName, "damaged.jsonl.zst");
        WriteCompressed(path, "{\"format\":\"NEXA movements\",\"version\":1}", valid, frame);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => MovementRecording.Load(path));

        Assert.StartsWith("Line 3 of", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFrameBeforeTheStart_IsRejected()
    {
        string path = Path.Combine(_folder.FullName, "start.jsonl.zst");
        WriteCompressed(path, "{\"format\":\"NEXA movements\",\"version\":1}", "{\"time\":-5,\"width\":1280,\"height\":720,\"hands\":[]}");

        Assert.StartsWith("Line 2 of", Assert.Throws<InvalidDataException>(() => MovementRecording.Load(path)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FramesThatGoBackInTime_AreRejected()
    {
        string path = Path.Combine(_folder.FullName, "time.jsonl.zst");
        WriteCompressed(path, "{\"format\":\"NEXA movements\",\"version\":1}",
            "{\"time\":100,\"width\":1280,\"height\":720,\"hands\":[]}",
            "{\"time\":50,\"width\":1280,\"height\":720,\"hands\":[]}");

        Assert.StartsWith("Line 3 of", Assert.Throws<InvalidDataException>(() => MovementRecording.Load(path)).Message, StringComparison.Ordinal);
    }

    // If NEXA does not end normally, the end of the file is missing
    [Fact]
    public void ARecordingWithoutItsEnd_KeepsTheSavedFrames()
    {
        string path = Path.Combine(_folder.FullName, "crash.jsonl.zst");
        string copy = Path.Combine(_folder.FullName, "copy.jsonl.zst");
        using (MovementRecorder recorder = MovementRecorder.Create(path))
        {
            for (int i = 0; i < 40; i++)
            {
                recorder.Write(FrameTime * i, 1280, 720, new VisionResult([], null));
            }

            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using FileStream target = File.Create(copy);
            file.CopyTo(target);
        }

        Assert.InRange(MovementRecording.Load(copy).Count, 30, 40);
    }

    [Fact]
    public void ThePipeline_RecordsWhatTheRecognitionReturns()
    {
        string path = Path.Combine(_folder.FullName, "pipeline.jsonl.zst");
        StubVision inner = new(_time);
        using (MovementRecorder recorder = MovementRecorder.Create(path))
        {
            RecordingVisionPipeline pipeline = new(inner, recorder, _time);
            using Mat image = new(480, 640, MatType.CV_8UC3);

            Assert.Equal("REC 00:00", pipeline.Status);
            for (int i = 0; i < 3; i++)
            {
                Assert.Same(inner.Hands, pipeline.Process(image).Hands);
            }

            pipeline.SmoothingEnabled = false;
            Assert.False(inner.SmoothingEnabled);
        }

        MovementRecording recording = MovementRecording.Load(path);
        Assert.Equal([TimeSpan.Zero, FrameTime, FrameTime * 2], [recording.GetTime(0), recording.GetTime(1), recording.GetTime(2)]);
        Assert.Equal((640, 480), recording.GetSize(2));
        AssertSameHand(inner.Hands[0], recording.GetResult(2).Hands[0]);
    }

    // A full disk must not end NEXA
    [Fact]
    public void AnErrorWhileWriting_StopsOnlyTheRecording()
    {
        FailingStream stream = new();
        using MovementRecorder recorder = new(stream, "full disk");
        RecordingVisionPipeline pipeline = new(new StubVision(_time), recorder, _time);
        using Mat image = new(480, 640, MatType.CV_8UC3);
        stream.IsFull = true;

        for (int i = 0; i < 100; i++)
        {
            Assert.Single(pipeline.Process(image).Hands);
        }

        Assert.Equal("RECORDING FAILED", pipeline.Status);
    }

    [Fact]
    public async Task TheReplay_DeliversEveryFrameAtItsTime()
    {
        MovementRecording recording = MovementRecording.Load(Record(
            (new VisionResult([], null), TimeSpan.Zero),
            (new VisionResult([], null), FrameTime),
            (new VisionResult([], null), FrameTime * 2)));
        using ReplayFrameSource source = new(recording, _time);
        using Mat image = new();

        Assert.True(source.Open());
        Assert.True(source.Read(image));
        Assert.Equal(0, ReplayFrameSource.GetFrameNumber(image));
        Assert.Equal(new OpenCvSharp.Size(1280, 720), image.Size());

        Task<bool> next = Task.Run(() => source.Read(image), TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(next.IsCompleted);
        _time.Advance(FrameTime);
        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(1, ReplayFrameSource.GetFrameNumber(image));

        _time.Advance(FrameTime);
        Assert.True(source.Read(image));
        Assert.False(source.Read(image));
        Assert.True(source.HasEnded);
        Assert.False(source.Open());
        Assert.Equal("Recording replay.jsonl.zst", source.Name);
    }

    // The main loop can move the simulated clock at any moment, also right before the replay starts to wait
    [Fact]
    public async Task TheReplay_DoesNotMissItsTime_WhenTheClockMovesBeforeItWaits()
    {
        JumpingTimeProvider time = new();
        MovementRecording recording = MovementRecording.Load(Record(
            (new VisionResult([], null), TimeSpan.Zero),
            (new VisionResult([], null), FrameTime)));
        using ReplayFrameSource source = new(recording, time);
        using Mat image = new();
        Assert.True(source.Read(image));

        time.JumpAfterReading = FrameTime;
        Task<bool> next = Task.Run(() => source.Read(image), TestContext.Current.CancellationToken);

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.Equal(1, ReplayFrameSource.GetFrameNumber(image));
    }

    [Fact]
    public void TheReplay_ReturnsTheHandsOfEachImage()
    {
        TrackedHand first = CreateHand(HandPose.Fist, 300, 0.2f);
        TrackedHand second = CreateHand(HandPose.Open, 900, 0.8f);
        MovementRecording recording = MovementRecording.Load(Record(
            (new VisionResult([first], null), TimeSpan.Zero),
            (new VisionResult([second], null), FrameTime)));
        ReplayVisionPipeline pipeline = new(recording);
        using ReplayFrameSource source = new(recording, _time);
        using Mat firstImage = new();
        using Mat secondImage = new();
        using Mat cameraImage = new(720, 1280, MatType.CV_8UC3, Scalar.All(90));
        source.Read(firstImage);
        _time.Advance(FrameTime);
        source.Read(secondImage);
        Cv2.Flip(secondImage, secondImage, FlipMode.Y); // As the main loop does

        Assert.Equal("REPLAY 00:00 / 00:00", pipeline.Status);
        AssertSameHand(second, pipeline.Process(secondImage).Hands[0]);
        Assert.Equal("REPLAY FINISHED", pipeline.Status);
        AssertSameHand(first, pipeline.Process(firstImage).Hands[0]);
        Assert.Empty(pipeline.Process(cameraImage).Hands);
        Assert.Null(ReplayFrameSource.GetFrameNumber(cameraImage));

        // A camera image can have the color of the marker by chance, but not in the whole first row
        cameraImage.At<Vec3b>(0, 0) = firstImage.At<Vec3b>(0, 0);
        cameraImage.At<Vec3b>(0, 1) = firstImage.At<Vec3b>(0, 0);
        Assert.Null(ReplayFrameSource.GetFrameNumber(cameraImage));
    }

    /// <summary>
    /// A simulated clock that moves on right after somebody has read it.
    /// </summary>
    private sealed class JumpingTimeProvider : FakeTimeProvider
    {
        public TimeSpan JumpAfterReading { get; set; }

        public override long GetTimestamp()
        {
            long now = base.GetTimestamp();
            TimeSpan jump = JumpAfterReading;
            JumpAfterReading = TimeSpan.Zero;
            Advance(jump);
            return now;
        }
    }

    private static TrackedHand CreateHand(HandPose pose, float x, float side)
    {
        TrackedHand hand = HandPoses.Create(pose, x, 360.5f, 110.25f);
        hand.Id = (int)x;
        hand.RawResult = new HandLandmarkResult { HandednessScore = side, Confidence = 0.93f, BoundingBox = new RectangleF(x - 80.5f, 200.25f, 161, 220.125f) };
        return hand;
    }

    private static void AssertSameHand(TrackedHand expected, TrackedHand actual)
    {
        Assert.Equal(expected.SmoothedLandmarks2D, actual.SmoothedLandmarks2D);
        Assert.Equal(
            (expected.Id, expected.IsPrimary, expected.Gesture, expected.Handedness, expected.Confidence, expected.BoundingBox),
            (actual.Id, actual.IsPrimary, actual.Gesture, actual.Handedness, actual.Confidence, actual.BoundingBox));
        Assert.Equal(expected.RawResult.HandednessScore, actual.RawResult.HandednessScore);
    }

    private static void WriteCompressed(string path, params string[] lines)
    {
        using FileStream file = File.Create(path);
        using ZstandardStream stream = new(file, CompressionLevel.Fastest);
        stream.Write(Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n"));
    }

    private static string ReadText(string path)
    {
        using FileStream file = File.OpenRead(path);
        using ZstandardStream stream = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private string Record(params (VisionResult Result, TimeSpan Time)[] frames)
    {
        string path = Path.Combine(_folder.FullName, "replay.jsonl.zst");
        using MovementRecorder recorder = MovementRecorder.Create(path);
        foreach ((VisionResult result, TimeSpan time) in frames)
        {
            recorder.Write(time, 1280, 720, result);
        }

        return path;
    }

    private sealed class StubVision(FakeTimeProvider time) : IVisionPipeline
    {
        private bool _isFirst = true;

        public List<TrackedHand> Hands { get; } = [CreateHand(HandPose.Pointing, 640, 0.6f)];

        public bool SmoothingEnabled { get; set; } = true;

        public VisionResult Process(Mat frame)
        {
            if (!_isFirst)
            {
                time.Advance(FrameTime);
            }

            _isFirst = false;
            return new VisionResult(Hands, null);
        }

        public void WarmUp()
        {
        }
    }

    private sealed class FailingStream : MemoryStream
    {
        public bool IsFull { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ThrowIfFull();
            base.Write(buffer, offset, count);
        }

        // MemoryStream would call the other method for a derived class, so this must not call the base method
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ThrowIfFull();
            base.Write(buffer.ToArray(), 0, buffer.Length);
        }

        private void ThrowIfFull()
        {
            if (IsFull)
            {
                throw new IOException("There is not enough space on the disk.");
            }
        }
    }
}
