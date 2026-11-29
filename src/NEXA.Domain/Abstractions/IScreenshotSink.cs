namespace NEXA.Domain.Abstractions;

/// <summary>
/// Abstraction contract for taking desktop screenshots and persisting them to disk.
/// <para>
/// <b>What it is:</b> Interface decoupling screenshot capturing and disk I/O from domain gesture logic.
/// </para>
/// </summary>
public interface IScreenshotSink
{
    /// <summary>
    /// Captures the whole primary screen at its real resolution, saves it as a PNG file and copies it to the clipboard.
    /// Expected problems, such as missing write permission, are reported in the result.
    /// </summary>
    /// <param name="outputDirectory">The directory for the image. It is created if it does not exist.</param>
    /// <returns>Information about what was saved and copied.</returns>
    ScreenshotResult CapturePrimaryScreen(string outputDirectory);
}
