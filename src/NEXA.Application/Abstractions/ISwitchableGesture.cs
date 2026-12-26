namespace NEXA.Application.Abstractions;

/// <summary>
/// A gesture that brings its own key to switch it on and off in the NEXA window. New gestures use this, so that the
/// list of keys does not have to be changed for each of them.
/// </summary>
public interface ISwitchableGesture : IGestureController
{
    /// <summary>
    /// Gets the key as an upper-case letter.
    /// </summary>
    char Key { get; }

    /// <summary>
    /// Gets a short description for the list of keys.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Gets a value indicating whether the gesture can be switched on. A function that needs a setup, such as the
    /// smart home lamp, is only available once it is set up. Otherwise, it would block the other gestures for nothing.
    /// </summary>
    bool IsAvailable => true;
}
