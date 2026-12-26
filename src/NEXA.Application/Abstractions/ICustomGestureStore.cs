using System.Collections.Generic;
using NEXA.Application.CustomGestures;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Keeps the own gestures of the user.
/// </summary>
public interface ICustomGestureStore
{
    /// <summary>
    /// Reads the own gestures.
    /// </summary>
    /// <returns>The gestures, or an empty list.</returns>
    IReadOnlyList<CustomGesture> Load();

    /// <summary>
    /// Saves the own gestures.
    /// </summary>
    /// <param name="gestures">All own gestures.</param>
    void Save(IReadOnlyList<CustomGesture> gestures);
}

/// <summary>
/// Starts programs, or opens files and addresses with their program.
/// </summary>
public interface IProgramLauncher
{
    /// <summary>
    /// Starts the program, or opens the file or the address.
    /// </summary>
    /// <param name="path">The program, the file or the address.</param>
    void Start(string path);
}
