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

        Assert.Null(options.CameraIndex);
        Assert.Null(options.StreamUrl);
        Assert.False(options.UseSmartphone);
        Assert.False(options.ShowDemoObject);
    }

    [Theory]
    [InlineData("--cam")]
    [InlineData("--camera")]
    [InlineData("--CAM")]
    public void Parse_ReadsCameraIndex(string name)
    {
        Assert.Equal(2, CommandLineOptions.Parse([name, "2"]).CameraIndex);
    }

    [Theory]
    [InlineData("--phone")]
    [InlineData("--smartphone")]
    [InlineData("--remote")]
    public void Parse_ReadsSmartphoneMode(string name)
    {
        Assert.True(CommandLineOptions.Parse([name]).UseSmartphone);
    }

    [Fact]
    public void Parse_ReadsDemoMode()
    {
        Assert.True(CommandLineOptions.Parse(["--demo"]).ShowDemoObject);
    }

    [Fact]
    public void Parse_KeepsUpperAndLowerCaseOfTheUrl()
    {
        Assert.Equal("http://host/Video?Key=A", CommandLineOptions.Parse(["--url", "http://host/Video?Key=A"]).StreamUrl);
    }

    [Fact]
    public void Parse_ReadsSeveralOptions_AndIgnoresUnknownOnes()
    {
        CommandLineOptions options = CommandLineOptions.Parse(["--unknown", "--cam", "1", "--url", "rtsp://host"]);

        Assert.Equal(1, options.CameraIndex);
        Assert.Equal("rtsp://host", options.StreamUrl);
    }

    [Theory]
    [InlineData("The option --cam needs a value.", "--cam")]
    [InlineData("'abc' is not a valid camera index. Use a number such as 0 or 1.", "--cam", "abc")]
    [InlineData("'-1' is not a valid camera index. Use a number such as 0 or 1.", "--cam", "-1")]
    [InlineData("The option --url needs a value.", "--url")]
    [InlineData("The option --url needs a value.", "--url", "--phone")]
    public void Parse_WithMissingOrInvalidValue_ExplainsTheError(string expectedMessage, params string[] args)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => CommandLineOptions.Parse(args));

        Assert.Equal(expectedMessage, error.Message);
    }
}
