using Serilog;

namespace NEXA.Application.Gestures;

/// <summary>
/// Stops all gestures until the user deliberately continues, like the emergency stop of a machine.
/// It can be used from any thread and works immediately.
/// </summary>
public sealed class EmergencyStop
{
    private static readonly ILogger Logger = Log.ForContext<EmergencyStop>();

    private volatile bool _isActive;

    /// <summary>
    /// Gets a value indicating whether the gestures are stopped.
    /// </summary>
    public bool IsActive => _isActive;

    /// <summary>
    /// Stops all gestures. Calling this again does not change anything.
    /// </summary>
    public void Activate()
    {
        _isActive = true;
        Logger.Information("All gestures were stopped");
    }

    /// <summary>
    /// Allows the gestures again. They all start over.
    /// </summary>
    public void Reset()
    {
        _isActive = false;
        Logger.Information("The gestures were switched on again");
    }
}
