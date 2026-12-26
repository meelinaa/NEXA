using System;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using Serilog.Events;
using Xunit;

namespace NEXA.Tests.Host.Startup;

/// <summary>
/// Unit tests for <see cref="AppRunner"/>.
/// </summary>
public class AppRunnerTests
{
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void TheExitCode_ShowsWhetherNexaEndedNormally(bool finishedNormally, int expected)
    {
        Assert.Equal(expected, AppRunner.Run(() => finishedNormally));
    }

    [Fact]
    public void WrongStartOptions_AreReportedAndReturnAnErrorCode()
    {
        using LogEntries log = LogEntries.Collect();

        int exitCode = AppRunner.Run(() => CommandLineOptions.Parse(["--cam", "abc"]).ShowDemoObject);

        Assert.Equal(1, exitCode);
        LogEvent entry = Assert.Single(log.All);
        Assert.Equal(LogEventLevel.Fatal, entry.Level);
        Assert.IsType<ArgumentException>(entry.Exception);
    }
}
