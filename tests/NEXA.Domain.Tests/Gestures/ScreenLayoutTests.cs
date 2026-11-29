using System;
using System.Collections.Generic;
using System.Drawing;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="ScreenLayout"/>. The second monitor is to the left of the primary one, and smaller.
/// </summary>
public class ScreenLayoutTests
{
    private static readonly Rectangle Left = new(-1280, 100, 1280, 800);
    private static readonly Rectangle Primary = new(0, 0, 1920, 1080);

    private readonly FakeTimeProvider _time = new();
    private readonly List<Rectangle> _monitors = [Left, Primary];
    private int _readCount;

    [Fact]
    public void ByDefault_OnlyThePrimaryMonitorIsUsed()
    {
        ScreenLayout screens = Create(useAllMonitors: false);

        Assert.Equal(Primary, screens.Area);
        Assert.False(screens.Contains(new Point(-1, 500)));
        Assert.Equal(Primary, screens.GetMonitorAt(new Point(-500, 500)));
    }

    [Fact]
    public void AllMonitors_CanBeUsed()
    {
        ScreenLayout screens = Create(useAllMonitors: true);

        Assert.Equal(new Rectangle(-1280, 0, 3200, 1080), screens.Area);
        Assert.Equal(Left, screens.GetMonitorAt(new Point(-1, 500)));
        Assert.Equal(Primary, screens.GetMonitorAt(new Point(0, 500)));
    }

    // The area around all monitors also contains the parts above and below the smaller monitor.
    [Theory]
    [InlineData(-640, 99, false)]
    [InlineData(-640, 100, true)]
    [InlineData(-640, 899, true)]
    [InlineData(-640, 900, false)]
    [InlineData(-1281, 500, false)]
    [InlineData(-1280, 500, true)]
    [InlineData(1919, 1079, true)]
    [InlineData(1920, 500, false)]
    public void Contains_OnlyIncludesRealMonitors(int x, int y, bool expected)
    {
        Assert.Equal(expected, Create(useAllMonitors: true).Contains(new Point(x, y)));
    }

    [Theory]
    [InlineData(-640, 50, true)]   // Above the left monitor
    [InlineData(-640, 1000, true)] // Below the left monitor
    [InlineData(-20, 1079, false)] // Closer to the primary monitor
    [InlineData(5000, 5000, false)]
    public void BetweenTheMonitors_TheClosestOneIsUsed(int x, int y, bool isLeft)
    {
        Assert.Equal(isLeft ? Left : Primary, Create(useAllMonitors: true).GetMonitorAt(new Point(x, y)));
    }

    [Fact]
    public void ANewMonitor_IsNoticedAfterAWhile()
    {
        ScreenLayout screens = Create(useAllMonitors: true);
        Assert.Equal(-1280, screens.Area.Left);

        _monitors.Remove(Left);
        _time.Advance(ScreenLayout.RefreshInterval);
        Assert.Equal(-1280, screens.Area.Left);
        Assert.Equal(1, _readCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(Primary, screens.Area);
        Assert.Equal(Primary, screens.GetMonitorAt(new Point(-500, 500)));
        Assert.Equal(2, _readCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutAMonitor_FullHdIsUsed(bool useAllMonitors)
    {
        _monitors.Clear();
        _monitors.Add(new Rectangle(0, 0, 0, 1080)); // Invalid

        Assert.Equal(ScreenLayout.DefaultMonitor, Create(useAllMonitors).Area);
    }

    [Fact]
    public void ASingleMonitor_HasTheGivenSize()
    {
        Assert.Equal(new Rectangle(0, 0, 2560, 1440), ScreenLayout.CreateSingle(2560, 1440).Area);
    }

    private ScreenLayout Create(bool useAllMonitors)
    {
        return new ScreenLayout(
            () =>
            {
                _readCount++;
                return _monitors;
            },
            useAllMonitors,
            _time);
    }
}
