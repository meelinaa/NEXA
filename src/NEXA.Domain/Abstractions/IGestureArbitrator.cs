namespace NEXA.Domain.Abstractions;

/// <summary>
/// Domain contract enforcing global gesture mutual exclusion across all gestures.
/// Ensures that when one gesture interaction is active (e.g. window grab/resize, volume dial, screenshot framing),
/// all competing gestures are suppressed.
/// </summary>
public interface IGestureArbitrator
{
    /// <summary>
    /// Gets the unique identifier of the currently active gesture owner, or <c>null</c> if idle.
    /// </summary>
    string? ActiveGesture { get; }

    /// <summary>
    /// Checks whether the specified gesture may run. This is the case if no gesture is active, if the gesture
    /// is already active itself, or if it has a higher priority than the active gesture.
    /// </summary>
    /// <param name="gestureName">The unique identifier of the gesture.</param>
    /// <param name="priority">The current priority of the gesture.</param>
    /// <returns><c>true</c> if allowed; otherwise, <c>false</c>.</returns>
    bool CanExecute(string gestureName, GesturePriority priority = GesturePriority.OneHand);

    /// <summary>
    /// Makes the specified gesture the active one if it may run (see <see cref="CanExecute"/>).
    /// </summary>
    /// <param name="gestureName">The unique identifier of the gesture.</param>
    /// <param name="priority">The current priority of the gesture.</param>
    /// <returns><c>true</c> if the gesture is now active; otherwise, <c>false</c>.</returns>
    bool TryAcquire(string gestureName, GesturePriority priority = GesturePriority.OneHand);

    /// <summary>
    /// Releases the active gesture lock if it is currently owned by the specified gesture.
    /// </summary>
    /// <param name="gestureName">The unique identifier of the gesture.</param>
    void Release(string gestureName);

    /// <summary>
    /// Forcefully resets the active gesture lock to idle.
    /// </summary>
    void Reset();
}
