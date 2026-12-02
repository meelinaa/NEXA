namespace NEXA.Application.Abstractions;

/// <summary>
/// Switches the scene of a streaming program, for example OBS.
/// </summary>
public interface ISceneSwitcher
{
    /// <summary>
    /// Gets a value indicating whether the connection works at the moment. NEXA shows it, so that a lost connection
    /// is noticed.
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// Shows a scene. It returns at once. Without a connection, the command is dropped.
    /// </summary>
    /// <param name="sceneName">The name of the scene.</param>
    void ShowScene(string sceneName);
}
