using System;
using System.Runtime.InteropServices;
using NEXA.Infrastructure.Adapters.Output.Native;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Specialized adapter responsible for hardware mouse cursor positioning, discrete clicking, and wheel scrolling.
/// <para>
/// <b>What it is:</b> Dedicated mouse input injector using Win32 <c>SetCursorPos</c> and <c>SendInput</c>.
/// </para>
/// </summary>
public static class Win32MouseAdapter
{
    private static readonly ILogger Logger = Log.ForContext(typeof(Win32MouseAdapter));

    /// <summary>
    /// Sets the physical desktop mouse cursor position.
    /// </summary>
    /// <param name="x">Horizontal monitor pixel coordinate.</param>
    /// <param name="y">Vertical monitor pixel coordinate.</param>
    public static void MoveCursor(int x, int y)
    {
        Win32NativeInterop.SetCursorPos(x, y);
    }

    /// <summary>
    /// Simulates a discrete left mouse button down followed immediately by left mouse button up.
    /// </summary>
    public static void Click()
    {
        Send(
            new Win32NativeInterop.MOUSEINPUT { dwFlags = Win32NativeInterop.MOUSEEVENTF_LEFTDOWN },
            new Win32NativeInterop.MOUSEINPUT { dwFlags = Win32NativeInterop.MOUSEEVENTF_LEFTUP });
    }

    /// <summary>
    /// Presses the left mouse button and keeps it pressed.
    /// </summary>
    public static void PressLeftButton()
    {
        Send(new Win32NativeInterop.MOUSEINPUT { dwFlags = Win32NativeInterop.MOUSEEVENTF_LEFTDOWN });
    }

    /// <summary>
    /// Releases the left mouse button.
    /// </summary>
    public static void ReleaseLeftButton()
    {
        Send(new Win32NativeInterop.MOUSEINPUT { dwFlags = Win32NativeInterop.MOUSEEVENTF_LEFTUP });
    }

    /// <summary>
    /// Clicks with the right mouse button.
    /// </summary>
    public static void RightClick()
    {
        Send(
            new Win32NativeInterop.MOUSEINPUT { dwFlags = Win32NativeInterop.MOUSEEVENTF_RIGHTDOWN },
            new Win32NativeInterop.MOUSEINPUT { dwFlags = Win32NativeInterop.MOUSEEVENTF_RIGHTUP });
    }

    /// <summary>
    /// Injects a mouse wheel scroll event into the operating system.
    /// </summary>
    /// <param name="wheelDelta">Signed integer magnitude of scroll rotation (standard notch is 120; positive = UP, negative = DOWN).</param>
    public static void Scroll(int wheelDelta)
    {
        Send(new Win32NativeInterop.MOUSEINPUT
        {
            dwFlags = Win32NativeInterop.MOUSEEVENTF_WHEEL,
            mouseData = unchecked((uint)wheelDelta)
        });
    }

    private static void Send(params Win32NativeInterop.MOUSEINPUT[] events)
    {
        Win32NativeInterop.INPUT[] inputs = Array.ConvertAll(
            events,
            input => new Win32NativeInterop.INPUT { type = Win32NativeInterop.INPUT_MOUSE, mi = input });
        uint accepted = Win32NativeInterop.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32NativeInterop.INPUT>());

        if (accepted != inputs.Length)
        {
            Logger.Warning("Windows only accepted {Accepted} of {Count} mouse events", accepted, inputs.Length);
        }
    }
}
