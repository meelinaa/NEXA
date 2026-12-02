using System;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Shows the state of NEXA outside its window, for example as an icon next to the clock, and passes on commands.
/// </summary>
public interface IStatusIndicator : IDisposable
{
    /// <summary>
    /// Shows the current state. Nothing happens if it has not changed.
    /// </summary>
    /// <param name="status">The state.</param>
    void Show(NexaStatus status);

    /// <summary>
    /// Returns the next command that the user has chosen, or <c>null</c> if there is none.
    /// </summary>
    /// <returns>The command.</returns>
    StatusCommand? ReadCommand();
}

/// <summary>
/// The state of NEXA.
/// </summary>
public enum NexaStatus
{
    /// <summary>
    /// The gestures work.
    /// </summary>
    Active,

    /// <summary>
    /// NEXA waits for the wake gesture.
    /// </summary>
    Asleep,

    /// <summary>
    /// The emergency stop is active.
    /// </summary>
    Stopped
}

/// <summary>
/// A command from outside the NEXA window.
/// </summary>
public enum StatusCommand
{
    /// <summary>
    /// Activates the emergency stop, or switches the gestures on again.
    /// </summary>
    ToggleStop,

    /// <summary>
    /// Ends NEXA.
    /// </summary>
    Exit
}
