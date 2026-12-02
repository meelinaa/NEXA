using System;
using System.Collections.Generic;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Profiles;
using Xunit;

namespace NEXA.Domain.Tests.Profiles;

/// <summary>
/// Unit tests for <see cref="KeyCombination"/> and <see cref="AppProfile"/>.
/// </summary>
public class AppProfileTests
{
    [Theory]
    [InlineData("Right", KeyModifiers.None, 0x27)]
    [InlineData("alt+left", KeyModifiers.Alt, 0x25)]
    [InlineData("Ctrl + Plus", KeyModifiers.Control, 0xBB)]
    [InlineData("Ctrl+Shift+Win+Alt+Z", KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Windows | KeyModifiers.Alt, 0x5A)]
    [InlineData("F5", KeyModifiers.None, 0x74)]
    [InlineData("F24", KeyModifiers.None, 0x87)]
    [InlineData("Control+7", KeyModifiers.Control, 0x37)]
    [InlineData("PageDown", KeyModifiers.None, 0x22)]
    [InlineData("Windows+Tab", KeyModifiers.Windows, 0x09)]
    [InlineData("MediaNext", KeyModifiers.None, 0xB0)]
    public void KeyCombinations_AreRead(string text, KeyModifiers modifiers, int key)
    {
        Assert.True(KeyCombination.TryParse(text, out KeyCombination combination));
        Assert.Equal(new KeyCombination(modifiers, (byte)key), combination);
        Assert.Equal(combination, KeyCombination.Parse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ctrl+")]
    [InlineData("+A")]
    [InlineData("Ctrl+Ctrl+A")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Hyper+A")]
    [InlineData("F25")]
    [InlineData("AB")]
    public void InvalidKeys_AreRejected(string? text)
    {
        Assert.False(KeyCombination.TryParse(text, out KeyCombination combination));
        Assert.Equal(default, combination);
    }

    [Fact]
    public void Parse_NamesTheInvalidKey()
    {
        FormatException error = Assert.Throws<FormatException>(() => KeyCombination.Parse("Ctrl+Nothing"));

        Assert.Contains("'Ctrl+Nothing'", error.Message);
    }

    [Theory]
    [InlineData("POWERPNT", "POWERPNT")]
    [InlineData(" powerpnt.exe ", "powerpnt")]
    [InlineData("chrome.EXE", "chrome")]
    [InlineData(null, "")]
    public void TheProgramName_HasNoExe(string? app, string expected)
    {
        Assert.Equal(expected, AppProfile.NormalizeApp(app));
    }

    [Fact]
    public void AProfile_ReplacesActions_AndSwitchesGesturesOff()
    {
        AppProfile profile = new("POWERPNT.exe", ["Scroll"], new Dictionary<string, KeyCombination>
        {
            ["desktopswitch.right"] = KeyCombination.Parse("Right")
        });

        Assert.Equal("POWERPNT", profile.App);
        Assert.Contains("scroll", (IReadOnlySet<string>)profile.Off);
        Assert.True(profile.TryGetKeys(ProfileActions.DesktopRight, out KeyCombination keys));
        Assert.Equal(KeyCombination.Parse("Right"), keys);
        Assert.False(profile.TryGetKeys(ProfileActions.DesktopLeft, out _));
    }

    [Fact]
    public void AnUnknownAction_IsRejected()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() =>
            new AppProfile("chrome", [], new Dictionary<string, KeyCombination> { ["Scroll.Up"] = default }));

        Assert.Contains("'Scroll.Up'", error.Message);
        Assert.Contains(ProfileActions.ZoomIn, error.Message);
    }

    [Fact]
    public void TheDefaultProfile_ChangesNothing()
    {
        Assert.Equal(string.Empty, AppProfile.Default.App);
        Assert.Empty(AppProfile.Default.Off);
        Assert.All(ProfileActions.All, action => Assert.False(AppProfile.Default.TryGetKeys(action, out _)));
        Assert.Equal(6, ProfileActions.All.Count);
    }
}
