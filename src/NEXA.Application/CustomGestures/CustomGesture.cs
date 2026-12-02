using System.Text.Json.Serialization;
using NEXA.Domain.Gestures.Custom;

namespace NEXA.Application.CustomGestures;

/// <summary>
/// A gesture that the user recorded: a shape of the hand and what happens when it is held.
/// </summary>
/// <param name="Name">The name, for example "Gesture 1".</param>
/// <param name="Template">The shape of the hand.</param>
/// <param name="Action">What happens.</param>
public sealed record CustomGesture(string Name, HandTemplate Template, CustomAction Action);

/// <summary>
/// What an own gesture does: exactly one of three things. The file stores it as JSON, and the shape of the JSON
/// object decides which of the three it is.
/// </summary>
[JsonUnion(TypeClassifier = typeof(JsonUnionTypeStructuralClassifier))]
public union CustomAction(KeyAction, ProgramAction, MediaAction);

/// <summary>
/// Presses keys, for example <c>Ctrl+Shift+S</c>.
/// </summary>
/// <param name="Keys">The keys, as in the profiles.</param>
public sealed record KeyAction(string Keys);

/// <summary>
/// Starts a program or opens a file or an address.
/// </summary>
/// <param name="Path">The program, the file or the address.</param>
public sealed record ProgramAction(string Path);

/// <summary>
/// Presses a media key.
/// </summary>
/// <param name="Media">The media key.</param>
public sealed record MediaAction(MediaKey Media);

/// <summary>
/// The media keys an own gesture can press.
/// </summary>
public enum MediaKey
{
    /// <summary>Play or pause.</summary>
    PlayPause,

    /// <summary>The next title.</summary>
    Next,

    /// <summary>The previous title.</summary>
    Previous
}
