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
    /// Sets the position and size of a window in a single operation.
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
    /// Gets the title of a window.
    /// </summary>
    /// <returns>The title, or <c>null</c> if the window no longer exists.</returns>
    string? GetWindowTitle(WindowId window);

    /// <summary>
    /// Gets or sets the window that was held last, or <c>null</c> if no window has been held yet.
    /// </summary>
    WindowId? LastFocusedWindow { get; set; }

    /// <summary>
    /// Gets or sets the title of the window that was held last.
    /// </summary>
    string LastFocusedTitle { get; set; }

    /// <summary>
    /// Gets the primary screen resolution (width, height) in pixels.
    /// </summary>
    (int width, int height) GetScreenResolution();

    /// <summary>
    /// Gets the areas of all monitors on the desktop.
    /// </summary>
    IReadOnlyList<Rectangle> GetMonitors();

    /// <summary>
    /// Relocates a window to an adjacent monitor to the right or left.
    /// </summary>
    bool MoveWindowToAdjacentMonitor(WindowId window, bool moveRight);
}
