using System;
using System.Collections.Generic;
using System.Drawing;
using NEXA.Domain.Abstractions;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Facade implementing <see cref="IInputSink"/> by delegating input injection, window manipulation, keyboard commands, and display topology to specialized adapters.
/// <para>
/// <b>What it is:</b> Unified entry point for native Windows OS integration adhering to the Facade and Composite patterns.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Delegates cursor movement, clicks, and scrolling to <see cref="Win32MouseAdapter"/>.</description></item>
/// <item><description>Delegates shortcuts, media controls, and security locking to <see cref="Win32KeyboardAdapter"/>.</description></item>
/// <item><description>Delegates window spatial positioning, resizing, and hit-testing to <see cref="Win32WindowAdapter"/>.</description></item>
/// <item><description>Delegates display enumeration and multi-monitor translocation to <see cref="Win32MonitorAdapter"/>.</description></item>
/// <item><description>Remembers the window that was held last.</description></item>
/// </list>
/// </para>
/// </summary>
public class Win32InputSink : IInputSink
{
    private readonly Win32MouseAdapter _mouse;
    private readonly Win32KeyboardAdapter _keyboard;
    private readonly Win32WindowAdapter _window;
    private readonly Win32MonitorAdapter _monitor;

    /// <inheritdoc/>
    public WindowId? LastFocusedWindow { get; set; }

    /// <inheritdoc/>
    public string LastFocusedTitle { get; set; } = string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32InputSink"/> facade class.
    /// </summary>
    /// <param name="mouse">Optional custom mouse adapter.</param>
    /// <param name="keyboard">Optional custom keyboard adapter.</param>
    /// <param name="window">Optional custom window adapter.</param>
    /// <param name="monitor">Optional custom monitor adapter.</param>
    public Win32InputSink(
        Win32MouseAdapter? mouse = null,
        Win32KeyboardAdapter? keyboard = null,
        Win32WindowAdapter? window = null,
        Win32MonitorAdapter? monitor = null)
    {
        _mouse = mouse ?? new Win32MouseAdapter();
        _keyboard = keyboard ?? new Win32KeyboardAdapter();
        _window = window ?? new Win32WindowAdapter();
        _monitor = monitor ?? new Win32MonitorAdapter();
    }

    /// <inheritdoc/>
    public void MoveCursor(int x, int y)
    {
        _mouse.MoveCursor(x, y);
    }

    /// <inheritdoc/>
    public void Click()
    {
        _mouse.Click();
    }

    /// <inheritdoc/>
    public void Scroll(int wheelDelta)
    {
        _mouse.Scroll(wheelDelta);
    }

    /// <inheritdoc/>
    public void SendMediaPlayPause()
    {
        _keyboard.SendMediaPlayPause();
    }

    /// <inheritdoc/>
    public void LockWorkstation()
    {
        _keyboard.LockWorkstation();
    }

    /// <inheritdoc/>
    public void SendUndo()
    {
        _keyboard.SendUndo();
    }

    /// <inheritdoc/>
    public void SendRedo()
    {
        _keyboard.SendRedo();
    }

    /// <inheritdoc/>
    public void SetWindowArea(WindowId window, Rectangle area)
    {
        _window.SetWindowArea(GetHandle(window), area);
    }

    /// <inheritdoc/>
    public void BringWindowToForeground(WindowId window)
    {
        _window.BringWindowToForeground(GetHandle(window));
    }

    /// <inheritdoc/>
    public void MaximizeWindow(WindowId window)
    {
        _window.MaximizeWindow(GetHandle(window));
    }

    /// <inheritdoc/>
    public void MinimizeWindow(WindowId window)
    {
        _window.MinimizeWindow(GetHandle(window));
    }

    /// <inheritdoc/>
    public void RestoreWindow(WindowId window)
    {
        _window.RestoreWindow(GetHandle(window));
    }

    /// <inheritdoc/>
    public WindowId? GetWindowAt(int screenX, int screenY)
    {
        IntPtr handle = _window.GetWindowAt(screenX, screenY);
        return handle == IntPtr.Zero ? null : new WindowId(handle);
    }

    /// <inheritdoc/>
    public string? GetWindowTitle(WindowId window)
    {
        return _window.GetWindowTitle(GetHandle(window));
    }

    /// <inheritdoc/>
    public (int width, int height) GetScreenResolution()
    {
        return _monitor.GetScreenResolution();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Rectangle> GetMonitors()
    {
        return _monitor.GetMonitors();
    }

    /// <inheritdoc/>
    public bool MoveWindowToAdjacentMonitor(WindowId window, bool moveRight)
    {
        return _monitor.MoveWindowToAdjacentMonitor(GetHandle(window), moveRight, _window);
    }

    private static IntPtr GetHandle(WindowId window)
    {
        return (IntPtr)window.Value;
    }
}
