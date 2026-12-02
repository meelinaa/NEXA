using System;
using System.Collections.Generic;
using System.Linq;

namespace NEXA.Domain.Calibration;

/// <summary>
/// The settings that fit the hand of the user. Every value has fixed limits, because a stronger filter or a larger
/// click radius also makes the pointer slower or less exact.
/// </summary>
/// <param name="MarginPercent">The share of the camera image on each side that is not needed to reach the screen edge.</param>
/// <param name="DwellRadiusPixels">How far the resting pointer may tremble before a dwell click starts again.</param>
/// <param name="DwellClickMilliseconds">How long the pointer must rest for a click.</param>
/// <param name="MinCutoffFrequency">The cutoff of the 1€ filter. Lower values smooth more.</param>
/// <param name="Tremor">The measured trembling as the standard deviation in palm sizes.</param>
public sealed record CalibrationResult(
    float MarginPercent,
    float DwellRadiusPixels,
    int DwellClickMilliseconds,
    double MinCutoffFrequency,
    double Tremor)
{
    /// <summary>The smallest and largest margin.</summary>
    public const float MinMargin = 0.05f, MaxMargin = 0.30f;

    /// <summary>The smallest and largest click radius in pixels.</summary>
    public const float MinRadius = 28f, MaxRadius = 80f;

    /// <summary>The shortest and longest rest for a click.</summary>
    public const int MinDwell = 850, MaxDwell = 2000;

    /// <summary>The smallest and largest cutoff of the filter.</summary>
    public const double MinCutoff = 0.3, MaxCutoff = 1.2;

    /// <summary>
    /// The trembling of a steady hand, in palm sizes. Up to this value, the normal settings stay.
    /// </summary>
    public const double SteadyTremor = 0.01;

    /// <summary>
    /// Computes the settings from the measurements at the four corners.
    /// </summary>
    /// <param name="corners">The four corners.</param>
    /// <param name="frameWidth">The width of the camera image.</param>
    /// <param name="frameHeight">The height of the camera image.</param>
    /// <returns>The settings, each within its limits.</returns>
    public static CalibrationResult FromMeasurements(IReadOnlyList<CornerMeasurement> corners, int frameWidth, int frameHeight)
    {
        double tremor = corners.Average(corner => corner.Tremor);
        double extra = Math.Max(0.0, tremor - SteadyTremor);

        // The reached area is mapped to the whole screen, so its distance to the image edges becomes the margin
        double left = corners.Min(corner => corner.Position.X) / frameWidth;
        double right = 1.0 - corners.Max(corner => corner.Position.X) / frameWidth;
        double top = corners.Min(corner => corner.Position.Y) / frameHeight;
        double bottom = 1.0 - corners.Max(corner => corner.Position.Y) / frameHeight;
        double margin = (left + right + top + bottom) / 4.0;

        return new CalibrationResult(
            (float)Math.Clamp(margin, MinMargin, MaxMargin),
            (float)Math.Clamp(MinRadius + extra * 1500.0, MinRadius, MaxRadius),
            (int)Math.Clamp(MinDwell + extra * 10_000.0, MinDwell, MaxDwell),
            Math.Clamp(MaxCutoff - extra * 30.0, MinCutoff, MaxCutoff),
            tremor);
    }
}
