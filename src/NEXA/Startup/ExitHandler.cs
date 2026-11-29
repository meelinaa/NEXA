using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NEXA.Startup;

/// <summary>
/// Ends NEXA cleanly when the user presses Ctrl+C or closes the console.
/// <para>
/// By default, Windows ends the program immediately. The camera would then not be released properly, and the private
/// key of the phone camera certificate would stay on the hard drive. Signing out and shutting down still end NEXA
/// immediately, because Windows does not report them to console programs that use windows.
/// </para>
/// </summary>
public sealed class ExitHandler : IDisposable
{
    // After the console has been closed, Windows ends the program after 5 seconds at the latest
    private static readonly TimeSpan DefaultCleanupTimeout = TimeSpan.FromSeconds(4.5);

    private readonly CancellationTokenSource _exit = new();
    private readonly ManualResetEventSlim _hasCleanedUp = new();
    private readonly TimeSpan _cleanupTimeout;
    private readonly PosixSignalRegistration[] _registrations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExitHandler"/> class.
    /// </summary>
    /// <param name="cleanupTimeout">
    /// Optional longest time to wait for the cleanup after the console has been closed. The default is 4.5 seconds.
    /// </param>
    public ExitHandler(TimeSpan? cleanupTimeout = null)
    {
        _cleanupTimeout = cleanupTimeout ?? DefaultCleanupTimeout;
        _registrations =
        [
            PosixSignalRegistration.Create(PosixSignal.SIGINT, HandleInterrupt),  // Ctrl+C
            PosixSignalRegistration.Create(PosixSignal.SIGQUIT, HandleInterrupt), // Ctrl+Break
            PosixSignalRegistration.Create(PosixSignal.SIGHUP, HandleClose)       // The console is closed
        ];
    }

    /// <summary>
    /// Gets the token that ends the main loop.
    /// </summary>
    public CancellationToken Token => _exit.Token;

    /// <summary>
    /// Allows Windows to end the program. Call this last, after everything else has been cleaned up.
    /// </summary>
    public void Dispose()
    {
        _hasCleanedUp.Set();

        foreach (PosixSignalRegistration registration in _registrations)
        {
            registration.Dispose();
        }
    }

    /// <summary>
    /// Ends NEXA cleanly. Pressing the keys a second time ends NEXA immediately.
    /// </summary>
    /// <param name="context">The signal. If it is cancelled, Windows does not end the program.</param>
    internal void HandleInterrupt(PosixSignalContext context)
    {
        context.Cancel = !_exit.IsCancellationRequested;
        _exit.Cancel();
    }

    /// <summary>
    /// Ends NEXA cleanly. As soon as this method returns, Windows ends the program, so it waits for the cleanup.
    /// </summary>
    /// <param name="context">The signal. It cannot be cancelled.</param>
    internal void HandleClose(PosixSignalContext context)
    {
        _exit.Cancel();
        _hasCleanedUp.Wait(_cleanupTimeout);
    }
}
