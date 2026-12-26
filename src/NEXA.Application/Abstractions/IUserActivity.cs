using System;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Tells how long the mouse and the keyboard have not been used.
/// </summary>
public interface IUserActivity
{
    /// <summary>
    /// Gets the time since the last input with the mouse or the keyboard. Input that NEXA sends also counts.
    /// </summary>
    TimeSpan IdleTime { get; }
}
