using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Adapters.Input;

/// <summary>
/// Reads the program of the window in front from Windows. It only reads and changes nothing.
/// <para>
/// <b>Fast:</b> The name of the program is only looked up when another window comes to the front.
/// </para>
/// </summary>
public sealed partial class Win32ForegroundApp : IForegroundApp
{
    private IntPtr _window;
    private string? _name;

    /// <inheritdoc />
    public string? ProcessName
    {
        get
        {
            IntPtr window = GetForegroundWindow();
            if (window != _window)
            {
                _window = window;
                _name = window == IntPtr.Zero ? null : GetProcessName(window);
            }

            return _name;
        }
    }

    private static string? GetProcessName(IntPtr window)
    {
        if (GetWindowThreadProcessId(window, out uint processId) == 0 || processId == 0)
        {
            return null;
        }

        try
        {
            using Process process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // The program has just ended, or Windows does not tell its name
            return null;
        }
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
