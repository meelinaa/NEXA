using NEXA.Domain.Abstractions;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain decision record representing an evaluated two-hand window or screenshot action.
/// <para>
/// <b>What it is:</b> An immutable value record returned by <see cref="TwoHandGestureDetector"/> when a two-hand gesture threshold is satisfied.
/// </para>
/// <para>
/// <b>What it does:</b> Encapsulates the action to perform and the affected window.
/// </para>
/// </summary>
/// <param name="Action">The action to perform.</param>
/// <param name="Window">The window to maximize or minimize. Other actions do not affect a window.</param>
public record TwoHandGestureDecision(TwoHandAction Action, WindowId? Window = null);
