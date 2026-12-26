using System.Collections.Generic;
using System.Drawing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Profiles;

namespace NEXA.Application.Profiles;

/// <summary>
/// Sends the keys of the current profile instead of the normal action. Everything else goes to Windows unchanged.
/// </summary>
/// <param name="inner">The real output to Windows.</param>
/// <param name="profiles">Chooses the current profile.</param>
public sealed class ProfileInputSink(IInputSink inner, ProfileSelector profiles) : IInputSink
{
    /// <inheritdoc />
    public WindowId? LastFocusedWindow
    {
        get => inner.LastFocusedWindow;
        set => inner.LastFocusedWindow = value;
    }

    /// <inheritdoc />
    public string LastFocusedTitle
    {
        get => inner.LastFocusedTitle;
        set => inner.LastFocusedTitle = value;
    }

    /// <inheritdoc />
    public void SwitchDesktop(bool toTheRight)
    {
        if (!TrySendKeys(toTheRight ? ProfileActions.DesktopRight : ProfileActions.DesktopLeft))
        {
            inner.SwitchDesktop(toTheRight);
        }
    }

    /// <inheritdoc />
    public void SkipTrack(bool forward)
    {
        if (!TrySendKeys(forward ? ProfileActions.TrackNext : ProfileActions.TrackPrevious))
        {
            inner.SkipTrack(forward);
        }
    }

    /// <inheritdoc />
    public void Zoom(int steps)
    {
        string action = steps > 0 ? ProfileActions.ZoomIn : ProfileActions.ZoomOut;
        if (steps == 0 || !profiles.Current.TryGetKeys(action, out KeyCombination keys))
        {
            inner.Zoom(steps);
            return;
        }

        // One key press for each step, like each notch of the mouse wheel
        for (int i = 0; i < System.Math.Abs(steps); i++)
        {
            inner.SendKeys(keys);
        }
    }

    /// <inheritdoc />
    public void SendKeys(KeyCombination keys) => inner.SendKeys(keys);

    /// <inheritdoc />
    public void MoveCursor(int x, int y) => inner.MoveCursor(x, y);

    /// <inheritdoc />
    public void Click() => inner.Click();

    /// <inheritdoc />
    public void Scroll(int wheelDelta) => inner.Scroll(wheelDelta);

    /// <inheritdoc />
    public void LockWorkstation() => inner.LockWorkstation();

    /// <inheritdoc />
    public void SendMediaPlayPause() => inner.SendMediaPlayPause();

    /// <inheritdoc />
    public void SendUndo() => inner.SendUndo();

    /// <inheritdoc />
    public void SendRedo() => inner.SendRedo();

    /// <inheritdoc />
    public void PressLeftButton() => inner.PressLeftButton();

    /// <inheritdoc />
    public void ReleaseLeftButton() => inner.ReleaseLeftButton();

    /// <inheritdoc />
    public void RightClick() => inner.RightClick();

    /// <inheritdoc />
    public void SetWindowArea(WindowId window, Rectangle area) => inner.SetWindowArea(window, area);

    /// <inheritdoc />
    public void BringWindowToForeground(WindowId window) => inner.BringWindowToForeground(window);

    /// <inheritdoc />
    public void MaximizeWindow(WindowId window) => inner.MaximizeWindow(window);

    /// <inheritdoc />
    public void MinimizeWindow(WindowId window) => inner.MinimizeWindow(window);

    /// <inheritdoc />
    public void RestoreWindow(WindowId window) => inner.RestoreWindow(window);

    /// <inheritdoc />
    public WindowId? GetWindowAt(int screenX, int screenY) => inner.GetWindowAt(screenX, screenY);

    /// <inheritdoc />
    public WindowInfo? GetWindowInfo(WindowId window) => inner.GetWindowInfo(window);

    /// <inheritdoc />
    public IReadOnlyList<Rectangle> GetMonitors() => inner.GetMonitors();

    private bool TrySendKeys(string action)
    {
        if (!profiles.Current.TryGetKeys(action, out KeyCombination keys))
        {
            return false;
        }

        inner.SendKeys(keys);
        return true;
    }
}
