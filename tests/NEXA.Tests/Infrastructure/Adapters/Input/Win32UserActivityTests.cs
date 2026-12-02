using System;
using NEXA.Infrastructure.Adapters.Input;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Input;

/// <summary>
/// Tests <see cref="Win32UserActivity"/>, which reads the time of the last input from Windows.
/// </summary>
public class Win32UserActivityTests
{
    [Theory]
    [InlineData(5_000u, 2_000u, 3_000)]
    [InlineData(2_000u, 2_000u, 0)]
    [InlineData(1_000u, uint.MaxValue - 999u, 2_000)] // After 49.7 days, the milliseconds start at 0 again
    public void TheIdleTime_IsTheTimeSinceTheLastInput(uint now, uint lastInput, int expectedMilliseconds)
    {
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), Win32UserActivity.GetIdleTime(now, lastInput));
    }

    // Reading the program in front changes nothing in Windows, so the test can use the real functions
    [Fact]
    public void TheProgramInFront_CanBeRead()
    {
        Win32ForegroundApp foreground = new();

        // The user may switch windows at any time, so only the form of the answer is checked
        string? name = foreground.ProcessName;

        Assert.True(name == null || name.Length > 0);
    }

    // Reading the time changes nothing in Windows, so the test can use the real function
    [Fact]
    public void TheRealIdleTime_CanBeRead()
    {
        TimeSpan idle = new Win32UserActivity().IdleTime;

        Assert.InRange(idle, TimeSpan.Zero, TimeSpan.FromDays(50));
    }
}
