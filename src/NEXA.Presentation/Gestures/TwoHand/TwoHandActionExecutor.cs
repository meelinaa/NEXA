using System;
using System.IO;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.TwoHand;

namespace NEXA.Presentation.Gestures.TwoHand;

/// <summary>
/// Domain executor executing physical OS window sizing, desktop screenshot captures, and media playback actions triggered by two-hand gestures.
/// <para>
/// <b>What it is:</b> Hardware and OS command dispatcher for two-hand gesture decisions.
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
    /// Executes the OS action specified in the given gesture decision.
    /// </summary>
    /// <param name="decision">The decision returned by the gesture detector.</param>
    /// <param name="state">The two-hand gesture state container for storing output file paths.</param>
    public void Execute(TwoHandGestureDecision decision, TwoHandGestureState state)
    {
        if (decision is { Action: TwoHandAction.Maximize, Window: { } windowToMaximize })
        {
            _inputSink.MaximizeWindow(windowToMaximize);
        }
        else if (decision is { Action: TwoHandAction.Minimize, Window: { } windowToMinimize })
        {
            _inputSink.MinimizeWindow(windowToMinimize);
        }
        else if (decision.Action == TwoHandAction.Screenshot)
        {
            state.LastScreenshot = _screenshotSink.CapturePrimaryScreen(ScreenshotDirectory);
        }
        else if (decision.Action == TwoHandAction.PlayPause)
        {
            _inputSink.SendMediaPlayPause();
        }
    }
}
