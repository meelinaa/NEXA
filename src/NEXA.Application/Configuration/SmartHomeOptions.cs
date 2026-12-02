using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace NEXA.Application.Configuration;

/// <summary>
/// The connection to a lamp in the smart home, for example through Home Assistant. It is off by default.
/// </summary>
public class SmartHomeOptions : IValidatableObject
{
    /// <summary>
    /// Whether the smart home mode can be switched on with the key 7.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The MQTT server, for example the address of Home Assistant.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// The port of the MQTT server.
    /// </summary>
    [Range(1, 65535)]
    public int Port { get; set; } = 1883;

    /// <summary>
    /// The topic of the lamp. Home Assistant reads JSON commands like <c>{"state":"ON"}</c> there.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Topic { get; set; } = "nexa/light/set";

    /// <summary>
    /// The name of the login in the Windows Credential Manager. Without such a login, NEXA connects without one.
    /// </summary>
    public string CredentialName { get; set; } = "NEXA/MQTT";

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && string.IsNullOrWhiteSpace(Host))
        {
            yield return new ValidationResult("The smart home is switched on, but SmartHome:Host is empty.", [nameof(Host)]);
        }
    }
}
