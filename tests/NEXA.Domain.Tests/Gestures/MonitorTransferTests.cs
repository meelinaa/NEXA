using System.Drawing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="MonitorTransfer"/>. From left to right, there is a small monitor with negative
/// coordinates, the primary monitor, and a large monitor.
/// </summary>
public class MonitorTransferTests
{
    private static readonly WindowId Window = new(0x1000);
    private static readonly Rectangle Small = new(-1000, 100, 1000, 600);
    private static readonly Rectangle Primary = new(0, 0, 2000, 1200);
    private static readonly Rectangle Large = new(2000, 0, 4000, 2400);

    private readonly FakeInputSink _inputSink = new() { Monitors = [Primary, Large, Small] };

    // After the last monitor, the first one follows.
    [Theory]
    [InlineData(400, MonitorThrowDirection.Right, 2800, 600, 1600, 1200)]
    [InlineData(400, MonitorThrowDirection.Left, -800, 250, 400, 300)]
    [InlineData(-800, MonitorThrowDirection.Right, 400, 100, 1600, 1200)]
    [InlineData(-800, MonitorThrowDirection.Left, 2800, 200, 3200, 2400)]
    [InlineData(2800, MonitorThrowDirection.Right, -800, 175, 320, 240)]
    public void TheWindow_KeepsItsRelativePositionAndSize(
        int startX, MonitorThrowDirection direction, int x, int y, int width, int height)
    {
        _inputSink.LastFocusedWindow = null;
        SetWindow(new Rectangle(startX, startX < 0 ? 150 : 300, 800, 600));

        Assert.True(MonitorTransfer.Move(Window, direction, _inputSink));

        Assert.Equal(new Rectangle(x, y, width, height), _inputSink.Windows[Window].Area);
        Assert.Equal(Window, _inputSink.LastFocusedWindow);
    }

    // Afterwards, the window can be restored to its normal size on the new monitor.
    [Fact]
    public void AMaximizedWindow_IsMaximizedOnTheNewMonitor()
    {
        _inputSink.Windows[Window] = new WindowInfo("Test", Primary, new Rectangle(400, 300, 800, 600), IsMaximized: true);

        Assert.True(MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink));

        WindowInfo expected = new("Test", Large, new Rectangle(2800, 600, 1600, 1200), IsMaximized: true);
        Assert.Equal(expected, _inputSink.Windows[Window]);
    }

    // It was maximized on another monitor than the one with its normal position.
    [Fact]
    public void TheNormalPosition_IsConvertedFromItsOwnMonitor()
    {
        _inputSink.Windows[Window] = new WindowInfo("Test", Primary, new Rectangle(-800, 150, 400, 300), IsMaximized: true);

        Assert.True(MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink));

        WindowInfo expected = new("Test", Large, new Rectangle(2800, 200, 1600, 1200), IsMaximized: true);
        Assert.Equal(expected, _inputSink.Windows[Window]);
    }

    // Windows would restore it at its old position, so it would not have moved at all.
    [Fact]
    public void AMinimizedWindow_IsIgnored()
    {
        _inputSink.MinimizeWindow(Window);
        WindowInfo before = _inputSink.Windows[Window];

        Assert.False(MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink));

        Assert.Equal(before, _inputSink.Windows[Window]);
    }

    // At least 120 pixels of the window stay on the monitor, so that the mouse can reach it.
    [Theory]
    [InlineData(1950, 300, 5880, 600)]
    [InlineData(400, 1190, 2800, 2280)]
    public void AWindowAtTheEdge_StaysReachable(int x, int y, int expectedX, int expectedY)
    {
        SetWindow(new Rectangle(x, y, 10, 10));

        MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink);

        Assert.Equal(new Rectangle(expectedX, expectedY, 320, 240), _inputSink.Windows[Window].Area);
    }

    [Fact]
    public void BetweenTheMonitors_TheClosestOneCounts()
    {
        SetWindow(new Rectangle(-700, 1000, 200, 100)); // Below the small monitor

        MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink);

        Assert.True(Primary.Contains(_inputSink.Windows[Window].Area.Location));
    }

    [Fact]
    public void AVerySmallMonitor_LimitsTheSize()
    {
        _inputSink.Monitors = [Primary, new Rectangle(2000, 0, 200, 100)];
        SetWindow(new Rectangle(0, 0, 2000, 1200));

        MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink);

        Assert.Equal(new Rectangle(2000, 0, 200, 100), _inputSink.Windows[Window].Area);
    }

    [Fact]
    public void WithOnlyOneMonitor_NothingChanges()
    {
        _inputSink.Monitors = [Primary];
        WindowInfo before = _inputSink.Windows[Window];

        Assert.False(MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink));

        Assert.Equal(before, _inputSink.Windows[Window]);
    }

    [Fact]
    public void AClosedWindow_IsIgnored()
    {
        _inputSink.Windows.Clear();

        Assert.False(MonitorTransfer.Move(Window, MonitorThrowDirection.Right, _inputSink));

        Assert.Empty(_inputSink.Windows);
    }

    private void SetWindow(Rectangle area)
    {
        _inputSink.Windows[Window] = new WindowInfo("Test", area, area, IsMaximized: false);
    }
}
