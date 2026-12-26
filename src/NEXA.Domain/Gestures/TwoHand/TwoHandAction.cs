using NEXA.Domain.Abstractions;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// An action that was triggered with both hands. Only the four types below exist, so the compiler reports every
/// <c>switch</c> expression that does not handle all of them. Only actions for a window have a window, and they always
/// have one.
/// </summary>
public closed record TwoHandAction;

/// <summary>
/// Both open palms touch: play or pause media.
/// </summary>
public sealed record PlayPauseAction : TwoHandAction;

/// <summary>
/// Both hands show an L and touch for 2 seconds: take a screenshot of the primary screen.
/// </summary>
public sealed record ScreenshotAction : TwoHandAction;

/// <summary>
/// Both index fingertips touch and then move apart: maximize the window.
/// </summary>
/// <param name="Window">The window.</param>
public sealed record MaximizeAction(WindowId Window) : TwoHandAction;

/// <summary>
/// Both hands move down: minimize the window.
/// </summary>
/// <param name="Window">The window.</param>
public sealed record MinimizeAction(WindowId Window) : TwoHandAction;
