using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace NEXA.Application.Configuration;

/// <summary>
/// The rules for all settings. The start of NEXA and the settings window use the same rules, so a value that the
/// window accepts also works at the start.
/// </summary>
public static class ConfigurationRules
{
    /// <summary>
    /// Checks all sections of the settings.
    /// </summary>
    /// <param name="configuration">The settings.</param>
    /// <returns>A text for each problem, or an empty list.</returns>
    public static IReadOnlyList<string> Validate(NexaConfiguration configuration)
    {
        List<ValidationResult> errors = [];
        object[] sections =
        [
            configuration.Camera, configuration.Tracking, configuration.Gestures, configuration.Filtering,
            configuration.SmartHome, configuration.Obs, .. configuration.Profiles
        ];

        foreach (object section in sections)
        {
            Validator.TryValidateObject(section, new ValidationContext(section), errors, validateAllProperties: true);
        }

        return [.. errors.Select(error => error.ErrorMessage ?? "Invalid value")];
    }
}
