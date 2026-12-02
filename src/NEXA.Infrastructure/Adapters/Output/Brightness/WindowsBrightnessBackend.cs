using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;

namespace NEXA.Infrastructure.Adapters.Output.Brightness;

/// <summary>
/// Reads and writes the brightness of the real screens: built-in laptop screens through WMI, external monitors
/// through DDC/CI. Both work without additional packages.
/// <para>
/// <b>Not every screen:</b> Some monitors do not support DDC/CI or have it switched off in their menu. They keep
/// their brightness.
/// </para>
/// </summary>
public sealed class WindowsBrightnessBackend : IBrightnessBackend
{
    private const byte BrightnessCode = 0x10; // The VCP code for the brightness in the DDC/CI standard

    /// <inheritdoc />
    public int? Read()
    {
        return ReadLaptopScreen() ?? ReadMonitors();
    }

    /// <inheritdoc />
    public void Write(int percent)
    {
        WriteLaptopScreen(percent);
        WriteMonitors(percent);
    }

    /// <summary>
    /// Converts percent into the scale of a monitor.
    /// </summary>
    /// <param name="percent">The brightness from 0 to 100 percent.</param>
    /// <param name="maximum">The largest value of the monitor.</param>
    /// <returns>The value for the monitor.</returns>
    internal static uint ToMonitorValue(int percent, uint maximum)
    {
        return (uint)Math.Round(Math.Clamp(percent, 0, 100) * maximum / 100.0);
    }

    /// <summary>
    /// Converts the value of a monitor into percent.
    /// </summary>
    /// <param name="value">The value of the monitor.</param>
    /// <param name="maximum">The largest value of the monitor.</param>
    /// <returns>The brightness from 0 to 100 percent, or <c>null</c> if the monitor reports no maximum.</returns>
    internal static int? ToPercent(uint value, uint maximum)
    {
        return maximum == 0 ? null : (int)Math.Round(Math.Min(value, maximum) * 100.0 / maximum);
    }

    // Some PCs answer with empty entries instead of none, so every access may fail
    private static int? ReadLaptopScreen()
    {
        foreach (dynamic screen in QueryWmi("SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
        {
            try
            {
                return (int)screen.CurrentBrightness;
            }
            catch (Exception ex) when (ex is COMException or RuntimeBinderException or InvalidCastException)
            {
                continue;
            }
        }

        return null;
    }

    private static void WriteLaptopScreen(int percent)
    {
        foreach (dynamic screen in QueryWmi("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
        {
            try
            {
                screen.WmiSetBrightness(1, (byte)Math.Clamp(percent, 0, 100));
            }
            catch (Exception ex) when (ex is COMException or RuntimeBinderException or InvalidCastException)
            {
                continue;
            }
        }
    }

    // Uses the WMI scripting objects of Windows, so that no package is needed. Desktop PCs usually have none of these screens.
    private static List<object> QueryWmi(string query)
    {
        List<object> results = [];
        if (!OperatingSystem.IsWindows())
        {
            return results;
        }

        try
        {
            Type? locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (locatorType == null)
            {
                return results;
            }

            dynamic locator = Activator.CreateInstance(locatorType)!;
            dynamic service = locator.ConnectServer(".", @"root\WMI");
            foreach (object item in (IEnumerable)service.ExecQuery(query))
            {
                results.Add(item);
            }
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException or InvalidCastException)
        {
            // The class does not exist on screens that cannot be dimmed by Windows
        }

        return results;
    }

    private static int? ReadMonitors()
    {
        int? result = null;
        ForEachMonitor(monitor =>
        {
            if (result == null && GetVCPFeatureAndVCPFeatureReply(monitor, BrightnessCode, IntPtr.Zero, out uint value, out uint maximum))
            {
                result = ToPercent(value, maximum);
            }
        });
        return result;
    }

    private static void WriteMonitors(int percent)
    {
        ForEachMonitor(monitor =>
        {
            if (GetVCPFeatureAndVCPFeatureReply(monitor, BrightnessCode, IntPtr.Zero, out _, out uint maximum) && maximum > 0)
            {
                SetVCPFeature(monitor, BrightnessCode, ToMonitorValue(percent, maximum));
            }
        });
    }

    private static void ForEachMonitor(Action<IntPtr> action)
    {
        List<IntPtr> screens = [];
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (screen, _, _, _) =>
        {
            screens.Add(screen);
            return true;
        }, IntPtr.Zero);

        foreach (IntPtr screen in screens)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out uint count) || count == 0)
            {
                continue;
            }

            PhysicalMonitor[] monitors = new PhysicalMonitor[count];
            if (!GetPhysicalMonitorsFromHMONITOR(screen, count, monitors))
            {
                continue;
            }

            try
            {
                foreach (PhysicalMonitor monitor in monitors)
                {
                    action(monitor.Handle);
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
    }

    private delegate bool MonitorCallback(IntPtr screen, IntPtr context, IntPtr area, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr context, IntPtr clip, MonitorCallback callback, IntPtr data);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr screen, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr screen, uint count, [Out] PhysicalMonitor[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint count, PhysicalMonitor[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, IntPtr type, out uint value, out uint maximum);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);
}
