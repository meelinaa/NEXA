using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Profiles;

namespace NEXA.Application.Configuration;

/// <summary>
/// The settings of the gestures for one program.
/// </summary>
public class ProfileOptions : IValidatableObject
{
    /// <summary>
    /// The name of the program as in the task manager, for example <c>POWERPNT</c> or <c>chrome</c>. ".exe" may be added.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string App { get; set; } = string.Empty;

    /// <summary>
    /// The names of the gestures that are switched off in this program, for example <c>Scroll</c>.
    /// </summary>
    public List<string> Off { get; set; } = [];

    /// <summary>
    /// The keys that replace actions in this program, for example <c>"DesktopSwitch.Right": "Right"</c>.
    /// </summary>
    public Dictionary<string, string> Keys { get; set; } = [];

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach ((string action, string keys) in Keys)
        {
            if (!ProfileActions.All.Contains(action))
            {
                yield return new ValidationResult(
                    $"The profile for {App} uses the unknown action '{action}'. Known actions: {string.Join(", ", ProfileActions.All)}.",
                    [nameof(Keys)]);
            }

            if (!KeyCombination.TryParse(keys, out _))
            {
                yield return new ValidationResult(
                    $"The profile for {App} uses '{keys}' for {action}, which is not a key. Examples: Right, Alt+Left, Ctrl+Plus, F5.",
                    [nameof(Keys)]);
            }
        }
    }
}
