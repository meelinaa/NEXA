using System;
using System.Drawing;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Tests docking and undocking at all edges and corners with <see cref="WindowSnapEngine"/>.
/// </summary>
public class WindowDockingTests
{
    private const int Width = 2000;
    private const int Height = 1000;

    private readonly FakeTimeProvider _time = new();
    private readonly WindowSnapEngine _engine = new(TestScreens.CreateSingle(Width, Height));
    private readonly WindowGrabState _state;

    public WindowDockingTests()
    {
        _state = new WindowGrabState(_time) { WindowSize = new Size(600, 400) };
    }

    // The columns are: hand position, docked area, and a position that is far enough away to undock the window.
    public static TheoryData<WindowSnapType, Point, Rectangle, Point> Zones => new()
    {
        { WindowSnapType.LeftHalf, new(100, 500), new(0, 0, 1000, 1000), new(321, 500) },
        { WindowSnapType.RightHalf, new(1900, 500), new(1000, 0, 1000, 1000), new(1679, 500) },
        { WindowSnapType.TopHalf, new(1000, 50), new(0, 0, 2000, 500), new(1000, 161) },
        { WindowSnapType.BottomHalf, new(1000, 950), new(0, 500, 2000, 500), new(1000, 839) },
        { WindowSnapType.TopLeftCorner, new(100, 50), new(0, 0, 1000, 500), new(321, 50) },
        { WindowSnapType.TopLeftCorner, new(100, 50), new(0, 0, 1000, 500), new(100, 161) },
        { WindowSnapType.TopRightCorner, new(1900, 50), new(1000, 0, 1000, 500), new(1679, 50) },
        { WindowSnapType.TopRightCorner, new(1900, 50), new(1000, 0, 1000, 500), new(1900, 161) },
        { WindowSnapType.BottomLeftCorner, new(100, 950), new(0, 500, 1000, 500), new(321, 950) },
        { WindowSnapType.BottomLeftCorner, new(100, 950), new(0, 500, 1000, 500), new(100, 839) },
        { WindowSnapType.BottomRightCorner, new(1900, 950), new(1000, 500, 1000, 500), new(1679, 950) },
        { WindowSnapType.BottomRightCorner, new(1900, 950), new(1000, 500, 1000, 500), new(1900, 839) }
    };

    [Theory]
    [MemberData(nameof(Zones))]
    public void EveryZone_DocksAndUndocks(WindowSnapType zone, Point hand, Rectangle area, Point away)
    {
        MoveHand(hand);
        Assert.Equal(zone, _state.ActiveSnap);
        Assert.Equal(area, _state.SnapBounds);

        // The window stays docked at first, even if the hand moves away
        _time.Advance(WindowGrabState.SnapLockDuration - TimeSpan.FromMilliseconds(1));
        Assert.Null(MoveHand(away));
        Assert.Equal(zone, _state.ActiveSnap);

        // One pixel closer to the edge is not far enough
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(MoveHand(new Point(Closer(away.X, hand.X), Closer(away.Y, hand.Y))));
        Assert.Equal(zone, _state.ActiveSnap);

        Point? position = MoveHand(away);

        Assert.False(_state.IsSnapped);
        Assert.Equal(new Point(Math.Clamp(away.X - 300, 0, 1400), Math.Clamp(away.Y - 25, 0, 600)), position);
        Assert.Equal(new Rectangle(position!.Value, new Size(600, 400)), _state.InitialWindowBounds);
        Assert.Equal((away.X, away.Y), (_state.InitialHandScreenX, _state.InitialHandScreenY));
    }

    [Theory]
    [InlineData(1000, 500)]
    [InlineData(101, 51)]
    [InlineData(1899, 949)]
    public void AwayFromTheEdges_NothingIsDocked(int x, int y)
    {
        Assert.Null(MoveHand(new Point(x, y)));
        Assert.False(_state.IsSnapped);
    }

    // A wide window can also reach the edge when the hand is further away.
    [Theory]
    [InlineData(100, 500, WindowSnapType.LeftHalf)]
    [InlineData(1900, 500, WindowSnapType.RightHalf)]
    [InlineData(1000, 50, WindowSnapType.TopHalf)]
    [InlineData(1000, 950, WindowSnapType.BottomHalf)]
    public void TheCenterOfTheWindow_AlsoDocks(int centerX, int centerY, WindowSnapType expected)
    {
        _engine.Update(_state, new Point(1000, 500), new Rectangle(centerX - 300, centerY - 200, 600, 400));

        Assert.Equal(expected, _state.ActiveSnap);
    }

    [Fact]
    public void WithoutAKnownSize_TheWindowGetsHalfTheScreenSize()
    {
        _state.WindowSize = default;
        MoveHand(new Point(0, 500));
        _time.Advance(WindowGrabState.SnapLockDuration);

        MoveHand(new Point(1000, 500));

        Assert.Equal(new Rectangle(500, 475, 1000, 500), _state.InitialWindowBounds);
    }

    // Windows dock to the monitor below the hand. Monitors to the left have negative coordinates.
    [Theory]
    [InlineData(-1970, 500, WindowSnapType.LeftHalf, -2000, 0, 1000, 1000)]
    [InlineData(-1970, 20, WindowSnapType.TopLeftCorner, -2000, 0, 1000, 500)]
    [InlineData(-500, 990, WindowSnapType.BottomHalf, -2000, 500, 2000, 500)]
    [InlineData(500, 10, WindowSnapType.TopHalf, 0, 0, 2000, 500)]
    [InlineData(1990, 500, WindowSnapType.RightHalf, 1000, 0, 1000, 1000)]
    public void WithTwoMonitors_TheMonitorBelowTheHandIsUsed(
        int x, int y, WindowSnapType zone, int areaX, int areaY, int areaWidth, int areaHeight)
    {
        MoveBetweenTwoMonitors(new Point(x, y));

        Assert.Equal(zone, _state.ActiveSnap);
        Assert.Equal(new Rectangle(areaX, areaY, areaWidth, areaHeight), _state.SnapBounds);
    }

    // Otherwise, a window would dock on its way to the next monitor.
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void WhereTwoMonitorsTouch_NothingIsDocked(int x)
    {
        MoveBetweenTwoMonitors(new Point(x, 500));

        Assert.False(_state.IsSnapped);
    }

    [Fact]
    public void MovingToTheNextMonitor_UndocksTheWindow()
    {
        MoveBetweenTwoMonitors(new Point(-500, 10));
        Assert.Equal(WindowSnapType.TopHalf, _state.ActiveSnap);
        _time.Advance(WindowGrabState.SnapLockDuration);

        Point? position = MoveBetweenTwoMonitors(new Point(10, 10));

        Assert.Equal(new Point(0, 0), position); // The window stays on the monitor below the hand
        Assert.False(_state.IsSnapped);
    }

    private Point? MoveBetweenTwoMonitors(Point hand)
    {
        Rectangle[] monitors = [new(0, 0, Width, Height), new(-Width, 0, Width, Height)];
        WindowSnapEngine engine = new(new ScreenLayout(() => monitors, useAllMonitors: true));

        return engine.Update(_state, hand, new Rectangle(hand.X - 300, 300, 600, 400));
    }

    private static int Closer(int away, int hand)
    {
        return away - Math.Sign(away - hand);
    }

    /// <summary>
    /// Moves the hand, while the center of the window stays in the middle of the screen.
    /// </summary>
    /// <returns>The new position of the window if it was undocked; otherwise, <c>null</c>.</returns>
    private Point? MoveHand(Point hand)
    {
        return _engine.Update(_state, hand, new Rectangle(700, 300, 600, 400));
    }
}
