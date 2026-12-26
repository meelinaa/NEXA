using System;
using System.Collections.Generic;
using NEXA.Domain.Abstractions;
using NEXA.Infrastructure.Adapters.Output.Native;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Specialized adapter responsible for Windows shortcut key synthesis, media playback control, and workstation security lock.
/// <para>
/// <b>What it is:</b> Dedicated keyboard event generator using Win32 <c>keybd_event</c> and <c>LockWorkStation</c>.
/// </para>
/// </summary>
public static class Win32KeyboardAdapter
{
    /// <summary>
    /// Injects a global Windows hardware media key event (VK_MEDIA_PLAY_PAUSE = 0xB3) to toggle audio/video playback.
    /// </summary>
    public static void SendMediaPlayPause()
    {
        Win32NativeInterop.keybd_event(0xB3, 0, 0x0001, UIntPtr.Zero); // VK_MEDIA_PLAY_PAUSE down
        Win32NativeInterop.keybd_event(0xB3, 0, 0x0001 | 0x0002, UIntPtr.Zero); // VK_MEDIA_PLAY_PAUSE up
    }

    /// <summary>
    /// Injects the media key for the next title (VK_MEDIA_NEXT_TRACK = 0xB0) or the previous one (VK_MEDIA_PREV_TRACK = 0xB1).
    /// </summary>
    /// <param name="forward">Whether to play the next title.</param>
    public static void SkipTrack(bool forward)
    {
        byte key = forward ? (byte)0xB0 : (byte)0xB1;
        Win32NativeInterop.keybd_event(key, 0, 0x0001, UIntPtr.Zero); // Key down
        Win32NativeInterop.keybd_event(key, 0, 0x0001 | 0x0002, UIntPtr.Zero); // Key up
    }

    /// <summary>
    /// Zooms with Ctrl and the mouse wheel. One step is one notch of the wheel.
    /// </summary>
    /// <param name="steps">The zoom steps. Positive values zoom in.</param>
    public static void Zoom(int steps)
    {
        Zoom(steps, SetControl, Win32MouseAdapter.Scroll);
    }

    /// <summary>
    /// Zooms with the given functions. Ctrl is released in any case, so that it never stays pressed.
    /// </summary>
    /// <param name="steps">The zoom steps. Positive values zoom in.</param>
    /// <param name="setControl">Presses Ctrl (<c>true</c>) or releases it (<c>false</c>).</param>
    /// <param name="scroll">Turns the mouse wheel by the given amount.</param>
    internal static void Zoom(int steps, Action<bool> setControl, Action<int> scroll)
    {
        if (steps == 0)
        {
            return;
        }

        setControl(true);
        try
        {
            scroll(steps * 120); // WHEEL_DELTA
        }
        finally
        {
            setControl(false);
        }
    }

    private static void SetControl(bool pressed)
    {
        Win32NativeInterop.keybd_event(0x11, 0, pressed ? 0u : 0x0002u, UIntPtr.Zero); // VK_CONTROL
    }

    /// <summary>
    /// Presses a key together with its modifiers. All keys are released again, also after an error.
    /// </summary>
    /// <param name="keys">The key and the modifiers.</param>
    public static void SendKeys(KeyCombination keys)
    {
        SendKeys(keys, (key, pressed) => Win32NativeInterop.keybd_event(key, 0, GetFlags(key, pressed), UIntPtr.Zero));
    }

    /// <summary>
    /// Presses a key together with its modifiers with the given function.
    /// </summary>
    /// <param name="keys">The key and the modifiers.</param>
    /// <param name="setKey">Presses (<c>true</c>) or releases (<c>false</c>) one virtual key.</param>
    internal static void SendKeys(KeyCombination keys, Action<byte, bool> setKey)
    {
        byte[] modifiers = [.. GetModifierKeys(keys.Modifiers)];
        int pressed = 0;
        try
        {
            foreach (byte modifier in modifiers)
            {
                setKey(modifier, true);
                pressed++;
            }

            setKey(keys.Key, true);
            setKey(keys.Key, false);
        }
        finally
        {
            // Released in reverse order, and only the ones that were pressed
            for (int i = pressed - 1; i >= 0; i--)
            {
                setKey(modifiers[i], false);
            }
        }
    }

    private static IEnumerable<byte> GetModifierKeys(KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            yield return 0x11; // VK_CONTROL
        }

        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            yield return 0x12; // VK_MENU
        }

        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            yield return 0x10; // VK_SHIFT
        }

        if (modifiers.HasFlag(KeyModifiers.Windows))
        {
            yield return 0x5B; // VK_LWIN
        }
    }

    // Arrow keys and the keys around them need the flag for extended keys, otherwise Windows reads them as the number pad
    private static uint GetFlags(byte key, bool pressed)
    {
        bool extended = key is >= 0x21 and <= 0x2E or 0x5B or >= 0xB0 and <= 0xB3;
        return (extended ? 0x0001u : 0u) | (pressed ? 0u : 0x0002u);
    }

    /// <summary>
    /// Locks the Windows desktop workstation immediately (equivalent to Win + L).
    /// </summary>
    public static void LockWorkstation()
    {
        Win32NativeInterop.LockWorkStation();
    }

    /// <summary>
    /// Shows the virtual desktop on the left or on the right (Ctrl + Windows key + arrow key).
    /// </summary>
    /// <param name="toTheRight">Whether to show the desktop on the right.</param>
    public static void SwitchDesktop(bool toTheRight)
    {
        byte arrow = toTheRight ? (byte)0x27 : (byte)0x25; // VK_RIGHT or VK_LEFT
        Win32NativeInterop.keybd_event(0x11, 0, 0, UIntPtr.Zero); // VK_CONTROL down
        Win32NativeInterop.keybd_event(0x5B, 0, 0x0001, UIntPtr.Zero); // VK_LWIN down
        Win32NativeInterop.keybd_event(arrow, 0, 0x0001, UIntPtr.Zero); // Arrow down
        Win32NativeInterop.keybd_event(arrow, 0, 0x0001 | 0x0002, UIntPtr.Zero); // Arrow up
        Win32NativeInterop.keybd_event(0x5B, 0, 0x0001 | 0x0002, UIntPtr.Zero); // VK_LWIN up
        Win32NativeInterop.keybd_event(0x11, 0, 0x0002, UIntPtr.Zero); // VK_CONTROL up
    }

    /// <summary>
    /// Injects an Undo shortcut into the active application (Ctrl + Z).
    /// </summary>
    public static void SendUndo()
    {
        Win32NativeInterop.keybd_event(0x11, 0, 0, UIntPtr.Zero); // VK_CONTROL down
        Win32NativeInterop.keybd_event(0x5A, 0, 0, UIntPtr.Zero); // 'Z' down
        Win32NativeInterop.keybd_event(0x5A, 0, 0x0002, UIntPtr.Zero); // 'Z' up
        Win32NativeInterop.keybd_event(0x11, 0, 0x0002, UIntPtr.Zero); // VK_CONTROL up
    }

    /// <summary>
    /// Injects a Redo shortcut into the active application (Ctrl + Y).
    /// </summary>
    public static void SendRedo()
    {
        Win32NativeInterop.keybd_event(0x11, 0, 0, UIntPtr.Zero); // VK_CONTROL down
        Win32NativeInterop.keybd_event(0x59, 0, 0, UIntPtr.Zero); // 'Y' down
        Win32NativeInterop.keybd_event(0x59, 0, 0x0002, UIntPtr.Zero); // 'Y' up
        Win32NativeInterop.keybd_event(0x11, 0, 0x0002, UIntPtr.Zero); // VK_CONTROL up
    }
}
