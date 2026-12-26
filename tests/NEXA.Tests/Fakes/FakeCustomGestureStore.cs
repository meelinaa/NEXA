using System.Collections.Generic;
using NEXA.Application.Abstractions;
using NEXA.Application.CustomGestures;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Keeps the own gestures in memory instead of the folders of the user.
/// </summary>
public sealed class FakeCustomGestureStore : ICustomGestureStore
{
    /// <summary>Gets or sets the saved gestures.</summary>
    public List<CustomGesture> Gestures { get; set; } = [];

    /// <summary>Gets how often the gestures were saved.</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<CustomGesture> Load() => Gestures;

    /// <inheritdoc />
    public void Save(IReadOnlyList<CustomGesture> gestures)
    {
        Gestures = [.. gestures];
        SaveCount++;
    }
}

/// <summary>
/// Remembers which programs would be started.
/// </summary>
public sealed class FakeProgramLauncher : IProgramLauncher
{
    /// <summary>Gets every started path.</summary>
    public List<string> Started { get; } = [];

    /// <inheritdoc />
    public void Start(string path) => Started.Add(path);
}
