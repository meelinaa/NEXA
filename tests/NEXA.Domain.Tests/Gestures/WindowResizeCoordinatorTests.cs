using System;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="WindowResizeCoordinator"/>.
/// </summary>
public class WindowResizeCoordinatorTests
{
    private readonly WindowResizeCoordinator _coordinator = new(TestScreens.CreateSingle(1920, 1080));
    private readonly WindowGrabState _state = new(TimeProvider.System)
    {
        InitialWindowBounds = new Rectangle(400, 300, 800, 600),
        WindowSize = new Size(800, 600)
    };

    [Fact]
    public void WithoutASecondHand_TheWindowKeepsItsSize()
    {
        Assert.Equal(new Rectangle(500, 350, 800, 600), _coordinator.Update(_state, null, 500, 350));
    }

    // The window is now smaller than at the start, so its position changes by half of the difference.
    [Fact]
    public void AChangedSize_KeepsTheCenterInPlace()
    {
        _state.WindowSize = new Size(600, 500);

        Assert.Equal(new Rectangle(600, 400, 600, 500), _coordinator.Update(_state, null, 500, 350));
    }

    [Theory]
    [InlineData(-300, -300, 0, 0)]
    [InlineData(5000, 5000, 1120, 480)]
    public void TheWindow_StaysOnTheScreen(int targetX, int targetY, int expectedX, int expectedY)
    {
        Assert.Equal(new Rectangle(expectedX, expectedY, 800, 600), _coordinator.Update(_state, null, targetX, targetY));
    }

    [Fact]
    public void AWindowLargerThanTheScreen_StartsAtTheTopLeft()
    {
        _state.InitialWindowBounds = new Rectangle(0, 0, 2500, 1500);
        _state.WindowSize = new Size(2500, 1500);

        Assert.Equal(new Rectangle(0, 0, 2500, 1500), _coordinator.Update(_state, null, 100, 100));
    }

    [Fact]
    public void ADockedWindow_IsNeitherMovedNorResized()
    {
        TrackedHand secondHand = HandPoses.Create(HandPose.L);
        _coordinator.Update(_state, secondHand, 500, 350);
        Assert.True(_coordinator.State.IsActive);

        _state.ActiveSnap = WindowSnapType.LeftHalf;
        _state.SnapBounds = new Rectangle(0, 0, 960, 1080);

        Assert.Equal(_state.SnapBounds, _coordinator.Update(_state, secondHand, 500, 350));
        Assert.False(_coordinator.State.IsActive);
        Assert.Equal(new Size(800, 600), _state.WindowSize);
    }

    [Fact]
    public void Reset_EndsTheResizing()
    {
        _coordinator.Update(_state, HandPoses.Create(HandPose.L), 500, 350);

        _coordinator.Reset();

        Assert.False(_coordinator.State.IsActive);
    }

    [Theory]
    [InlineData(-5000, -1920)]
    [InlineData(-1000, -1000)]
    [InlineData(5000, 1120)]
    public void WithTwoMonitors_TheWindowCanReachBoth(int targetX, int expectedX)
    {
        Rectangle[] monitors = [new(0, 0, 1920, 1080), new(-1920, 0, 1920, 1080)];
        WindowResizeCoordinator coordinator = new(new ScreenLayout(() => monitors, useAllMonitors: true));

        Assert.Equal(expectedX, coordinator.Update(_state, null, targetX, 300).X);
    }

    // The window must not become larger than the monitor it is on.
    [Theory]
    [InlineData(100, 1920, 1080)]
    [InlineData(-900, 1000, 600)]
    public void TheLargestSize_DependsOnTheMonitor(int x, int maxWidth, int maxHeight)
    {
        Rectangle[] monitors = [new(0, 0, 1920, 1080), new(-1000, 0, 1000, 600)];
        WindowResizeCoordinator coordinator = new(new ScreenLayout(() => monitors, useAllMonitors: true));
        TrackedHand hand = HandPoses.Create(HandPose.L);
        coordinator.Update(_state, hand, x, 0);

        hand.SmoothedLandmarks2D[4] = new Vector2(-5000, 0);
        for (int i = 0; i < 60; i++)
        {
            coordinator.Update(_state, hand, x, 0);
        }

        Assert.InRange(_state.WindowSize.Width, maxWidth - 5, maxWidth);
        Assert.InRange(_state.WindowSize.Height, maxHeight - 5, maxHeight);
    }

    // The window used to shrink to the size of the other monitor, even if the second hand did not move.
    [Fact]
    public void ACornerOnASmallerMonitor_DoesNotLimitTheSize()
    {
        Rectangle[] monitors = [new(0, 0, 1920, 1080), new(-500, 0, 500, 400)];
        WindowResizeCoordinator coordinator = new(new ScreenLayout(() => monitors, useAllMonitors: true));
        (_state.CurrentTargetX, _state.CurrentTargetY) = (-100, 100);

        for (int i = 0; i < 60; i++)
        {
            coordinator.Update(_state, HandPoses.Create(HandPose.L), -100, 100);
        }

        Assert.Equal(new Size(800, 600), _state.WindowSize);
    }
}
