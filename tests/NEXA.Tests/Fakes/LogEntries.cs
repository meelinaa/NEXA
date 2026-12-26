using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Collects the log entries of one test. Tests that run at the same time do not see each other's entries.
/// </summary>
public sealed class LogEntries : IDisposable
{
    private static readonly AsyncLocal<LogEntries?> Current = new();

    private readonly ConcurrentQueue<LogEvent> _entries = new();
    private readonly LogEntries? _previous = Current.Value;

    private LogEntries()
    {
    }

    /// <summary>Gets all log entries since <see cref="Collect"/> was called.</summary>
    public IReadOnlyList<LogEvent> All => [.. _entries];

    /// <summary>Gets the texts of all errors, with the messages of their exceptions.</summary>
    public IReadOnlyList<string> Errors =>
    [
        .. from entry in _entries
           where entry.Level >= LogEventLevel.Error
           select $"{entry.RenderMessage(CultureInfo.InvariantCulture)} {entry.Exception?.Message}"
    ];

    /// <summary>Gets the texts of all log entries.</summary>
    public IReadOnlyList<string> Messages => [.. _entries.Select(entry => entry.RenderMessage(CultureInfo.InvariantCulture))];

    /// <summary>
    /// Starts to collect the log entries of the current test.
    /// </summary>
    /// <returns>The log entries. Disposing them ends the collection. If the test was already collecting entries
    /// before, this continues then.</returns>
    public static LogEntries Collect()
    {
        return Current.Value = new LogEntries();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Current.Value = _previous;
    }

    // The classes create their loggers when they are used for the first time, so this must run before all tests.
    [ModuleInitializer]
    internal static void Initialize()
    {
        Log.Logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(new CurrentTestSink()).CreateLogger();
    }

    private sealed class CurrentTestSink : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            Current.Value?._entries.Enqueue(logEvent);
        }
    }
}
