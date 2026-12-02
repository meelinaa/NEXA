using System;
using System.Drawing;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Head;
using NEXA.Domain.Tracking.Face;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for the control with the head and the eyes.
/// </summary>
public class HeadControlTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(20);
    private static readonly Rectangle Screen = new(0, 0, 1920, 1080);

    private readonly FakeTimeProvider _time = new();

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.1f, 0f)]
    [InlineData(-0.05f, 0.08f)]
    public void TheDirection_IsWhereTheNoseIsBetweenTheEdgesOfTheFace(float turn, float tilt)
    {
        System.Numerics.Vector2 direction = FaceMeasurements.GetDirection(FacePoses.Create(turn: turn, tilt: tilt));

        Assert.Equal(turn, direction.X, 0.0001f);
        Assert.Equal(tilt, direction.Y, 0.0001f);
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(0.1f)]
    [InlineData(0.0f)]
    public void TheOpenness_IsTheHeightOfTheEyeDividedByItsWidth(float eyes)
    {
        Assert.Equal(eyes, FaceMeasurements.GetEyeOpenness(FacePoses.Create(eyes: eyes)), 0.0001f);
    }

    // The closed eye counts, so that a wink with one eye does not open the other
    [Fact]
    public void TheMoreClosedEye_Counts()
    {
        TrackedFace face = FacePoses.Create(eyes: 0.3f);
        face.Landmarks[386] = face.Landmarks[374];

        Assert.Equal(0f, FaceMeasurements.GetEyeOpenness(face), 0.0001f);
    }

    // A broken result of the model must never click, so an eye without width counts as open
    [Fact]
    public void AFaceWithoutPoints_HasNoDirectionAndOpenEyes()
    {
        TrackedFace face = new();

        Assert.Equal(System.Numerics.Vector2.Zero, FaceMeasurements.GetDirection(face));
        Assert.True(FaceMeasurements.GetEyeOpenness(face) > BlinkClickDetector.OpenAbove);
    }

    [Fact]
    public void AnEyeWithoutWidth_LeavesTheOtherEye()
    {
        TrackedFace face = FacePoses.Create(eyes: 0.05f);
        face.Landmarks[362] = face.Landmarks[263];

        Assert.Equal(0.05f, FaceMeasurements.GetEyeOpenness(face), 0.0001f);
    }

    // Hundreds of normal blinks of different lengths never click
    [Fact]
    public void NormalBlinks_NeverClick()
    {
        BlinkClickDetector blink = new(_time);
        Random random = new(5);
        int clicks = 0;

        for (int i = 0; i < 400; i++)
        {
            clicks += Count(blink, FacePoses.Create(eyes: 0.05f), TimeSpan.FromMilliseconds(random.Next(60, 340)));
            clicks += Count(blink, FacePoses.Create(eyes: 0.3f), TimeSpan.FromMilliseconds(random.Next(200, 3000)));
        }

        Assert.Equal(0, clicks);
    }

    [Theory]
    [InlineData(460, 1)]
    [InlineData(1000, 1)]
    [InlineData(1440, 1)]
    [InlineData(1600, 0)] // Resting eyes
    [InlineData(5000, 0)]
    public void ALongerClosing_ClicksOnceWhenTheEyesOpen(int milliseconds, int expected)
    {
        BlinkClickDetector blink = new(_time);

        Assert.Equal(0, Count(blink, FacePoses.Create(eyes: 0.05f), TimeSpan.FromMilliseconds(milliseconds)));
        Assert.True(blink.AreClosed);

        Assert.Equal(expected, Count(blink, FacePoses.Create(eyes: 0.3f), TimeSpan.FromSeconds(1)));
        Assert.False(blink.AreClosed);
    }

    // Half-closed eyes, for example when smiling, neither close nor open the eyes
    [Fact]
    public void BetweenClosedAndOpen_NothingChanges()
    {
        BlinkClickDetector blink = new(_time);

        Count(blink, FacePoses.Create(eyes: 0.17f), TimeSpan.FromSeconds(1));
        Assert.False(blink.AreClosed);

        Count(blink, FacePoses.Create(eyes: 0.05f), TimeSpan.FromMilliseconds(600));
        Assert.Equal(0, Count(blink, FacePoses.Create(eyes: 0.17f), TimeSpan.FromMilliseconds(300)));
        Assert.True(blink.AreClosed);
        Assert.Equal(1, Count(blink, FacePoses.Create(eyes: 0.3f), FrameTime));
    }

    [Fact]
    public void WithoutAFace_TheClosedEyesAreForgotten()
    {
        BlinkClickDetector blink = new(_time);
        Count(blink, FacePoses.Create(eyes: 0.05f), TimeSpan.FromMilliseconds(600));

        Count(blink, null, FrameTime);

        Assert.False(blink.AreClosed);
        Assert.Equal(TimeSpan.Zero, blink.ClosedFor);
        Assert.Equal(0, Count(blink, FacePoses.Create(eyes: 0.3f), FrameTime));
    }

    [Fact]
    public void TheHead_FirstMeasuresTheMiddle_ThenMovesThePointer()
    {
        HeadPointer head = new(_time);

        Assert.Null(Move(head, FacePoses.Create(turn: 0.02f), TimeSpan.FromMilliseconds(500)));
        Assert.False(head.IsCentered);

        Point? middle = Move(head, FacePoses.Create(turn: 0.02f), TimeSpan.FromMilliseconds(300));
        Assert.True(head.IsCentered);
        Assert.Equal(new Point(960, 540), middle);
    }

    [Theory]
    [InlineData(0.12f, 0f, 1919, 540)]
    [InlineData(-0.12f, 0f, 0, 540)]
    [InlineData(0f, 0.12f, 960, 1079)]
    [InlineData(0.06f, -0.06f, 1439, 270)]
    [InlineData(0.5f, 0f, 1919, 540)] // Further than the edge stays at the edge
    public void TurningTheHead_MovesThePointerTowardsTheEdge(float turn, float tilt, int x, int y)
    {
        HeadPointer head = new(_time);
        Move(head, FacePoses.Create(), TimeSpan.FromMilliseconds(600));

        Point? position = Move(head, FacePoses.Create(turn: turn, tilt: tilt), TimeSpan.FromSeconds(1));

        Assert.NotNull(position);
        Assert.InRange(position.Value.X, x - 2, x + 2);
        Assert.InRange(position.Value.Y, y - 2, y + 2);
    }

    // The smoothing keeps a resting head still and lets a turned head arrive after a few frames
    [Fact]
    public void ThePointer_IsSmoothed()
    {
        HeadPointer head = new(_time);
        Move(head, FacePoses.Create(), TimeSpan.FromMilliseconds(600));

        Point? first = Move(head, FacePoses.Create(turn: 0.12f), FrameTime);

        Assert.InRange(first!.Value.X, 960 + 200, 960 + 400);
    }

    // The middle is the average while measuring, not the first frame
    [Fact]
    public void TheMiddle_IsTheAverageDirection()
    {
        HeadPointer head = new(_time);
        for (int i = 0; i < 30; i++)
        {
            Move(head, FacePoses.Create(turn: i % 2 == 0 ? 0f : 0.04f), FrameTime);
        }

        Point? position = Move(head, FacePoses.Create(turn: 0.02f), TimeSpan.FromSeconds(1));

        Assert.InRange(position!.Value.X, 960 - 40, 960 + 40);
    }

    [Fact]
    public void AFaceThatComesBack_IsNotSmoothedWithTheOldPosition()
    {
        HeadPointer head = new(_time);
        Move(head, FacePoses.Create(), TimeSpan.FromSeconds(1));
        Move(head, null, FrameTime);

        Point? position = Move(head, FacePoses.Create(turn: 0.12f), FrameTime);

        Assert.Equal(1919, position!.Value.X);
    }

    [Fact]
    public void OnASecondScreen_ThePointerStaysOnIt()
    {
        HeadPointer head = new(_time);
        Rectangle second = new(1920, 0, 1280, 1024);
        for (int i = 0; i < 60; i++)
        {
            _time.Advance(FrameTime);
            head.Update(FacePoses.Create(), second);
        }

        _time.Advance(FrameTime);
        Assert.Equal(new Point(1920 + 640, 512), head.Update(FacePoses.Create(), second));
    }

    [Fact]
    public void Recenter_MeasuresTheMiddleAgain()
    {
        HeadPointer head = new(_time);
        Move(head, FacePoses.Create(turn: 0.05f), TimeSpan.FromMilliseconds(600));

        head.Recenter();

        Assert.False(head.IsCentered);
        Assert.Null(Move(head, FacePoses.Create(turn: 0.1f), TimeSpan.FromMilliseconds(400)));
        Assert.Equal(new Point(960, 540), Move(head, FacePoses.Create(turn: 0.1f), TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void WithoutAFace_ThePointerStays()
    {
        HeadPointer head = new(_time);
        Move(head, FacePoses.Create(), TimeSpan.FromMilliseconds(600));

        Assert.Null(Move(head, null, FrameTime));
    }

    private int Count(BlinkClickDetector blink, TrackedFace? face, TimeSpan duration)
    {
        int clicks = 0;
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            clicks += blink.Update(face) ? 1 : 0;
        }

        return clicks;
    }

    private Point? Move(HeadPointer head, TrackedFace? face, TimeSpan duration)
    {
        Point? position = null;
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            position = head.Update(face, Screen);
        }

        return position;
    }
}
