namespace NEXA.Domain.Abstractions;

/// <summary>
/// The result of taking a screenshot.
/// </summary>
/// <param name="FilePath">Path of the saved image, or <c>null</c> if it could not be saved.</param>
/// <param name="CopiedToClipboard">Whether the screenshot was also copied to the clipboard.</param>
public sealed record ScreenshotResult(string? FilePath, bool CopiedToClipboard)
{
    /// <summary>
    /// Nothing was saved or copied.
    /// </summary>
    public static readonly ScreenshotResult Failed = new(null, false);

    /// <summary>
    /// Gets a value indicating whether the image was saved.
    /// </summary>
    public bool IsSaved => FilePath != null;
}
