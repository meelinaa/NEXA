namespace NEXA.Domain.Abstractions;

/// <summary>
/// Identifies a window of another program. Only the adapter for the operating system knows what the value means.
/// </summary>
/// <param name="Value">The value. On Windows, it is the window handle.</param>
public readonly record struct WindowId(long Value);
