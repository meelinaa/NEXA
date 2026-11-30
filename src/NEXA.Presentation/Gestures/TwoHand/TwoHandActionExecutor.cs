using System;
using System.IO;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.TwoHand;

namespace NEXA.Presentation.Gestures.TwoHand;

/// <summary>
/// Domain executor executing physical OS window sizing, desktop screenshot captures, and media playback actions triggered by two-hand gestures.
/// <para>
/// <b>What it is:</b> Hardware and OS command dispatcher for actions with both hands.
/// </para>
/// </summary>
public class TwoHandActionExecutor
{
    private static readonly string ScreenshotDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        "NEXA-Screenshots");

    private readonly IInputSink _inputSink;
    private readonly IScreenshotSink _screenshotSink;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoHandActionExecutor"/> class.
    /// </summary>
    /// <param name="inputSink">The output adapter for OS inputs.</param>
    /// <param name="screenshotSink">The output adapter for desktop screen capture.</param>
    public TwoHandActionExecutor(
        IInputSink inputSink,
        IScreenshotSink screenshotSink)
    {
        _inputSink = inputSink;
        _screenshotSink = screenshotSink;
    }

    /// <summary>
    /// Executes an action.
    /// </summary>
    /// <param name="action">The action returned by the gesture detector.</param>
    /// <param name="state">The two-hand gesture state container for storing the result of a screenshot.</param>
    public void Execute(TwoHandAction action, TwoHandGestureState state)
    {
        // The compiler only reports missing actions in a switch expression, not in a switch statement
        Action execute = action switch
        {
            PlayPauseAction => _inputSink.SendMediaPlayPause,
            ScreenshotAction => () => state.LastScreenshot = _screenshotSink.CapturePrimaryScreen(ScreenshotDirectory),
            MaximizeAction maximize => () => _inputSink.MaximizeWindow(maximize.Window),
            MinimizeAction minimize => () => _inputSink.MinimizeWindow(minimize.Window)
        };

        execute();
    }
}
