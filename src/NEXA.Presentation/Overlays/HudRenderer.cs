using System.Collections.Generic;
using NEXA.Domain.Abstractions;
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
    private const HersheyFonts Font = HersheyFonts.HersheySimplex;
    private const double StatusFontScale = 0.36;
    private const int TextX = 20;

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
    public void Render(
        Mat frame,
        double fps,
        int handsCount,
        bool smoothed,
        IEnumerable<IHudStatusProvider> statusProviders)
    {
        if (!IsVisible)
        {
            return;
        }

        using Mat overlay = frame.Clone();
        Cv2.Rectangle(overlay, Area, new Scalar(10, 10, 15), -1);
        Cv2.AddWeighted(overlay, 0.7, frame, 0.3, 0, frame);
        Cv2.Rectangle(frame, Area, new Scalar(0, 220, 255), 1);

        Cv2.PutText(frame, "NEXA HAND MOUSE & WINDOWS (ONNX)", new Point(TextX, 28),
            Font, 0.48, new Scalar(0, 255, 255), 1, LineTypes.AntiAlias);

        Cv2.PutText(frame, $"FPS: {fps:F1} | Hands: {handsCount} | Filter: {(smoothed ? "ON" : "OFF")}", new Point(TextX, 48),
            Font, StatusFontScale, new Scalar(255, 255, 255), 1, LineTypes.AntiAlias);

        int y = 66;
        foreach (IHudStatusProvider provider in statusProviders)
        {
            Cv2.PutText(frame, Shorten(provider.GetStatusText()), new Point(TextX, y),
                Font, StatusFontScale, provider.GetStatusColor(), 1, LineTypes.AntiAlias);

            y += 18;
        }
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
        return Cv2.GetTextSize(text, Font, StatusFontScale, 1, out _).Width;
    }
}
