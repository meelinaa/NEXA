using System;
using System.IO;

namespace NEXA.Infrastructure.Vision.Onnx;

/// <summary>
/// Finds the ONNX model files.
/// </summary>
internal static class ModelFile
{
    /// <summary>
    /// Returns the full path of a model file. Relative paths are searched next to the program first
    /// and then in the current directory.
    /// </summary>
    /// <param name="path">The configured path.</param>
    /// <returns>The full path, or <c>null</c> if the file does not exist.</returns>
    public static string? Find(string path)
    {
        // Path.Combine returns an absolute path unchanged.
        string nextToProgram = Path.Combine(AppContext.BaseDirectory, path);
        if (File.Exists(nextToProgram))
        {
            return nextToProgram;
        }

        return File.Exists(path) ? Path.GetFullPath(path) : null;
    }

    /// <summary>
    /// Does the same as <see cref="Find"/>, but treats a missing file as an error.
    /// </summary>
    /// <param name="path">The configured path.</param>
    /// <returns>The full path.</returns>
    /// <exception cref="FileNotFoundException">The model file does not exist.</exception>
    public static string FindRequired(string path)
    {
        return Find(path) ?? throw new FileNotFoundException(
            $"Model file not found: {path} (searched in {AppContext.BaseDirectory} and {Directory.GetCurrentDirectory()})", path);
    }
}
