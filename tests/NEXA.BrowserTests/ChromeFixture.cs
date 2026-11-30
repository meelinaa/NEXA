using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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
    public async ValueTask InitializeAsync()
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
    public async ValueTask DisposeAsync()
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
    /// <summary>
    /// Initializes a new instance of the <see cref="ChromeFactAttribute"/> class.
    /// </summary>
    /// <param name="sourceFilePath">The file of the test. The compiler sets this value.</param>
    /// <param name="sourceLineNumber">The line of the test. The compiler sets this value.</param>
    public ChromeFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = ChromeFixture.SkipReason;
    }
}

/// <summary>
/// A test with parameters that needs Chrome.
/// </summary>
public sealed class ChromeTheoryAttribute : TheoryAttribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChromeTheoryAttribute"/> class.
    /// </summary>
    /// <param name="sourceFilePath">The file of the test. The compiler sets this value.</param>
    /// <param name="sourceLineNumber">The line of the test. The compiler sets this value.</param>
    public ChromeTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = ChromeFixture.SkipReason;
    }
}
