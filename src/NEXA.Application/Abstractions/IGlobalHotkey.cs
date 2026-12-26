using System;

namespace NEXA.Application.Abstractions;

/// <summary>
/// A keyboard shortcut that works in every program, not only when the NEXA window is active.
/// </summary>
public interface IGlobalHotkey
{
    /// <summary>
    /// Gets the keys as they are shown to the user, such as "Ctrl+Alt+P".
    /// </summary>
    string Keys { get; }

    /// <summary>
    /// Calls the action whenever the keys are pressed. The action runs on another thread.
    /// </summary>
    /// <param name="pressed">The action.</param>
    /// <returns>An object that turns the shortcut off when it is disposed, or <c>null</c> if another program uses the keys.</returns>
    IDisposable? TryRegister(Action pressed);
}
