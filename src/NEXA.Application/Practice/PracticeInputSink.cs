using System.Collections.Generic;
using System.Drawing;
using NEXA.Domain.Abstractions;

namespace NEXA.Application.Practice;

/// <summary>
/// During the practice, the actions of the gestures are only counted and not sent to Windows. The pointer still moves,
/// and questions about windows and monitors are answered as usual.
/// </summary>
/// <param name="inner">The real output to Windows.</param>
public sealed class PracticeInputSink(IInputSink inner) : IInputSink
{
    private readonly List<string> _actions = [];

    /// <summary>
    /// Gets the output that gets the actions outside of the practice.
    /// </summary>
    public IInputSink Inner => inner;

    /// <summary>
    /// Gets or sets a value indicating whether the practice is running, so that actions are only counted.
    /// </summary>
    public bool IsPracticing { get; set; }

    /// <summary>
    /// Gets the names of the actions during the practice, for example "SwitchDesktop".
    /// </summary>
    public IReadOnlyList<string> Actions => _actions;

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

    /// <summary>
    /// Forgets the counted actions.
    /// </summary>
    public void ClearActions() => _actions.Clear();

    /// <inheritdoc />
    public void MoveCursor(int x, int y) => inner.MoveCursor(x, y);

    /// <inheritdoc />
    public void Click() => Do(nameof(Click), inner.Click);

    /// <inheritdoc />
    public void Scroll(int wheelDelta) => Do(nameof(Scroll), () => inner.Scroll(wheelDelta));

    /// <inheritdoc />
    public void LockWorkstation() => Do(nameof(LockWorkstation), inner.LockWorkstation);

    /// <inheritdoc />
    public void SendMediaPlayPause() => Do(nameof(SendMediaPlayPause), inner.SendMediaPlayPause);

    /// <inheritdoc />
    public void SendUndo() => Do(nameof(SendUndo), inner.SendUndo);

    /// <inheritdoc />
    public void SendRedo() => Do(nameof(SendRedo), inner.SendRedo);

    /// <inheritdoc />
    public void SwitchDesktop(bool toTheRight) => Do(nameof(SwitchDesktop), () => inner.SwitchDesktop(toTheRight));

    /// <inheritdoc />
    public void SkipTrack(bool forward) => Do(nameof(SkipTrack), () => inner.SkipTrack(forward));

    /// <inheritdoc />
    public void Zoom(int steps) => Do(nameof(Zoom), () => inner.Zoom(steps));

    /// <inheritdoc />
    public void PressLeftButton() => Do(nameof(PressLeftButton), inner.PressLeftButton);

    /// <inheritdoc />
    public void ReleaseLeftButton() => Do(nameof(ReleaseLeftButton), inner.ReleaseLeftButton);

    /// <inheritdoc />
    public void RightClick() => Do(nameof(RightClick), inner.RightClick);

    /// <inheritdoc />
    public void SendKeys(KeyCombination keys) => Do(nameof(SendKeys), () => inner.SendKeys(keys));

    /// <inheritdoc />
    public void SetWindowArea(WindowId window, Rectangle area) => Do(nameof(SetWindowArea), () => inner.SetWindowArea(window, area));

    /// <inheritdoc />
    public void BringWindowToForeground(WindowId window) => Do(nameof(BringWindowToForeground), () => inner.BringWindowToForeground(window));

    /// <inheritdoc />
    public void MaximizeWindow(WindowId window) => Do(nameof(MaximizeWindow), () => inner.MaximizeWindow(window));

    /// <inheritdoc />
    public void MinimizeWindow(WindowId window) => Do(nameof(MinimizeWindow), () => inner.MinimizeWindow(window));

    /// <inheritdoc />
    public void RestoreWindow(WindowId window) => Do(nameof(RestoreWindow), () => inner.RestoreWindow(window));

    /// <inheritdoc />
    public WindowId? GetWindowAt(int screenX, int screenY) => inner.GetWindowAt(screenX, screenY);

    /// <inheritdoc />
    public WindowInfo? GetWindowInfo(WindowId window) => inner.GetWindowInfo(window);

    /// <inheritdoc />
    public IReadOnlyList<Rectangle> GetMonitors() => inner.GetMonitors();

    // A pressed button is always released, also during the practice, so that it can never stay pressed
    private void Do(string name, System.Action action)
    {
        if (!IsPracticing || name == nameof(ReleaseLeftButton))
        {
            action();
        }

        if (IsPracticing)
        {
            _actions.Add(name);
        }
    }
}
