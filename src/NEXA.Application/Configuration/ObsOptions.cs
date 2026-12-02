using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace NEXA.Application.Configuration;

/// <summary>
/// The connection to the WebSocket server of OBS. It is off by default.
/// </summary>
public class ObsOptions : IValidatableObject
{
    /// <summary>
    /// Whether the OBS mode is on at the start. It can also be switched with the key 8.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The PC on which OBS runs, usually <c>localhost</c>. Without it, NEXA never opens a connection.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// The port of the WebSocket server in OBS.
    /// </summary>
    [Range(1, 65535)]
    public int Port { get; set; } = 4455;

    /// <summary>
    /// The scenes for one, two and three fingers, separated by commas. It is a text and not a list, because the
    /// settings would add a list from the file to the list in the code.
    /// </summary>
    public string Scenes { get; set; } = "Scene 1, Scene 2, Scene 3";

    /// <summary>
    /// The name of the login in the Windows Credential Manager. Only its password is used.
    /// </summary>
    public string CredentialName { get; set; } = "NEXA/OBS";

    /// <summary>
    /// Returns the names of the scenes.
    /// </summary>
    /// <returns>Up to three names.</returns>
    public IReadOnlyList<string> GetScenes()
    {
        return Scenes.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
    }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && string.IsNullOrWhiteSpace(Host))
        {
            yield return new ValidationResult("The OBS mode is switched on, but Obs:Host is empty.", [nameof(Host)]);
        }

        if (GetScenes().Count is 0 or > 3)
        {
            yield return new ValidationResult("Obs:Scenes needs one to three scene names, separated by commas.", [nameof(Scenes)]);
        }
    }
}
