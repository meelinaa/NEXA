using System;
using System.Collections.Generic;
using NEXA.Application.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces the keys of the NEXA window.
/// </summary>
public sealed class FakeKeyboardEventSource : IKeyboardEventSource
{
    /// <summary>
    /// Gets or sets the function that returns the next key, or -1 if no key was pressed.
    /// </summary>
    public Func<int> GetKey { get; set; } = () => -1;

    /// <summary>Gets the IDs of all threads that asked for keys.</summary>
    public HashSet<int> ThreadIds { get; } = [];

    /// <inheritdoc/>
    public int PollKey()
    {
        ThreadIds.Add(Environment.CurrentManagedThreadId);
        return GetKey();
    }
}
