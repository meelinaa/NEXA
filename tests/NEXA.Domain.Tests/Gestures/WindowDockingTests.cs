using System;
using System.Drawing;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.WindowGrab;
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
    private readonly WindowSnapEngine _engine = new(Width, Height);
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
        _engine.ProcessSnapping(_state, 1000, 500, centerX - 300, centerY - 200, 600, 400, out _, out _, out _);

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
        _engine.ProcessSnapping(_state, hand.X, hand.Y, 700, 300, 600, 400, out bool isUndocked, out int x, out int y);
        return isUndocked ? new Point(x, y) : null;
    }
}
