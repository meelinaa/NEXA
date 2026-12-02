using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.Extensions.Configuration;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using Serilog;

namespace NEXA.Startup;

/// <summary>
/// Reads the settings from appsettings.json and checks them before NEXA starts.
/// </summary>
public static class ConfigurationLoader
{
    private const string FileName = "appsettings.json";

    /// <summary>
    /// Loads the settings. Values that are not in the file keep their defaults. The file itself is optional.
    /// </summary>
    /// <param name="directory">The directory that contains appsettings.json.</param>
    /// <returns>The checked settings.</returns>
    /// <exception cref="InvalidOperationException">The file contains an unknown setting or an invalid value.</exception>
    public static NexaConfiguration Load(string directory)
    {
        NexaConfiguration configuration = new();

        new ConfigurationBuilder()
            .SetBasePath(directory)
            .AddJsonFile(FileName, optional: true)
            .Build()
            .GetSection(NexaConfiguration.SectionName)
            .Bind(configuration, options => options.ErrorOnUnknownConfiguration = true); // Reports typos in setting names

        Validate(configuration);
        return configuration;
    }

    /// <summary>
    /// Takes over the values of a saved calibration, if there is one.
    /// </summary>
    /// <param name="configuration">The settings from <c>appsettings.json</c>.</param>
    /// <param name="store">Where the calibration is saved.</param>
    /// <returns><c>true</c> if a calibration was applied.</returns>
    public static bool ApplyCalibration(NexaConfiguration configuration, ICalibrationStore store)
    {
        if (store.Load() is not { } calibration)
        {
            return false;
        }

        CalibrationSettings.Apply(configuration, calibration);
        Log.ForContext(typeof(ConfigurationLoader)).Information(
            "The calibration is used: click radius {Radius:0} px, rest {Dwell} ms, margin {Margin:P0}",
            calibration.DwellRadiusPixels, calibration.DwellClickMilliseconds, calibration.MarginPercent);
        return true;
    }

    private static void Validate(NexaConfiguration configuration)
    {
        List<ValidationResult> errors = [];
        object[] sections = [configuration.Camera, configuration.Tracking, configuration.Gestures, configuration.Filtering, configuration.SmartHome, configuration.Obs, .. configuration.Profiles];

        foreach (object section in sections)
        {
            Validator.TryValidateObject(section, new ValidationContext(section), errors, validateAllProperties: true);
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"Invalid settings in {FileName}: {string.Join(" ", errors.Select(e => e.ErrorMessage))}");
        }
    }
}
