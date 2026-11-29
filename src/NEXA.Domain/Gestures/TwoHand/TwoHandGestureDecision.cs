using System;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain decision record representing an evaluated two-hand window or screenshot action.
/// <para>
/// <b>What it is:</b> An immutable value record returned by <see cref="TwoHandGestureDetector"/> when a two-hand gesture threshold is satisfied.
/// </para>
/// <para>
/// <b>What it does:</b> Encapsulates the action to perform and the target window handle.
/// </para>
/// </summary>
/// <param name="Action">The action to perform.</param>
/// <param name="TargetHwnd">The window handle to apply window actions to.</param>
public record TwoHandGestureDecision(TwoHandAction Action, IntPtr TargetHwnd);
