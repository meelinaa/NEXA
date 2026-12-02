using System.Collections.Generic;

namespace NEXA.Application.Configuration;

/// <summary>
/// Root application configuration container binding all subsystem settings from appsettings.json.
/// </summary>
public class NexaConfiguration
{
    /// <summary>
    /// Configuration section key name in appsettings.json.
    /// </summary>
    public const string SectionName = "Nexa";

    /// <summary>
    /// Camera capture settings.
    /// </summary>
    public CameraOptions Camera { get; set; } = new();

    /// <summary>
    /// Machine learning tracking and model settings.
    /// </summary>
    public TrackingOptions Tracking { get; set; } = new();

    /// <summary>
    /// Domain gesture recognition settings.
    /// </summary>
    public GestureOptions Gestures { get; set; } = new();

    /// <summary>
    /// 1€-filter signal smoothing settings.
    /// </summary>
    public FilterOptions Filtering { get; set; } = new();

    /// <summary>
    /// Gets or sets the profiles for single programs. A program without a profile uses the normal settings.
    /// </summary>
    public List<ProfileOptions> Profiles { get; set; } = [];

    /// <summary>
    /// Gets or sets the connection to a lamp in the smart home.
    /// </summary>
    public SmartHomeOptions SmartHome { get; set; } = new();

    /// <summary>
    /// Gets or sets the connection to OBS.
    /// </summary>
    public ObsOptions Obs { get; set; } = new();
}
