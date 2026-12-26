using System.Collections.Generic;
using NEXA.Application.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces the icon next to the clock, so that tests do not add one to the real taskbar.
/// </summary>
public sealed class FakeStatusIndicator : IStatusIndicator
{
    private readonly Queue<StatusCommand> _commands = new();

    /// <summary>Gets every state that was shown, in order. Repeated states are only added once.</summary>
    public List<NexaStatus> Shown { get; } = [];

    /// <summary>Gets a value indicating whether the indicator was disposed.</summary>
    public bool IsDisposed { get; private set; }

    /// <summary>Simulates a command that the user has chosen.</summary>
    /// <param name="command">The command.</param>
    public void Choose(StatusCommand command)
    {
        _commands.Enqueue(command);
    }

    /// <inheritdoc />
    public void Show(NexaStatus status)
    {
        if (Shown.Count == 0 || Shown[^1] != status)
        {
            Shown.Add(status);
        }
    }

    /// <inheritdoc />
    public StatusCommand? ReadCommand()
    {
        return _commands.TryDequeue(out StatusCommand command) ? command : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        IsDisposed = true;
    }
}
