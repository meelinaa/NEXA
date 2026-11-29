using System;
using System.Runtime.InteropServices;
using NEXA.Application.Abstractions;
using NEXA.Infrastructure.Adapters.Input;

namespace NEXA.Infrastructure.Adapters.Display;

/// <summary>
/// Reads the keys pressed in the NEXA window and processes its pending window messages.
/// <para>
/// <b>Why not Cv2.WaitKey?</b> Even <c>WaitKey(1)</c> takes about 15 ms on Windows, because it pauses the thread and
/// Windows rounds such a short pause up by default. That is longer than the whole image recognition on a fast PC.
/// OpenCV has a function that does not wait (<c>pollKey</c>), but OpenCvSharp does not include it.
/// </para>
/// </summary>
public sealed partial class Win32KeyboardEventSource : IKeyboardEventSource
{
    private const uint RemoveMessage = 1;
    private const uint CharacterMessage = 0x0102; // WM_CHAR
    private const nint RepeatFlag = 1 << 30;      // Set in LParam while the key is being held

    /// <inheritdoc/>
    public int PollKey()
    {
        while (PeekMessage(out WindowMessage message, IntPtr.Zero, 0, 0, RemoveMessage))
        {
            TranslateMessage(in message);
            DispatchMessage(in message);

            // Otherwise, holding P would switch the gestures on and off again and again
            if (message.Id == CharacterMessage && (message.LParam & RepeatFlag) == 0)
            {
                return (int)message.WParam;
            }
        }

        return -1;
    }

    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessage(out WindowMessage message, IntPtr window, uint firstId, uint lastId, uint options);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(in WindowMessage message);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial IntPtr DispatchMessage(in WindowMessage message);
}
