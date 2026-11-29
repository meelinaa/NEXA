namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Actions triggered by bimanual two-hand gestures.
/// </summary>
public enum TwoHandAction
{
    /// <summary>
    /// No two-hand action active.
    /// </summary>
    None = 0,

    /// <summary>
    /// Both open palms touch: play or pause media.
    /// </summary>
    PlayPause,

    /// <summary>
    /// Both hands show an L and touch for 2 seconds: take a screenshot of the primary screen.
    /// </summary>
    Screenshot,

    /// <summary>
    /// Both index fingertips touch and then move apart: maximize the window.
    /// </summary>
    Maximize,

    /// <summary>
    /// Both hands move down: minimize the window.
    /// </summary>
    Minimize
}
