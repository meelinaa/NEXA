using System.ComponentModel.DataAnnotations;

namespace NEXA.Application.Configuration;

/// <summary>
/// Mathematical signal smoothing and 1€-filter configuration options.
/// </summary>
public class FilterOptions
{
    /// <summary>
    /// Minimum cutoff frequency in Hz for jitter suppression when motionless. Default is 1.2 Hz.
    /// </summary>
    [Range(0.01, 60.0)]
    public double MinCutoffFrequency { get; set; } = 1.2;

    /// <summary>
    /// Speed adaptation coefficient beta for lag-free rapid motion tracking. Default is 0.05.
    /// </summary>
    [Range(0.0, 100.0)]
    public double BetaSpeedCoefficient { get; set; } = 0.05;

    /// <summary>
    /// How many milliseconds the pointer looks ahead of the hand. 0 switches the prediction off, which is the default
    /// until it has been tried with a real camera. 30 to 50 make up for a part of the delay.
    /// </summary>
    [Range(0, 100)]
    public int PredictionMilliseconds { get; set; }
}
