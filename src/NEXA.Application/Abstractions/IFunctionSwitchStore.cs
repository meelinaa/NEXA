using System.Collections.Generic;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Remembers which functions the user switched on or off, for the next start.
/// </summary>
public interface IFunctionSwitchStore
{
    /// <summary>
    /// Reads the saved switches.
    /// </summary>
    /// <returns>For each saved function whether it is on. It is empty at the first start.</returns>
    IReadOnlyDictionary<string, bool> Load();

    /// <summary>
    /// Saves the switches.
    /// </summary>
    /// <param name="switches">For each function whether it is on.</param>
    void Save(IReadOnlyDictionary<string, bool> switches);
}

/// <summary>
/// Keeps the switches only in memory. Every composition uses it unless the app replaces it with the file, so that
/// tests never write into the profile of the user.
/// </summary>
public sealed class MemoryFunctionSwitchStore : IFunctionSwitchStore
{
    private Dictionary<string, bool> _switches = [];

    /// <summary>
    /// Gets how often the switches were saved.
    /// </summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, bool> Load()
    {
        return new Dictionary<string, bool>(_switches);
    }

    /// <inheritdoc />
    public void Save(IReadOnlyDictionary<string, bool> switches)
    {
        _switches = [with(switches)];
        SaveCount++;
    }
}
