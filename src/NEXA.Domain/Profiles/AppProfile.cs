using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using NEXA.Domain.Abstractions;

namespace NEXA.Domain.Profiles;

/// <summary>
/// What the gestures do while a certain program is in front: some are switched off, and some actions send other keys.
/// </summary>
public sealed class AppProfile
{
    /// <summary>
    /// The profile for all programs without their own profile. It changes nothing.
    /// </summary>
    public static readonly AppProfile Default = new(string.Empty, [], new Dictionary<string, KeyCombination>());

    /// <summary>
    /// Initializes a new instance of the <see cref="AppProfile"/> class.
    /// </summary>
    /// <param name="app">The name of the program, as in the task manager without ".exe", for example <c>POWERPNT</c>.</param>
    /// <param name="off">The names of the gestures that are switched off in this program.</param>
    /// <param name="keys">The keys that replace actions. The names come from <see cref="ProfileActions"/>.</param>
    public AppProfile(string app, IEnumerable<string> off, IReadOnlyDictionary<string, KeyCombination> keys)
    {
        App = NormalizeApp(app);
        Off = off.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        Keys = keys.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        foreach (string action in Keys.Keys)
        {
            if (!ProfileActions.All.Contains(action))
            {
                throw new ArgumentException(
                    $"The profile for {App} uses the unknown action '{action}'. Known actions: {string.Join(", ", ProfileActions.All)}.",
                    nameof(keys));
            }
        }
    }

    /// <summary>
    /// Gets the name of the program, or an empty text for <see cref="Default"/>.
    /// </summary>
    public string App { get; }

    /// <summary>
    /// Gets the names of the gestures that are switched off in this program.
    /// </summary>
    public FrozenSet<string> Off { get; }

    /// <summary>
    /// Gets the keys that replace actions.
    /// </summary>
    public FrozenDictionary<string, KeyCombination> Keys { get; }

    /// <summary>
    /// Removes ".exe" and spaces, so that "powerpnt.exe" and "POWERPNT" are the same program.
    /// </summary>
    /// <param name="app">The name of the program.</param>
    /// <returns>The name without ".exe".</returns>
    public static string NormalizeApp(string? app)
    {
        string name = (app ?? string.Empty).Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    /// <summary>
    /// Returns the keys that replace an action in this program.
    /// </summary>
    /// <param name="action">The action, see <see cref="ProfileActions"/>.</param>
    /// <param name="keys">The keys, if the profile replaces the action.</param>
    /// <returns><c>true</c> if the action is replaced.</returns>
    public bool TryGetKeys(string action, out KeyCombination keys)
    {
        return Keys.TryGetValue(action, out keys);
    }
}

/// <summary>
/// The actions that a profile can replace with other keys.
/// </summary>
public static class ProfileActions
{
    /// <summary>A swipe with three fingers to the right, which normally shows the desktop on the left.</summary>
    public const string DesktopLeft = "DesktopSwitch.Left";

    /// <summary>A swipe with three fingers to the left, which normally shows the desktop on the right.</summary>
    public const string DesktopRight = "DesktopSwitch.Right";

    /// <summary>The thumb to the left, which normally plays the previous title.</summary>
    public const string TrackPrevious = "TrackSkip.Previous";

    /// <summary>The thumb to the right, which normally plays the next title.</summary>
    public const string TrackNext = "TrackSkip.Next";

    /// <summary>Two pinches moving apart, which normally zoom in with Ctrl and the mouse wheel.</summary>
    public const string ZoomIn = "PinchZoom.In";

    /// <summary>Two pinches moving together, which normally zoom out with Ctrl and the mouse wheel.</summary>
    public const string ZoomOut = "PinchZoom.Out";

    /// <summary>
    /// Gets all actions.
    /// </summary>
    public static FrozenSet<string> All { get; } =
        new[] { DesktopLeft, DesktopRight, TrackPrevious, TrackNext, ZoomIn, ZoomOut }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
