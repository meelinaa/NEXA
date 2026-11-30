using System.Linq;
using NEXA.Domain.Filter;
using Xunit;

namespace NEXA.Domain.Tests.Filter;

/// <summary>
/// Unit tests for <see cref="OneEuroFilter"/>, which smooths every landmark.
/// </summary>
public class OneEuroFilterTests
{
    private const double FrameTime = 1.0 / 30.0;

    private readonly OneEuroFilter _filter = new(freq: 30, minCutoff: 1.2, beta: 0.05);

    [Theory]
    [InlineData(0)]
    [InlineData(-123.456)]
    [InlineData(1919)]
    public void TheFirstValue_IsNotChanged(double value)
    {
        Assert.Equal(value, _filter.Filter(value, 5));
    }

    [Fact]
    public void ConstantValues_StayTheSame()
    {
        double[] results = [.. Enumerable.Range(0, 100).Select(i => _filter.Filter(640.5, i * FrameTime))];

        Assert.All(results, result => Assert.Equal(640.5, result, 9));
    }

    [Fact]
    public void AfterAJump_TheResultApproachesTheNewValueWithoutOvershooting()
    {
        _filter.Filter(100, 0);

        double[] results = [.. Enumerable.Range(1, 60).Select(i => _filter.Filter(200, i * FrameTime))];

        Assert.InRange(results[0], 100.001, 199);
        Assert.All(results.Zip(results.Skip(1)), pair => Assert.InRange(pair.Second, pair.First, 200));
        Assert.Equal(200, results[^1], 0);
    }

    // This is the idea behind the filter: slow movements are smoothed more, and fast movements have less delay.
    [Fact]
    public void FastMovements_AreSmoothedLess()
    {
        Assert.True(GetShareOfAStep(100) > GetShareOfAStep(1) * 1.5);
    }

    // The old speed must be gone, too. Otherwise, the second value would be smoothed less.
    [Fact]
    public void AfterAReset_TheFilterWorksLikeANewOne()
    {
        OneEuroFilter newFilter = new(freq: 30, minCutoff: 1.2, beta: 0.05);
        _filter.Filter(100, 0);
        _filter.Filter(300, FrameTime);

        _filter.Reset();

        Assert.Equal(900, _filter.Filter(900, 5));
        Assert.Equal(900, newFilter.Filter(900, 5));
        Assert.Equal(newFilter.Filter(910, 5 + FrameTime), _filter.Filter(910, 5 + FrameTime));
    }

    // Without a check, the filter would divide by zero. The result would be NaN, and it would never recover.
    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    public void EqualOrOlderTimes_CountAsOneFrame(double timeDifference)
    {
        OneEuroFilter normal = new(freq: 30, minCutoff: 1.2, beta: 0.05);
        normal.Filter(100, 1);
        _filter.Filter(100, 1);

        Assert.Equal(normal.Filter(200, 1 + FrameTime), _filter.Filter(200, 1 + timeDifference), 6);
    }

    private static double GetShareOfAStep(double step)
    {
        OneEuroFilter filter = new(freq: 30, minCutoff: 1.2, beta: 0.05);
        filter.Filter(0, 0);
        return filter.Filter(step, FrameTime) / step;
    }
}
