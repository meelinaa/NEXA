using NEXA.Domain.Calibration;

namespace NEXA.Application.Configuration;

/// <summary>
/// Replaces the settings from <c>appsettings.json</c> with the values of the calibration.
/// </summary>
public static class CalibrationSettings
{
    /// <summary>
    /// Takes over the values of the calibration. Each value is kept within its limits again, so that a changed file
    /// cannot make the pointer unusable.
    /// </summary>
    /// <param name="configuration">The settings from <c>appsettings.json</c>.</param>
    /// <param name="result">The saved calibration.</param>
    public static void Apply(NexaConfiguration configuration, CalibrationResult result)
    {
        configuration.Gestures.ScreenComfortMarginPercent =
            System.Math.Clamp(result.MarginPercent, CalibrationResult.MinMargin, CalibrationResult.MaxMargin);
        configuration.Gestures.DwellRadiusPixels =
            System.Math.Clamp(result.DwellRadiusPixels, CalibrationResult.MinRadius, CalibrationResult.MaxRadius);
        configuration.Gestures.DwellClickMilliseconds =
            System.Math.Clamp(result.DwellClickMilliseconds, CalibrationResult.MinDwell, CalibrationResult.MaxDwell);
        configuration.Filtering.MinCutoffFrequency =
            System.Math.Clamp(result.MinCutoffFrequency, CalibrationResult.MinCutoff, CalibrationResult.MaxCutoff);
    }
}
