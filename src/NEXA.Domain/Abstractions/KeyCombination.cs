using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace NEXA.Domain.Abstractions;

/// <summary>
/// A key together with the keys that are held down with it, for example <c>Ctrl+Shift+Right</c>.
/// </summary>
/// <param name="Modifiers">The keys that are held down.</param>
/// <param name="Key">The virtual key code of Windows.</param>
public readonly record struct KeyCombination(KeyModifiers Modifiers, byte Key)
{
    private static readonly FrozenDictionary<string, byte> Names = CreateNames();

    /// <summary>
    /// Reads a combination such as <c>Alt+Left</c>, <c>Ctrl+Plus</c> or <c>F5</c>. Upper and lower case do not matter.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="combination">The combination, if the text is valid.</param>
    /// <returns><c>true</c> if the text names exactly one key and only known modifiers.</returns>
    public static bool TryParse(string? text, out KeyCombination combination)
    {
        combination = default;
        string[] parts = (text ?? string.Empty).Split('+', StringSplitOptions.TrimEntries);
        KeyModifiers modifiers = KeyModifiers.None;
        foreach (string part in parts[..^1])
        {
            KeyModifiers modifier = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => KeyModifiers.Control,
                "ALT" => KeyModifiers.Alt,
                "SHIFT" => KeyModifiers.Shift,
                "WIN" or "WINDOWS" => KeyModifiers.Windows,
                _ => KeyModifiers.None
            };

            if (modifier == KeyModifiers.None || modifiers.HasFlag(modifier))
            {
                return false;
            }

            modifiers |= modifier;
        }

        if (!Names.TryGetValue(parts[^1], out byte key))
        {
            return false;
        }

        combination = new KeyCombination(modifiers, key);
        return true;
    }

    /// <summary>
    /// Reads a combination and names the problem if the text is not valid.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The combination.</returns>
    /// <exception cref="FormatException">The text is not a valid combination.</exception>
    public static KeyCombination Parse(string text)
    {
        return TryParse(text, out KeyCombination combination)
            ? combination
            : throw new FormatException($"'{text}' is not a key. Examples: Right, Alt+Left, Ctrl+Plus, F5.");
    }

    private static FrozenDictionary<string, byte> CreateNames()
    {
        Dictionary<string, byte> names = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Backspace"] = 0x08,
            ["Tab"] = 0x09,
            ["Enter"] = 0x0D,
            ["Escape"] = 0x1B,
            ["Space"] = 0x20,
            ["PageUp"] = 0x21,
            ["PageDown"] = 0x22,
            ["End"] = 0x23,
            ["Home"] = 0x24,
            ["Left"] = 0x25,
            ["Up"] = 0x26,
            ["Right"] = 0x27,
            ["Down"] = 0x28,
            ["Delete"] = 0x2E,
            ["Plus"] = 0xBB,
            ["Minus"] = 0xBD,
            ["MediaNext"] = 0xB0,
            ["MediaPrevious"] = 0xB1,
            ["MediaPlayPause"] = 0xB3
        };

        for (char letter = 'A'; letter <= 'Z'; letter++)
        {
            names[letter.ToString()] = (byte)letter;
        }

        for (char digit = '0'; digit <= '9'; digit++)
        {
            names[digit.ToString()] = (byte)digit;
        }

        for (int number = 1; number <= 24; number++)
        {
            names[$"F{number}"] = (byte)(0x6F + number);
        }

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// The keys that can be held down together with another key.
/// </summary>
[Flags]
public enum KeyModifiers
{
    /// <summary>
    /// No key.
    /// </summary>
    None = 0,

    /// <summary>
    /// The Ctrl key.
    /// </summary>
    Control = 1,

    /// <summary>
    /// The Alt key.
    /// </summary>
    Alt = 2,

    /// <summary>
    /// The Shift key.
    /// </summary>
    Shift = 4,

    /// <summary>
    /// The Windows key.
    /// </summary>
    Windows = 8
}
