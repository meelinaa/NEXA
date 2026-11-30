using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PuppeteerSharp;
using Xunit;

namespace NEXA.BrowserTests;

/// <summary>
/// Starts Chrome without a window. Its camera is simulated, so the tests never use a real one.
/// </summary>
public sealed class ChromeFixture : IAsyncLifetime
{
    private static readonly string? ChromePath = new[]
        {
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.LocalApplicationData
        }
        .Select(folder => Path.Combine(Environment.GetFolderPath(folder), @"Google\Chrome\Application\chrome.exe"))
        .FirstOrDefault(File.Exists);

    private IBrowser? _browser;

    /// <summary>
    /// Gets why the tests are skipped, or <c>null</c>. On GitHub, they are never skipped, so a missing browser is noticed.
    /// </summary>
    public static string? SkipReason =>
        ChromePath == null && Environment.GetEnvironmentVariable("CI") != "true" ? "Chrome is not installed." : null;

    /// <summary>Gets the browser. All tests use it, but each of them has its own private window.</summary>
    public IBrowser Browser => _browser ?? throw new InvalidOperationException("Chrome is not running.");

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        if (SkipReason != null)
        {
            return;
        }

        _browser = await Puppeteer.LaunchAsync(new LaunchOptions
        {
            ExecutablePath = ChromePath ?? throw new FileNotFoundException("Chrome is not installed."),
            AcceptInsecureCerts = true, // NEXA creates its certificate itself
            Args = ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream"]
        });
    }

    /// <inheritdoc/>
    public async Task DisposeAsync()
    {
        if (_browser != null)
        {
            await _browser.DisposeAsync();
        }
    }
}

/// <summary>
/// A test that needs Chrome.
/// </summary>
public sealed class ChromeFactAttribute : FactAttribute
{
    /// <inheritdoc/>
    public override string? Skip => ChromeFixture.SkipReason;
}

/// <summary>
/// A test with parameters that needs Chrome.
/// </summary>
public sealed class ChromeTheoryAttribute : TheoryAttribute
{
    /// <inheritdoc/>
    public override string? Skip => ChromeFixture.SkipReason;
}
