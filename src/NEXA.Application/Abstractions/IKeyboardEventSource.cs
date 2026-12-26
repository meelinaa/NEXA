namespace NEXA.Application.Abstractions;

/// <summary>
/// Reads the keys that are pressed while the NEXA window is active.
/// </summary>
public interface IKeyboardEventSource
{
    /// <summary>
    /// Returns the next pressed key without waiting. This also updates the window, so it must be called regularly
    /// and on the same thread that shows the images.
    /// </summary>
    /// <returns>The character code of the key, or -1 if no key was pressed.</returns>
    int PollKey();
}
