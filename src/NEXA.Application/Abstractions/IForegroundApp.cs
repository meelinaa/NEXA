namespace NEXA.Application.Abstractions;

/// <summary>
/// Tells which program has the window in front.
/// </summary>
public interface IForegroundApp
{
    /// <summary>
    /// Gets the name of the program as in the task manager without ".exe", or <c>null</c> if it is unknown.
    /// </summary>
    string? ProcessName { get; }
}
