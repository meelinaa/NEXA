using System;
using NEXA.Domain.Practice;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Shows the current exercise of the practice at the bottom of the camera image.
/// </summary>
public static class PracticeRenderer
{
    private static readonly Scalar Color = new(120, 255, 180);
    private static readonly Scalar HintColor = new(80, 220, 255);

    /// <summary>
    /// Returns the text for a hint. The compiler reports this <c>switch</c> expression if a hint is missing.
    /// </summary>
    /// <param name="hint">The hint.</param>
    /// <returns>A short text.</returns>
    public static string GetText(PracticeHint hint) => hint switch
    {
        ShowHandHint => "Show your hand to the camera",
        ChangePoseHint pose => $"Make this shape: {pose.Wanted}",
        MoveFurtherHint move => $"Move further or faster ({move.Reached:P0} of the way)",
        StayLevelHint => "Move straight to the side, not up or down",
        HoldStillHint hold => $"Hold still ({hold.Progress:P0})",
        ShowBothHandsHint => "Show both hands",
        DoneHint => "Well done!"
    };

    /// <summary>
    /// Draws the exercise.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <param name="number">The number of the exercise, starting at 1.</param>
    /// <param name="count">The number of exercises.</param>
    /// <param name="title">The title of the exercise.</param>
    /// <param name="instruction">What to do.</param>
    /// <param name="hint">Why it does not work yet, or that it worked.</param>
    public static void Render(Mat frame, int number, int count, string title, string instruction, PracticeHint hint)
    {
        Rect panel = new(0, frame.Height - 110, frame.Width, 110);
        TranslucentBox.Fill(frame, panel, new Scalar(15, 15, 20), 0.8);
        OverlayText.Draw(frame, $"PRACTICE {number}/{count}: {title}", new Point(20, panel.Y + 30), 0.7, Color, 2);
        OverlayText.Draw(frame, instruction, new Point(20, panel.Y + 60), 0.55, Scalar.White, 1);
        OverlayText.Draw(frame, GetText(hint), new Point(20, panel.Y + 92), 0.6, hint is DoneHint ? Color : HintColor, 2);

        double? progress = hint switch
        {
            MoveFurtherHint move => move.Reached,
            HoldStillHint hold => hold.Progress,
            _ => null
        };

        if (progress is { } value)
        {
            int width = (int)((frame.Width - 40) * Math.Clamp(value, 0, 1));
            Cv2.Rectangle(frame, new Rect(20, panel.Y + 100, width, 6), HintColor, -1);
        }
    }

    /// <summary>
    /// Draws the end of the practice.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <param name="text">The summary.</param>
    public static void RenderSummary(Mat frame, string text)
    {
        Rect panel = new(0, frame.Height - 70, frame.Width, 70);
        TranslucentBox.Fill(frame, panel, new Scalar(15, 15, 20), 0.8);
        OverlayText.Draw(frame, text, new Point(20, panel.Y + 42), 0.65, Color, 2);
    }
}
