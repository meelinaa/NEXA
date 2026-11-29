using System.IO;
using NEXA.Domain.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// In-memory test double for <see cref="IScreenshotSink"/> simulating screen capture without GDI BitBlt or clipboard manipulation.
/// </summary>
public class FakeScreenshotSink : IScreenshotSink
{
    public int CaptureCount { get; private set; }

    public bool ShouldSucceed { get; set; } = true;

    public ScreenshotResult CapturePrimaryScreen(string outputDirectory)
    {
        CaptureCount++;

        return ShouldSucceed
            ? new ScreenshotResult(Path.Combine(outputDirectory, "fake_screenshot.png"), CopiedToClipboard: true)
            : ScreenshotResult.Failed;
    }
}
