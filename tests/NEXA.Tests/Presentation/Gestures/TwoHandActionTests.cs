using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Presentation.Gestures.TwoHand;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests what happens after a gesture with both hands and how it is shown.
/// </summary>
public class TwoHandActionTests
{
    private static readonly WindowId Window = new(0x1000);

    private static readonly TwoHandAction[] AllActions =
    [
        new PlayPauseAction(),
        new ScreenshotAction(),
        new MaximizeAction(Window),
        new MinimizeAction(Window)
    ];

    private readonly FakeInputSink _input = new() { LastFocusedWindow = new WindowId(0x2000) };
    private readonly FakeScreenshotSink _screenshots = new();
    private readonly TwoHandGestureController _controller;

    public TwoHandActionTests()
    {
        _controller = new TwoHandGestureController(_input, _screenshots, new TwoHandGestureDetector(new FakeTimeProvider()));
    }

    // If another window is focused in the meantime, the action still uses its own window.
    [Theory]
    [InlineData(0, "PlayPause")]
    [InlineData(1, "Screenshot")]
    [InlineData(2, "Maximized 4096")]
    [InlineData(3, "Minimized 4096")]
    public void EveryAction_OnlyDoesWhatItShould(int index, string expected)
    {
        new TwoHandActionExecutor(_input, _screenshots).Execute(AllActions[index], _controller.State);

        string[] results =
        [
            .. Enumerable.Repeat("PlayPause", _input.MediaPlayPauseCount),
            .. Enumerable.Repeat("Screenshot", _screenshots.CaptureCount),
            .. _input.Windows.Where(window => window.Value.IsMaximized).Select(window => $"Maximized {window.Key.Value}"),
            .. _input.Windows.Where(window => window.Value.IsMinimized).Select(window => $"Minimized {window.Key.Value}")
        ];
        Assert.Equal([expected], results);
        Assert.Equal(expected == "Screenshot", _controller.State.LastScreenshot.IsSaved);
    }

    [Theory]
    [InlineData(0, "PLAY / PAUSE")]
    [InlineData(1, "SCREENSHOT")]
    [InlineData(2, "MAXIMIZE")]
    [InlineData(3, "MINIMIZE")]
    public void TheCooldown_ShowsTheNameOfTheAction(int index, string expectedName)
    {
        _controller.State.LastAction = AllActions[index];
        _controller.State.SinceLastTrigger.Restart();

        Assert.Equal($"Two hands (T): Cooldown ({expectedName})", _controller.GetStatusText());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheAnimation_OnlyUsesTheColorOfTheAction(int index)
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        _controller.State.LastAction = AllActions[index];
        _controller.State.LastFeedbackCenter = new Vector2(640, 360);
        _controller.State.SinceLastFeedback.Restart();

        TwoHandGestureRenderer.Render(frame, _controller.State, _input);

        Assert.Equal([AllActions[index]], AllActions.Where(action => ContainsColor(frame, action.Color)));
    }

    private static bool ContainsColor(Mat image, Scalar color)
    {
        using Mat mask = new();
        Cv2.InRange(image, color, color, mask);
        return Cv2.CountNonZero(mask) > 0;
    }
}
