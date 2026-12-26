using System;
using System.Collections.Generic;
using NEXA.Domain.Abstractions;
using NEXA.Infrastructure.Adapters.Output;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output;

/// <summary>
/// Tests the zoom of <see cref="Win32KeyboardAdapter"/> without sending real keys to Windows.
/// </summary>
public class Win32KeyboardAdapterTests
{
    private readonly List<string> _events = [];

    [Theory]
    [InlineData(2, "wheel 240")]
    [InlineData(-1, "wheel -120")]
    public void Zoom_PressesCtrl_TurnsTheWheel_AndReleasesCtrl(int steps, string wheel)
    {
        Win32KeyboardAdapter.Zoom(steps, SetControl, Scroll);

        Assert.Equal(["ctrl down", wheel, "ctrl up"], _events);
    }

    // A Ctrl key that stays pressed would turn every later scroll into a zoom
    [Fact]
    public void Zoom_ReleasesCtrl_EvenIfTheWheelFails()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Win32KeyboardAdapter.Zoom(1, SetControl, _ => throw new InvalidOperationException("No input allowed")));

        Assert.Equal(["ctrl down", "ctrl up"], _events);
    }

    [Fact]
    public void Zoom_WithoutSteps_SendsNothing()
    {
        Win32KeyboardAdapter.Zoom(0, SetControl, Scroll);

        Assert.Empty(_events);
    }

    [Fact]
    public void SendKeys_HoldsTheModifiers_WhileTheKeyIsPressed()
    {
        Win32KeyboardAdapter.SendKeys(KeyCombination.Parse("Ctrl+Alt+Right"), SetKey);

        Assert.Equal(["0x11 down", "0x12 down", "0x27 down", "0x27 up", "0x12 up", "0x11 up"], _events);
    }

    // A modifier that stays pressed would change every later key of the user
    [Fact]
    public void SendKeys_ReleasesThePressedModifiers_EvenIfAKeyFails()
    {
        Assert.Throws<InvalidOperationException>(() => Win32KeyboardAdapter.SendKeys(KeyCombination.Parse("Shift+Win+A"), (key, pressed) =>
        {
            if (key == 0x5B && pressed)
            {
                throw new InvalidOperationException("No input allowed");
            }

            SetKey(key, pressed);
        }));

        Assert.Equal(["0x10 down", "0x10 up"], _events);
    }

    private void SetKey(byte key, bool pressed)
    {
        _events.Add($"0x{key:X2} {(pressed ? "down" : "up")}");
    }

    private void SetControl(bool pressed)
    {
        _events.Add(pressed ? "ctrl down" : "ctrl up");
    }

    private void Scroll(int delta)
    {
        _events.Add($"wheel {delta}");
    }
}
