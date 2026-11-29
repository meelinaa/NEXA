using NEXA.Application.Common;
using Xunit;

namespace NEXA.Tests.Application.Common;

/// <summary>
/// Unit tests for <see cref="TextSanitizer"/>, because OpenCV can only draw ASCII characters.
/// </summary>
public class TextSanitizerTests
{
    [Theory]
    [InlineData("Ärger Öl Übung", "Aerger Oel Uebung")]
    [InlineData("ärger öl übung Straße", "aerger oel uebung Strasse")]
    [InlineData("42° – „Text“", "42 deg - \"Text\"")]
    [InlineData("Zeile 1\nZeile 2", "Zeile 1 Zeile 2")]
    [InlineData("Fenster 窓", "Fenster ?")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ToSafeAscii_ReplacesSpecialCharacters(string? input, string expected)
    {
        Assert.Equal(expected, TextSanitizer.ToSafeAscii(input));
    }
}
