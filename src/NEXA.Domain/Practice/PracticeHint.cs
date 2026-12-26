namespace NEXA.Domain.Practice;

/// <summary>
/// Why a gesture does not work yet, and what helps. Only the types below exist, so the compiler reports every
/// <c>switch</c> expression of the display that forgets one. The hints come from the rules of the real detectors.
/// </summary>
public closed record PracticeHint;

/// <summary>
/// No hand is visible.
/// </summary>
public sealed record ShowHandHint : PracticeHint;

/// <summary>
/// The hand has the wrong shape.
/// </summary>
/// <param name="Wanted">The wanted shape, for example "three fingers".</param>
public sealed record ChangePoseHint(string Wanted) : PracticeHint;

/// <summary>
/// The hand must move further or faster.
/// </summary>
/// <param name="Reached">How much of the needed movement was reached, from 0 to 1.</param>
public sealed record MoveFurtherHint(double Reached) : PracticeHint;

/// <summary>
/// The hand moved up or down too much during a sideways movement.
/// </summary>
public sealed record StayLevelHint : PracticeHint;

/// <summary>
/// The hand must stay still for a moment.
/// </summary>
/// <param name="Progress">How far the hold has progressed, from 0 to 1.</param>
public sealed record HoldStillHint(double Progress) : PracticeHint;

/// <summary>
/// A second hand is needed.
/// </summary>
public sealed record ShowBothHandsHint : PracticeHint;

/// <summary>
/// The gesture worked.
/// </summary>
public sealed record DoneHint : PracticeHint;
