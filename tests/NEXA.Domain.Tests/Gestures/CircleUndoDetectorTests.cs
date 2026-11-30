using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.CircleUndo;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="CircleUndoDetector"/> evaluating Peace-sign wrist twist Undo and Redo kinematics.
/// </summary>
public class CircleUndoDetectorTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly CircleUndoDetector _detector;

    public CircleUndoDetectorTests()
    {
        _detector = new CircleUndoDetector(_time);
    }

    [Theory]
    [InlineData(-41, CircleUndoAction.None)]
    [InlineData(-43, CircleUndoAction.Undo)]
    [InlineData(41, CircleUndoAction.None)]
    [InlineData(43, CircleUndoAction.Redo)]
    public void TurningThePeaceSign_TriggersUndoOrRedo(double rotation, CircleUndoAction expected)
    {
        Assert.Equal(CircleUndoAction.None, Update(HandPose.Peace, 0));

        Assert.Equal(expected, Update(HandPose.Peace, rotation));
    }

    // Single frames can be recognized incorrectly.
    [Fact]
    public void AShortInterruption_IsIgnored()
    {
        Update(HandPose.Peace, 0);

        _time.Advance(TimeSpan.FromMilliseconds(100));
        Update(HandPose.HalfClosed, 20);

        Assert.Equal(CircleUndoAction.Redo, Update(HandPose.Peace, 43));
    }

    [Fact]
    public void AfterALongerInterruption_TheGestureStartsOver()
    {
        Update(HandPose.Peace, 0);

        _time.Advance(TimeSpan.FromMilliseconds(200));
        Update(HandPose.HalfClosed, 20);

        Assert.Equal(CircleUndoAction.None, Update(HandPose.Peace, 43));
    }

    private CircleUndoAction Update(HandPose pose, double rotation)
    {
        return _detector.Update(HandPoses.Create(pose, rotation: rotation));
    }
}
