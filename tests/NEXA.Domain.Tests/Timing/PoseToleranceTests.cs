using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Timing;
using Xunit;

namespace NEXA.Domain.Tests.Timing;

/// <summary>
/// Unit tests for <see cref="PoseTolerance"/>.
/// </summary>
public class PoseToleranceTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly PoseTolerance _pose;

    public PoseToleranceTests()
    {
        _pose = new PoseTolerance(_time);
    }

    [Fact]
    public void BeforeThePoseIsVisible_ThereIsNoTolerance()
    {
        Assert.False(_pose.Update(false));
    }

    [Fact]
    public void AShortInterruption_IsIgnored()
    {
        Assert.True(_pose.Update(true));

        _time.Advance(PoseTolerance.MaxGap);
        Assert.True(_pose.Update(false));

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(_pose.Update(false));
    }

    [Fact]
    public void AfterAnInterruption_TheTimeStartsAgain()
    {
        _pose.Update(true);
        _time.Advance(PoseTolerance.MaxGap);
        Assert.True(_pose.Update(true));

        _time.Advance(PoseTolerance.MaxGap);

        Assert.True(_pose.Update(false));
    }

    [Fact]
    public void AfterAReset_TheNextInterruptionCounts()
    {
        _pose.Update(true);

        _pose.Reset();

        Assert.False(_pose.Update(false));
    }
}
