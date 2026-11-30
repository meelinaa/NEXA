using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using NEXA.Infrastructure.Adapters.Output.Native;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Finds the monitors that are connected to the PC.
/// <para>
/// <b>What it is:</b> Dedicated display adapter wrapping <c>EnumDisplayMonitors</c> and <c>GetMonitorInfo</c>.
/// </para>
/// </summary>
public static class Win32MonitorAdapter
{
    /// <summary>
    /// Enumerates the desktop pixel bounds of all active physical and virtual display monitors.
    /// </summary>
    /// <returns>A list of bounding rectangles in virtual desktop screen space. The primary monitor starts at 0/0.</returns>
    public static List<Rectangle> GetMonitors()
    {
        List<Rectangle> monitors = new();

        Win32NativeInterop.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref Win32NativeInterop.RECT rc, IntPtr data) =>
        {
            Win32NativeInterop.MONITORINFO mi = new();
            mi.cbSize = Marshal.SizeOf<Win32NativeInterop.MONITORINFO>();
            if (Win32NativeInterop.GetMonitorInfo(hMon, ref mi))
            {
                int w = Math.Max(1, mi.rcMonitor.Right - mi.rcMonitor.Left);
                int h = Math.Max(1, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
                monitors.Add(new Rectangle(mi.rcMonitor.Left, mi.rcMonitor.Top, w, h));
            }
            return true;
        }, IntPtr.Zero);

        return monitors;
    }
}
