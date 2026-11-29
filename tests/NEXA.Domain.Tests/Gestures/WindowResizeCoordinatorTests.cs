using System;
using System.Drawing;
using NEXA.Domain.Abstractions;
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
    private readonly WindowResizeCoordinator _coordinator = new(1920, 1080);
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

    // If the screen size is unknown, Full HD is used.
    [Fact]
    public void TheScreenSize_ComesFromWindowsOrTheDefault()
    {
        WindowResizeCoordinator[] coordinators =
        [
            new(new FakeInputSink()), // 1920 x 1080
            new((IInputSink?)null),
            new(0, 0)
        ];

        foreach (WindowResizeCoordinator coordinator in coordinators)
        {
            Assert.Equal(new Rectangle(1120, 480, 800, 600), coordinator.Update(_state, null, 9999, 9999));
        }
    }
}
