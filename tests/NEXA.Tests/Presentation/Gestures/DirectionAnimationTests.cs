using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.CircleUndo;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Domain.Gestures.Scroll;
using NEXA.Presentation.Gestures.CircleUndo;
using NEXA.Presentation.Gestures.MonitorThrow;
using NEXA.Presentation.Gestures.Scroll;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests that the animations show the direction of a gesture.
/// </summary>
public sealed class DirectionAnimationTests : IDisposable
{
    private static readonly Scalar Cyan = new(0, 220, 255);
    private static readonly Scalar Amber = new(255, 160, 0);

    private readonly FakeTimeProvider _time = new();
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    [Theory]
    [InlineData(CircleUndoAction.Undo)]
    [InlineData(CircleUndoAction.Redo)]
    public void UndoAndRedo_HaveDifferentColors(CircleUndoAction action)
    {
        CircleUndoState state = new(_time) { LastAction = action, LastActionCenter = new Vector2(640, 360) };
        state.SinceLastAction.Restart();

        CircleUndoRenderer.Render(_frame, hand: null, state, thresholdDeg: 42);

        Assert.Equal(action == CircleUndoAction.Undo, FindColor(Cyan) != null);
        Assert.Equal(action == CircleUndoAction.Redo, FindColor(Amber) != null);
    }

    [Theory]
    [InlineData(MonitorThrowDirection.Left)]
    [InlineData(MonitorThrowDirection.Right)]
    public void TheArrow_PointsInTheDirectionOfTheThrow(MonitorThrowDirection direction)
    {
        MonitorThrowState state = new(_time) { LastDirection = direction, HasMovedWindow = true, LastSwipeCenter = new Vector2(640, 360) };
        state.SinceLastThrow.Restart();

        MonitorThrowRenderer.Render(_frame, hand: null, state);

        // The arrow is 20 px below the hand, and the text is above it
        Assert.Equal(direction == MonitorThrowDirection.Left, IsDrawn(x: 620, y: 380));
        Assert.Equal(direction == MonitorThrowDirection.Right, IsDrawn(x: 660, y: 380));
    }

    [Theory]
    [InlineData(20, ScrollDirection.Up)]
    [InlineData(-20, ScrollDirection.Down)]
    public void TheScrollText_MovesInTheDirectionOfTheScrolling(float handMovement, ScrollDirection direction)
    {
        ScrollDetector detector = new(_time);
        detector.NotifyPointerActive();
        for (int i = 0; i < 4; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(33));
            detector.Update(HandPoses.Create(HandPose.Open, 640, 360 + i * handMovement));
        }

        Assert.Equal(direction, detector.LastSwipeDirection);

        double start = FindTextPosition(detector);
        _time.Advance(TimeSpan.FromMilliseconds(400));
        double later = FindTextPosition(detector);

        Assert.Equal(direction == ScrollDirection.Up ? -1 : 1, Math.Sign(later - start));
    }

    public void Dispose()
    {
        _frame.Dispose();
    }

    private bool IsDrawn(int x, int y)
    {
        return _frame.At<Vec3b>(y, x) != new Vec3b(0, 0, 0);
    }

    private double FindTextPosition(ScrollDetector detector)
    {
        _frame.SetTo(Scalar.All(0));
        ScrollFeedbackRenderer.Render(_frame, detector);

        Rect? text = FindColor(new Scalar(0, 240, 255)) ?? FindColor(new Scalar(0, 100, 255)); // The color depends on the speed
        Assert.NotNull(text);
        return text.Value.Top;
    }

    /// <summary>
    /// Finds the area that contains all pixels of a color.
    /// </summary>
    private Rect? FindColor(Scalar color)
    {
        using Mat mask = new();
        Cv2.InRange(_frame, color, color, mask);
        return Cv2.CountNonZero(mask) == 0 ? null : Cv2.BoundingRect(mask);
    }
}
