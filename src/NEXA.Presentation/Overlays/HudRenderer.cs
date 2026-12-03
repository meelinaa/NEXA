using System;
using System.Collections.Generic;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Renderer responsible for drawing the semi-transparent telemetry HUD card with live FPS, filter states, and dynamic status indicators.
/// <para>
/// <b>What it is:</b> Decoupled visual telemetry HUD presenter querying <see cref="IHudStatusProvider"/> abstractions.
/// </para>
/// </summary>
public class HudRenderer
{
    private const double StatusFontScale = 0.36;
    private const int TextX = 20;

    private const int LineHeight = 18;
    private const int FirstLineY = 66;

    private static readonly Rect Area = new(10, 10, 390, 256);

    /// <summary>
    /// The widest status line that fits into the HUD, in pixels.
    /// </summary>
    internal static readonly int MaxStatusWidth = Area.Right - TextX - 5;

    /// <summary>
    /// Gets or sets a value indicating whether the HUD is drawn.
    /// </summary>
    public bool IsVisible { get; set; } = true;

    /// <summary>
    /// Renders the complete telemetry HUD card onto the specified camera image frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="fps">The current measured frames per second.</param>
    /// <param name="handsCount">Number of currently detected tracked hands.</param>
    /// <param name="smoothed">Whether OneEuroFilter smoothing is active.</param>
    /// <param name="statusProviders">Collection of status line providers decoupled via <see cref="IHudStatusProvider"/>.</param>
    /// <param name="profile">Optional name of the program whose profile applies now.</param>
    /// <param name="hint">Optional last line, for example how to show all gestures.</param>
    public void Render(
        Mat frame,
        double fps,
        int handsCount,
        bool smoothed,
        IEnumerable<IHudStatusProvider> statusProviders,
        string? profile = null,
        string? hint = null)
    {
        if (!IsVisible)
        {
            return;
        }

        List<IHudStatusProvider> providers = [.. statusProviders];
        Rect area = GetArea(providers.Count + (hint == null ? 0 : 1));
        TranslucentBox.Fill(frame, area, new Scalar(10, 10, 15), 0.7);
        Cv2.Rectangle(frame, area, new Scalar(0, 220, 255), 1);

        OverlayText.Draw(
            frame, "NEXA HAND MOUSE & WINDOWS (ONNX)", new Point(TextX, 28), 0.48, new Scalar(0, 255, 255));

        string mainStatus = $"FPS: {fps:F1} | Hands: {handsCount} | Filter: {(smoothed ? "ON" : "OFF")}";
        if (!string.IsNullOrEmpty(profile))
        {
            mainStatus = Shorten($"{mainStatus} | Profile: {profile}");
        }

        OverlayText.Draw(frame, mainStatus, new Point(TextX, 48), StatusFontScale, new Scalar(255, 255, 255));

        int y = FirstLineY;
        foreach (IHudStatusProvider provider in providers)
        {
            OverlayText.Draw(frame, Shorten(provider.GetStatusText()), new Point(TextX, y),
                StatusFontScale, provider.GetStatusColor());

            y += LineHeight;
        }

        if (hint != null)
        {
            OverlayText.Draw(frame, Shorten(hint), new Point(TextX, y), StatusFontScale, new Scalar(0, 220, 255));
        }
    }

    /// <summary>
    /// Returns the area of the HUD. It grows with the number of status lines, so that new gestures still fit.
    /// </summary>
    /// <param name="lines">The number of status lines.</param>
    /// <returns>The area in pixels.</returns>
    internal static Rect GetArea(int lines)
    {
        int bottom = FirstLineY + (lines - 1) * LineHeight + 20;
        return Area with { Height = Math.Max(Area.Height, bottom - Area.Top) };
    }

    /// <summary>
    /// Shortens a status line until it fits into the HUD. Some lines contain window titles, which can be long.
    /// </summary>
    /// <param name="text">The status line.</param>
    /// <returns>The same line, or the beginning of it followed by three dots.</returns>
    internal static string Shorten(string text)
    {
        string result = text;
        for (int length = text.Length; GetWidth(result) > MaxStatusWidth; length--)
        {
            result = text[..length] + "...";
        }

        return result;
    }

    /// <summary>
    /// Returns the width of a status line.
    /// </summary>
    /// <param name="text">The status line.</param>
    /// <returns>The width in pixels.</returns>
    internal static int GetWidth(string text)
    {
        return OverlayText.GetSize(text, StatusFontScale).Width;
    }
}
