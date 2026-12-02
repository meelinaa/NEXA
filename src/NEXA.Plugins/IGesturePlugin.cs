using System;
using System.Collections.Generic;
using System.Numerics;

namespace NEXA.Plugins;

/// <summary>
/// A gesture from another developer. NEXA calls it once for every camera image.
/// <para>
/// <b>Rights:</b> A plugin runs in the process of NEXA and has all its rights. Only plugins from trusted sources belong
/// into the plugin folder. If a plugin fails in three images in a row, NEXA switches it off, and the other gestures go
/// on.
/// </para>
/// </summary>
public interface IGesturePlugin
{
    /// <summary>
    /// Gets the name, which NEXA shows in the HUD and in the log.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Checks the hands of the current image and performs an action when the gesture is complete.
    /// </summary>
    /// <param name="frame">The hands and the time of the image.</param>
    /// <param name="actions">What the plugin can do.</param>
    void OnFrame(PluginFrame frame, IPluginActions actions);

    /// <summary>
    /// Forgets everything in progress, for example during the emergency stop. It can be called in every image.
    /// </summary>
    void Reset();
}

/// <summary>
/// What a plugin can do. The list is deliberately short.
/// </summary>
public interface IPluginActions
{
    /// <summary>
    /// Presses keys, for example <c>Ctrl+Shift+S</c>. Invalid keys are ignored.
    /// </summary>
    /// <param name="keys">The keys, as in the profiles of NEXA.</param>
    void PressKeys(string keys);

    /// <summary>
    /// Shows a short message in the camera window.
    /// </summary>
    /// <param name="text">The message.</param>
    void ShowMessage(string text);
}

/// <summary>
/// The hands of one camera image.
/// </summary>
/// <param name="Time">The time since NEXA started.</param>
/// <param name="Width">The width of the image in pixels.</param>
/// <param name="Height">The height of the image in pixels.</param>
/// <param name="Hands">The visible hands.</param>
public sealed record PluginFrame(TimeSpan Time, int Width, int Height, IReadOnlyList<PluginHand> Hands);

/// <summary>
/// A hand with its 21 points in pixels, in the order of MediaPipe: 0 is the wrist, 4 the thumb tip, 8 the index
/// fingertip, 12, 16 and 20 the other fingertips.
/// </summary>
/// <param name="Id">The number of the hand, which stays the same while it is visible.</param>
/// <param name="IsPrimary">Whether it is the hand that controls the pointer.</param>
/// <param name="IsLeft">Whether the model sees a left hand.</param>
/// <param name="Points">The 21 points.</param>
/// <param name="Pose">The pose that NEXA recognized, for example "Pointing" or "Fist".</param>
public sealed record PluginHand(int Id, bool IsPrimary, bool IsLeft, IReadOnlyList<Vector2> Points, string Pose);
