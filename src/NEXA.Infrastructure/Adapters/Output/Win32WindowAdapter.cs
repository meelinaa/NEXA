using System;
using System.Drawing;
using System.Runtime.InteropServices;
using NEXA.Application.Common;
using NEXA.Domain.Abstractions;
using NEXA.Infrastructure.Adapters.Output.Native;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Finds, moves, resizes and shows the windows of other programs.
/// <para>
/// <b>Why it never waits:</b> Functions such as <c>ShowWindow</c> and <c>BringWindowToTop</c> wait until the other
/// program has made the change. If that program hangs, NEXA would hang too. The functions used here only pass the
/// change on, and the program makes it as soon as it responds again.
/// </para>
/// </summary>
public class Win32WindowAdapter
{
    private const int MaxTextLength = 512; // Longer titles are cut off, and class names are never longer than 256
    private static readonly ILogger Logger = Log.ForContext<Win32WindowAdapter>();

    private IntPtr _lastFailedWindow;

    /// <summary>
    /// Atomically moves and resizes a native OS window in a single system call without altering its Z-order.
    /// </summary>
    /// <param name="hwnd">Native Win32 window handle pointer (HWND).</param>
    /// <param name="area">The new position and size on the desktop.</param>
    public void SetWindowArea(IntPtr hwnd, Rectangle area)
    {
        SetPosition(hwnd, area.X, area.Y, area.Width, area.Height,
            Win32NativeInterop.SWP_NOZORDER | Win32NativeInterop.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Brings the specified native OS window to the top of the Z-order and sets it as the foreground window.
    /// </summary>
    /// <param name="hwnd">Native Win32 window handle pointer (HWND).</param>
    public void BringWindowToForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        SetPosition(hwnd, 0, 0, 0, 0, Win32NativeInterop.SWP_NOMOVE | Win32NativeInterop.SWP_NOSIZE);
        Win32NativeInterop.SetForegroundWindow(hwnd);
    }

    /// <summary>
    /// Maximizes the specified native OS application window to fill the monitor display.
    /// </summary>
    /// <param name="hwnd">Native Win32 window handle pointer (HWND).</param>
    public void MaximizeWindow(IntPtr hwnd)
    {
        Show(hwnd, Win32NativeInterop.SW_MAXIMIZE);
    }

    /// <summary>
    /// Minimizes the specified native OS application window to the taskbar.
    /// </summary>
    /// <param name="hwnd">Native Win32 window handle pointer (HWND).</param>
    public void MinimizeWindow(IntPtr hwnd)
    {
        Show(hwnd, Win32NativeInterop.SW_MINIMIZE);
    }

    /// <summary>
    /// Restores the specified native OS application window to its normal un-maximized dimensions.
    /// </summary>
    /// <param name="hwnd">Native Win32 window handle pointer (HWND).</param>
    public void RestoreWindow(IntPtr hwnd)
    {
        Show(hwnd, Win32NativeInterop.SW_RESTORE);
    }

    /// <summary>
    /// Identifies the top-level application window located at the given desktop screen coordinate.
    /// </summary>
    /// <param name="screenX">Horizontal screen pixel coordinate.</param>
    /// <param name="screenY">Vertical screen pixel coordinate.</param>
    /// <returns>The top-level window handle (HWND), or <see cref="IntPtr.Zero"/> if none is found.</returns>
    public static IntPtr GetWindowAt(int screenX, int screenY)
    {
        Win32NativeInterop.POINT pt = new() { x = screenX, y = screenY };
        IntPtr hwnd = Win32NativeInterop.WindowFromPoint(pt);
        if (hwnd == IntPtr.Zero)
            return IntPtr.Zero;

        // Resolve child control to top-level root window
        IntPtr rootHwnd = Win32NativeInterop.GetAncestor(hwnd, Win32NativeInterop.GA_ROOT);
        if (rootHwnd != IntPtr.Zero)
        {
            hwnd = rootHwnd;
        }

        // Filter system desktop and shell windows
        if (hwnd == Win32NativeInterop.GetDesktopWindow() || hwnd == Win32NativeInterop.GetShellWindow())
        {
            return IntPtr.Zero;
        }

        if (!Win32NativeInterop.IsWindowVisible(hwnd))
        {
            return IntPtr.Zero;
        }

        // Skip Windows Shell and Desktop worker surfaces
        if (GetClassName(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            return IntPtr.Zero;
        }

        // Ignore background utility windows with empty titles
        return GetTitle(hwnd).Length == 0 ? IntPtr.Zero : hwnd;
    }

    /// <summary>
    /// Gets information about a window. For windows of other programs, Windows returns it without waiting.
    /// </summary>
    /// <param name="hwnd">Native Win32 window handle pointer (HWND).</param>
    /// <returns>The information, or <c>null</c> if the window no longer exists. The title only contains characters that
    /// the overlays can show.</returns>
    public static WindowInfo? GetWindowInfo(IntPtr hwnd)
    {
        Win32NativeInterop.WINDOWPLACEMENT placement = new() { length = Marshal.SizeOf<Win32NativeInterop.WINDOWPLACEMENT>() };
        if (!Win32NativeInterop.GetWindowRect(hwnd, out Win32NativeInterop.RECT rect) ||
            !Win32NativeInterop.GetWindowPlacement(hwnd, ref placement))
        {
            return null;
        }

        // The normal position is relative to the work area. It only differs from the desktop position if the taskbar
        // is on the left or at the top, so it is only used when there is no other way.
        bool isMaximized = placement.showCmd == Win32NativeInterop.SW_MAXIMIZE;
        bool isMinimized = placement.showCmd == Win32NativeInterop.SW_SHOWMINIMIZED;
        Rectangle area = GetArea(rect);
        Rectangle restoredArea = isMaximized || isMinimized ? GetArea(placement.rcNormalPosition) : area;

        return new WindowInfo(TextSanitizer.ToSafeAscii(GetTitle(hwnd)), area, restoredArea, isMaximized, isMinimized);
    }

    private static unsafe string GetTitle(IntPtr hwnd)
    {
        char* title = stackalloc char[MaxTextLength];
        return new string(title, 0, Win32NativeInterop.GetWindowText(hwnd, title, MaxTextLength));
    }

    private static unsafe string GetClassName(IntPtr hwnd)
    {
        char* name = stackalloc char[MaxTextLength];
        return new string(name, 0, Win32NativeInterop.GetClassName(hwnd, name, MaxTextLength));
    }

    private static Rectangle GetArea(Win32NativeInterop.RECT rect)
    {
        return new Rectangle(rect.Left, rect.Top, Math.Max(1, rect.Right - rect.Left), Math.Max(1, rect.Bottom - rect.Top));
    }

    // Without SWP_NOZORDER, the window also moves to the top, because the second parameter is HWND_TOP (0)
    private void SetPosition(IntPtr hwnd, int x, int y, int width, int height, uint options)
    {
        if (hwnd != IntPtr.Zero)
        {
            options |= Win32NativeInterop.SWP_ASYNCWINDOWPOS;
            CheckResult(hwnd, Win32NativeInterop.SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, options));
        }
    }

    private void Show(IntPtr hwnd, int command)
    {
        if (hwnd != IntPtr.Zero)
        {
            CheckResult(hwnd, Win32NativeInterop.ShowWindowAsync(hwnd, command));
        }
    }

    // A held window is moved with every frame, so every window is only logged once in a row
    private void CheckResult(IntPtr hwnd, bool wasSuccessful)
    {
        if (!wasSuccessful && hwnd != _lastFailedWindow)
        {
            int error = Marshal.GetLastPInvokeError();
            _lastFailedWindow = hwnd;
            Logger.Warning(
                "A window could not be changed (Windows error {Error}). Error 5 can mean that its program runs as administrator.",
                error);
        }
    }
}
