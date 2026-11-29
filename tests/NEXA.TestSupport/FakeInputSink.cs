using System.Collections.Generic;
using System.Drawing;
using NEXA.Domain.Abstractions;

namespace NEXA.TestSupport;

/// <summary>
/// In-memory test double for <see cref="IInputSink"/> simulating OS input injection, window management, and monitor queries without Win32 P/Invoke dependencies.
/// </summary>
public class FakeInputSink : IInputSink
{
    public int CursorX { get; private set; } = 0;
    public int CursorY { get; private set; } = 0;
    public int CursorMoveCount { get; private set; } = 0;
    public int ClickCount { get; private set; } = 0;
    public int MonitorMoveCount { get; private set; } = 0;
    public bool LastMonitorMoveWasRight { get; private set; }

    /// <summary>
    /// The window that <see cref="GetWindowAt"/> finds at every position. By default, this is the last focused window.
    /// </summary>
    public WindowId? WindowAtEveryPosition { get; set; }

    public int TotalScrollDelta { get; private set; } = 0;
    public bool IsWorkstationLocked { get; private set; } = false;
    public int MediaPlayPauseCount { get; private set; } = 0;
    public int UndoCount { get; private set; } = 0;
    public int RedoCount { get; private set; } = 0;

    public WindowId? LastFocusedWindow { get; set; } = new WindowId(0x1000);
    public string LastFocusedTitle { get; set; } = "Test Window";

    public int ScreenWidth { get; set; } = 1920;
    public int ScreenHeight { get; set; } = 1080;

    public List<Rectangle> Monitors { get; set; } = new()
    {
        new Rectangle(0, 0, 1920, 1080),
        new Rectangle(1920, 0, 1920, 1080)
    };

    public Dictionary<WindowId, (Rectangle Bounds, string Title)> Windows { get; } = new()
    {
        [new WindowId(0x1000)] = (new Rectangle(100, 100, 800, 600), "Test Window")
    };

    public void MoveCursor(int x, int y)
    {
        CursorX = x;
        CursorY = y;
        CursorMoveCount++;
    }

    public void Click()
    {
        ClickCount++;
    }

    public void Scroll(int wheelDelta)
    {
        TotalScrollDelta += wheelDelta;
    }

    public void LockWorkstation()
    {
        IsWorkstationLocked = true;
    }

    public void SendMediaPlayPause()
    {
        MediaPlayPauseCount++;
    }

    public void SendUndo()
    {
        UndoCount++;
    }

    public void SendRedo()
    {
        RedoCount++;
    }

    public void SetWindowArea(WindowId window, Rectangle area)
    {
        Windows[window] = (area, GetWindowTitle(window) ?? "New window");
    }

    public void BringWindowToForeground(WindowId window)
    {
        LastFocusedWindow = window;
        LastFocusedTitle = GetWindowTitle(window) ?? LastFocusedTitle;
    }

    public void MaximizeWindow(WindowId window)
    {
        SetWindowArea(window, new Rectangle(0, 0, ScreenWidth, ScreenHeight));
    }

    public void MinimizeWindow(WindowId window)
    {
        SetWindowArea(window, new Rectangle(-32000, -32000, 0, 0));
    }

    public void RestoreWindow(WindowId window)
    {
        SetWindowArea(window, new Rectangle(100, 100, 800, 600));
    }

    public WindowId? GetWindowAt(int screenX, int screenY)
    {
        return WindowAtEveryPosition ?? LastFocusedWindow;
    }

    public string? GetWindowTitle(WindowId window)
    {
        return Windows.TryGetValue(window, out (Rectangle Bounds, string Title) existing) ? existing.Title : null;
    }

    public (int width, int height) GetScreenResolution()
    {
        return (ScreenWidth, ScreenHeight);
    }

    public IReadOnlyList<Rectangle> GetMonitors()
    {
        return Monitors;
    }

    public bool MoveWindowToAdjacentMonitor(WindowId window, bool moveRight)
    {
        MonitorMoveCount++;
        LastMonitorMoveWasRight = moveRight;
        return true;
    }
}
