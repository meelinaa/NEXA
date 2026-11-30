using System.Collections.Generic;
using System.Drawing;
using NEXA.Domain.Abstractions;

namespace NEXA.TestSupport;

/// <summary>
/// In-memory test double for <see cref="IInputSink"/> simulating OS input injection, window management, and monitor queries without Win32 P/Invoke dependencies.
/// </summary>
public class FakeInputSink : IInputSink
{
    public int CursorX { get; private set; }
    public int CursorY { get; private set; }
    public int CursorMoveCount { get; private set; }
    public int ClickCount { get; private set; }
    public int MaximizeCount { get; private set; }

    /// <summary>
    /// The window that <see cref="GetWindowAt"/> finds at every position. By default, this is the last focused window.
    /// </summary>
    public WindowId? WindowAtEveryPosition { get; set; }

    public int TotalScrollDelta { get; private set; }
    public bool IsWorkstationLocked { get; private set; }
    public int MediaPlayPauseCount { get; private set; }
    public int UndoCount { get; private set; }
    public int RedoCount { get; private set; }

    public WindowId? LastFocusedWindow { get; set; } = new WindowId(0x1000);
    public string LastFocusedTitle { get; set; } = "Test Window";

    public List<Rectangle> Monitors { get; set; } = new()
    {
        new Rectangle(0, 0, 1920, 1080),
        new Rectangle(1920, 0, 1920, 1080)
    };

    public Dictionary<WindowId, WindowInfo> Windows { get; } = new()
    {
        [new WindowId(0x1000)] = new WindowInfo("Test Window", new Rectangle(100, 100, 800, 600), new Rectangle(100, 100, 800, 600), false)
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

    // Like in Windows, this only changes a maximized or minimized window until it is restored.
    public void SetWindowArea(WindowId window, Rectangle area)
    {
        WindowInfo info = GetOrCreate(window);
        Windows[window] = info with { Area = area, RestoredArea = info.IsMaximized || info.IsMinimized ? info.RestoredArea : area };
    }

    public void BringWindowToForeground(WindowId window)
    {
        LastFocusedWindow = window;
        LastFocusedTitle = GetOrCreate(window).Title;
    }

    public void MaximizeWindow(WindowId window)
    {
        WindowInfo info = GetOrCreate(window);
        Point center = new(info.RestoredArea.X + info.RestoredArea.Width / 2, info.RestoredArea.Y + info.RestoredArea.Height / 2);
        Windows[window] = info with
        {
            Area = Monitors.Find(monitor => monitor.Contains(center)),
            IsMaximized = true,
            IsMinimized = false
        };
        MaximizeCount++;
    }

    public void MinimizeWindow(WindowId window)
    {
        Windows[window] = GetOrCreate(window) with
        {
            Area = new Rectangle(-32000, -32000, 160, 28),
            IsMaximized = false,
            IsMinimized = true
        };
    }

    public void RestoreWindow(WindowId window)
    {
        WindowInfo info = GetOrCreate(window);
        Windows[window] = info with { Area = info.RestoredArea, IsMaximized = false, IsMinimized = false };
    }

    public WindowId? GetWindowAt(int screenX, int screenY)
    {
        return WindowAtEveryPosition ?? LastFocusedWindow;
    }

    public WindowInfo? GetWindowInfo(WindowId window)
    {
        return Windows.GetValueOrDefault(window);
    }

    public IReadOnlyList<Rectangle> GetMonitors()
    {
        return Monitors;
    }

    private WindowInfo GetOrCreate(WindowId window)
    {
        return GetWindowInfo(window) ?? new WindowInfo("New window", default, default, false);
    }
}
