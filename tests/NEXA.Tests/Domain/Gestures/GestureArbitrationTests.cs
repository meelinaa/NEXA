using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Arbitration;
using Xunit;

namespace NEXA.Tests.Domain.Gestures;

/// <summary>
/// Unit tests for <see cref="GestureArbitrator"/>, which stores the gesture that is in progress.
/// </summary>
public class GestureArbitrationTests
{
    private readonly GestureArbitrator _arbitrator = new();

    [Fact]
    public void GestureArbitrator_BasicLockingAndRelease_WorksExclusively()
    {
        Assert.Null(_arbitrator.ActiveGesture);
        Assert.True(_arbitrator.CanExecute("WindowGrab"));
        Assert.True(_arbitrator.CanExecute("HearNoEvil"));

        // 1. Acquire lock for WindowGrab
        Assert.True(_arbitrator.TryAcquire("WindowGrab"));
        Assert.Equal("WindowGrab", _arbitrator.ActiveGesture);

        // 2. Competing gestures must be blocked
        Assert.True(_arbitrator.CanExecute("WindowGrab"));
        Assert.False(_arbitrator.CanExecute("Volume"));
        Assert.False(_arbitrator.TryAcquire("Volume"));
        Assert.Equal("WindowGrab", _arbitrator.ActiveGesture);

        // 3. Release lock
        _arbitrator.Release("WindowGrab");
        Assert.Null(_arbitrator.ActiveGesture);

        // 4. Other gesture can now acquire
        Assert.True(_arbitrator.TryAcquire("Volume"));
        Assert.Equal("Volume", _arbitrator.ActiveGesture);
    }

    [Theory]
    [InlineData(GesturePriority.OneHand, GesturePriority.OneHand, false)]
    [InlineData(GesturePriority.OneHand, GesturePriority.Pointer, true)]
    [InlineData(GesturePriority.OneHand, GesturePriority.TwoHands, true)]
    [InlineData(GesturePriority.Pointer, GesturePriority.OneHand, false)]
    [InlineData(GesturePriority.Pointer, GesturePriority.TwoHands, true)]
    [InlineData(GesturePriority.TwoHands, GesturePriority.Pointer, false)]
    [InlineData(GesturePriority.TwoHands, GesturePriority.TwoHands, false)]
    [InlineData(GesturePriority.Exclusive, GesturePriority.TwoHands, false)]
    public void OnlyAHigherPriority_CanInterrupt(GesturePriority active, GesturePriority next, bool expected)
    {
        _arbitrator.TryAcquire("Active", active);

        Assert.Equal(expected, _arbitrator.CanExecute("Next", next));
        Assert.Equal(expected, _arbitrator.TryAcquire("Next", next));
        Assert.Equal(expected ? "Next" : "Active", _arbitrator.ActiveGesture);
    }

    // A window only gets the highest priority once it is held.
    [Fact]
    public void ActiveGesture_CanRaiseItsOwnPriority()
    {
        _arbitrator.TryAcquire("WindowGrab", GesturePriority.OneHand);
        _arbitrator.TryAcquire("WindowGrab", GesturePriority.Exclusive);

        Assert.False(_arbitrator.CanExecute("TwoHand", GesturePriority.TwoHands));
    }

    [Fact]
    public void Release_ByAnotherGesture_KeepsTheLock()
    {
        _arbitrator.TryAcquire("Volume");

        _arbitrator.Release("Scroll");

        Assert.Equal("Volume", _arbitrator.ActiveGesture);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void WithoutAName_NothingIsAllowed(string? name)
    {
        Assert.False(_arbitrator.CanExecute(name!, GesturePriority.Exclusive));
        Assert.False(_arbitrator.TryAcquire(name!, GesturePriority.Exclusive));
        Assert.Null(_arbitrator.ActiveGesture);
    }

    [Fact]
    public void Reset_RemovesTheLock()
    {
        _arbitrator.TryAcquire("WindowGrab", GesturePriority.Exclusive);

        _arbitrator.Reset();

        Assert.Null(_arbitrator.ActiveGesture);
        Assert.True(_arbitrator.CanExecute("Scroll"));
    }
}
