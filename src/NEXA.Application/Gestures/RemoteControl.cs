using System;
using System.Threading;
using NEXA.Application.Abstractions;

namespace NEXA.Application.Gestures;

/// <summary>
/// Lets the phone see the state of NEXA and stop all gestures.
/// <para>
/// <b>Only stopping:</b> There is deliberately no way to continue. Only the PC can switch the gestures on again, so
/// someone with the phone can never make NEXA act.
/// </para>
/// </summary>
/// <param name="emergencyStop">Stops all gestures.</param>
public sealed class RemoteControl(EmergencyStop emergencyStop)
{
    private int _status = (int)NexaStatus.Active;

    /// <summary>
    /// Raised on another thread when the state changes.
    /// </summary>
    public event Action<NexaStatus>? StatusChanged;

    /// <summary>
    /// Gets the current state.
    /// </summary>
    public NexaStatus Status => (NexaStatus)Volatile.Read(ref _status);

    /// <summary>
    /// Takes over the state of NEXA. The main loop calls it in every pass.
    /// </summary>
    /// <param name="status">The current state.</param>
    public void Report(NexaStatus status)
    {
        if (Interlocked.Exchange(ref _status, (int)status) != (int)status)
        {
            StatusChanged?.Invoke(status);
        }
    }

    /// <summary>
    /// Stops all gestures, as the key P does.
    /// </summary>
    public void Stop()
    {
        emergencyStop.Activate();
        Report(NexaStatus.Stopped);
    }
}
