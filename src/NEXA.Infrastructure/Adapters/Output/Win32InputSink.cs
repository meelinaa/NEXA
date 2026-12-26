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
/// <item><description>Delegates display enumeration to <see cref="Win32MonitorAdapter"/>.</description></item>
/// <item><description>Remembers the window that was held last.</description></item>
/// </list>
/// </para>
/// </summary>
public class Win32InputSink : IInputSink
{
    private readonly Win32WindowAdapter _window = new();

    /// <inheritdoc/>
    public WindowId? LastFocusedWindow { get; set; }

    /// <inheritdoc/>
    public string LastFocusedTitle { get; set; } = string.Empty;

    /// <inheritdoc/>
    public void MoveCursor(int x, int y)
    {
        Win32MouseAdapter.MoveCursor(x, y);
    }

    /// <inheritdoc/>
    public void Click()
    {
        Win32MouseAdapter.Click();
    }

    /// <inheritdoc/>
    public void Scroll(int wheelDelta)
    {
        Win32MouseAdapter.Scroll(wheelDelta);
    }

    /// <inheritdoc/>
    public void SendMediaPlayPause()
    {
        Win32KeyboardAdapter.SendMediaPlayPause();
    }

    /// <inheritdoc/>
    public void LockWorkstation()
    {
        Win32KeyboardAdapter.LockWorkstation();
    }

    /// <inheritdoc/>
    public void SwitchDesktop(bool toTheRight)
    {
        Win32KeyboardAdapter.SwitchDesktop(toTheRight);
    }

    /// <inheritdoc/>
    public void SkipTrack(bool forward)
    {
        Win32KeyboardAdapter.SkipTrack(forward);
    }

    /// <inheritdoc/>
    public void Zoom(int steps)
    {
        Win32KeyboardAdapter.Zoom(steps);
    }

    /// <inheritdoc/>
    public void PressLeftButton()
    {
        Win32MouseAdapter.PressLeftButton();
    }

    /// <inheritdoc/>
    public void ReleaseLeftButton()
    {
        Win32MouseAdapter.ReleaseLeftButton();
    }

    /// <inheritdoc/>
    public void RightClick()
    {
        Win32MouseAdapter.RightClick();
    }

    /// <inheritdoc/>
    public void SendKeys(KeyCombination keys)
    {
        Win32KeyboardAdapter.SendKeys(keys);
    }

    /// <inheritdoc/>
    public void SendUndo()
    {
        Win32KeyboardAdapter.SendUndo();
    }

    /// <inheritdoc/>
    public void SendRedo()
    {
        Win32KeyboardAdapter.SendRedo();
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
        IntPtr handle = Win32WindowAdapter.GetWindowAt(screenX, screenY);
        return handle == IntPtr.Zero ? null : new WindowId(handle);
    }

    /// <inheritdoc/>
    public WindowInfo? GetWindowInfo(WindowId window)
    {
        return Win32WindowAdapter.GetWindowInfo(GetHandle(window));
    }

    /// <inheritdoc/>
    public IReadOnlyList<Rectangle> GetMonitors()
    {
        return Win32MonitorAdapter.GetMonitors();
    }

    private static IntPtr GetHandle(WindowId window)
    {
        return new IntPtr(window.Value);
    }
}
