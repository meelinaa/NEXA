using System.Collections.Generic;
using System.Drawing;

namespace NEXA.Domain.Abstractions;

/// <summary>
/// Output abstraction contract for injecting synthesized mouse, keyboard, window, and monitor actions into the operating system.
/// <para>
/// <b>What it is:</b> The unified abstraction decoupling NEXA domain interaction controllers from low-level OS platform API interop.
/// </para>
/// </summary>
public interface IInputSink
{
    /// <summary>
    /// Repositions the hardware mouse cursor to the specified absolute desktop pixel coordinates.
    /// </summary>
    void MoveCursor(int x, int y);

    /// <summary>
    /// Dispatches a synthetic left mouse button down and up event at the current pointer position.
    /// </summary>
    void Click();

    /// <summary>
    /// Simulates physical vertical mouse wheel scrolling.
    /// </summary>
    void Scroll(int wheelDelta);

    /// <summary>
    /// Immediately triggers the standard Windows Workstation Lock (equivalent to Win+L).
    /// </summary>
    void LockWorkstation();

    /// <summary>
    /// Simulates the standard Windows Media Play/Pause keyboard hotkey.
    /// </summary>
    void SendMediaPlayPause();

    /// <summary>
    /// Dispatches synthetic Undo keyboard shortcut (Ctrl+Z).
    /// </summary>
    void SendUndo();

    /// <summary>
    /// Dispatches synthetic Redo keyboard shortcut (Ctrl+Y).
    /// </summary>
    void SendRedo();

    /// <summary>
    /// Shows the next virtual desktop on the left or on the right (Windows key, Ctrl and an arrow key).
    /// </summary>
    /// <param name="toTheRight">Whether to show the desktop on the right.</param>
    void SwitchDesktop(bool toTheRight);

    /// <summary>
    /// Plays the next or the previous title with the media keys.
    /// </summary>
    /// <param name="forward">Whether to play the next title.</param>
    void SkipTrack(bool forward);

    /// <summary>
    /// Zooms in or out with Ctrl and the mouse wheel. Ctrl is always released again, also after an error.
    /// </summary>
    /// <param name="steps">The zoom steps. Positive values zoom in.</param>
    void Zoom(int steps);

    /// <summary>
    /// Presses the left mouse button and keeps it pressed, for dragging.
    /// </summary>
    void PressLeftButton();

    /// <summary>
    /// Releases the left mouse button. Releasing a button that is not pressed does no harm.
    /// </summary>
    void ReleaseLeftButton();

    /// <summary>
    /// Clicks with the right mouse button.
    /// </summary>
    void RightClick();

    /// <summary>
    /// Presses a key together with its modifiers and releases all of them again.
    /// </summary>
    /// <param name="keys">The key and the modifiers.</param>
    void SendKeys(KeyCombination keys);

    /// <summary>
    /// Sets the position and size of a window in a single operation. A maximized window must be restored first.
    /// </summary>
    void SetWindowArea(WindowId window, Rectangle area);

    /// <summary>
    /// Brings a window to the foreground and activates it.
    /// </summary>
    void BringWindowToForeground(WindowId window);

    /// <summary>
    /// Maximizes a window.
    /// </summary>
    void MaximizeWindow(WindowId window);

    /// <summary>
    /// Minimizes a window to the taskbar.
    /// </summary>
    void MinimizeWindow(WindowId window);

    /// <summary>
    /// Restores a maximized or minimized window back to its normal floating state.
    /// </summary>
    void RestoreWindow(WindowId window);

    /// <summary>
    /// Finds the window at the specified desktop position.
    /// </summary>
    /// <returns>The window, or <c>null</c> if there is no suitable window.</returns>
    WindowId? GetWindowAt(int screenX, int screenY);

    /// <summary>
    /// Gets information about a window.
    /// </summary>
    /// <returns>The information, or <c>null</c> if the window no longer exists.</returns>
    WindowInfo? GetWindowInfo(WindowId window);

    /// <summary>
    /// Gets or sets the window that was held last, or <c>null</c> if no window has been held yet.
    /// </summary>
    WindowId? LastFocusedWindow { get; set; }

    /// <summary>
    /// Gets or sets the title of the window that was held last.
    /// </summary>
    string LastFocusedTitle { get; set; }

    /// <summary>
    /// Gets the areas of all monitors on the desktop. The primary monitor starts at 0/0.
    /// </summary>
    IReadOnlyList<Rectangle> GetMonitors();
}
