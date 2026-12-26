namespace NEXA.Application.Abstractions;

/// <summary>
/// Switches and dims a lamp in the smart home. Locks, alarms and similar devices are deliberately not supported.
/// </summary>
public interface ISmartHomeSink
{
    /// <summary>
    /// Gets a value indicating whether the connection to the smart home works at the moment.
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// Gets a value indicating whether a server is set up. Without one, the smart home mode cannot be switched on.
    /// </summary>
    bool IsSetUp => true;

    /// <summary>
    /// Switches the lamp on or off. It returns at once. Without a connection, the command is dropped and never sent
    /// later, so that an old command can never surprise anyone.
    /// </summary>
    /// <param name="switchOn">Whether the lamp is switched on.</param>
    void SetLight(bool switchOn);

    /// <summary>
    /// Dims the lamp. Like <see cref="SetLight"/>, it returns at once and drops the command without a connection.
    /// </summary>
    /// <param name="percent">The brightness from 0 to 100 percent.</param>
    void SetBrightness(int percent);
}

/// <summary>
/// Reads a user name and a password from the Windows Credential Manager, where Windows keeps them encrypted.
/// </summary>
public interface ICredentialStore
{
    /// <summary>
    /// Reads a saved login.
    /// </summary>
    /// <param name="target">The name under which it is saved, for example <c>NEXA/MQTT</c>.</param>
    /// <returns>The user name and the password, or <c>null</c> if there is no such login.</returns>
    (string UserName, string Password)? Read(string target);
}
