using System;
using NEXA.Startup;
using Xunit;

namespace NEXA.Tests.Host.Startup;

/// <summary>
/// Unit tests for <see cref="CommandLineOptions"/>.
/// </summary>
public class CommandLineOptionsTests
{
    [Fact]
    public void Parse_WithoutArguments_KeepsDefaults()
    {
        CommandLineOptions options = CommandLineOptions.Parse([]);

        Assert.Equal(new Webcam(Index: null), options.Source.Value);
        Assert.False(options.ShowDemoObject);
    }

    // Without start options, NEXA uses this object.
    [Fact]
    public void ANewObject_UsesTheWebcamFromTheSettings()
    {
        Assert.Equal(new Webcam(Index: null), new CommandLineOptions().Source.Value);
    }

    [Theory]
    [InlineData("--cam")]
    [InlineData("--camera")]
    [InlineData("--CAM")]
    public void Parse_ReadsCameraIndex(string name)
    {
        Assert.Equal(new Webcam(2), CommandLineOptions.Parse([name, "2"]).Source.Value);
    }

    [Theory]
    [InlineData("--phone")]
    [InlineData("--smartphone")]
    [InlineData("--remote")]
    public void Parse_ReadsSmartphoneMode(string name)
    {
        Assert.Equal(new PhoneCamera(), CommandLineOptions.Parse([name]).Source.Value);
    }

    [Fact]
    public void Parse_ReadsDemoMode()
    {
        Assert.True(CommandLineOptions.Parse(["--demo"]).ShowDemoObject);
    }

    [Fact]
    public void Parse_KeepsUpperAndLowerCaseOfTheUrl()
    {
        CommandLineOptions options = CommandLineOptions.Parse(["--url", "http://host/Video?Key=A"]);

        Assert.Equal(new NetworkCamera("http://host/Video?Key=A"), options.Source.Value);
    }

    [Fact]
    public void Parse_ReadsSeveralOptions_AndIgnoresUnknownOnes()
    {
        CommandLineOptions options = CommandLineOptions.Parse(["--unknown", "--cam", "1", "--demo"]);

        Assert.Equal(new Webcam(1), options.Source.Value);
        Assert.True(options.ShowDemoObject);
    }

    [Fact]
    public void Parse_ReadsTheOptionsForRecordings()
    {
        CommandLineOptions replay = CommandLineOptions.Parse(["--replay", "movements.jsonl.zst"]);
        CommandLineOptions record = CommandLineOptions.Parse(["--cam", "1", "--record", "new.jsonl.zst"]);

        Assert.Equal(new RecordedMovements("movements.jsonl.zst"), replay.Source.Value);
        Assert.Null(replay.RecordPath);
        Assert.Equal(new Webcam(1), record.Source.Value);
        Assert.Equal("new.jsonl.zst", record.RecordPath);
        Assert.Null(CommandLineOptions.Parse([]).RecordPath);
    }

    // NEXA used to choose one of them without telling the user. Choosing the same source twice is also an error.
    [Theory]
    [InlineData("--cam", "1", "--phone")]
    [InlineData("--phone", "--url", "rtsp://host")]
    [InlineData("--url", "rtsp://host", "--cam", "1")]
    [InlineData("--cam", "0", "--cam", "1")]
    [InlineData("--phone", "--remote")]
    [InlineData("--replay", "movements.jsonl.zst", "--cam", "1")]
    public void Parse_WithSeveralVideoSources_ExplainsTheError(params string[] args)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => CommandLineOptions.Parse(args));

        Assert.Equal("Choose only one video source: --cam, --url, --phone or --replay.", error.Message);
    }

    [Theory]
    [InlineData("The option --cam needs a value.", "--cam")]
    [InlineData("'abc' is not a valid camera index. Use a number such as 0 or 1.", "--cam", "abc")]
    [InlineData("'-1' is not a valid camera index. Use a number such as 0 or 1.", "--cam", "-1")]
    [InlineData("The option --url needs a value.", "--url")]
    [InlineData("The option --url needs a value.", "--url", "--phone")]
    [InlineData("The option --record needs a value.", "--record")]
    [InlineData("The option --replay needs a value.", "--replay", "--demo")]
    [InlineData("Use --record only once.", "--record", "a.jsonl.zst", "--record", "b.jsonl.zst")]
    [InlineData("A replay cannot be recorded. Use either --record or --replay.", "--record", "a.jsonl.zst", "--replay", "b.jsonl.zst")]
    public void Parse_WithMissingOrInvalidValue_ExplainsTheError(string expectedMessage, params string[] args)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => CommandLineOptions.Parse(args));

        Assert.Equal(expectedMessage, error.Message);
    }
}
