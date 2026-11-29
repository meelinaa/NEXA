using System;
using System.Runtime.InteropServices;
using NEXA.Infrastructure.Adapters.Display;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Display;

/// <summary>
/// Unit tests for <see cref="Win32KeyboardEventSource"/>. The messages are sent to the thread of the test, so no window is needed.
/// </summary>
public sealed class Win32KeyboardEventSourceTests
{
    private const uint CharacterMessage = 0x0102; // WM_CHAR
    private const uint OtherMessage = 0x8000;     // WM_APP
    private const int RepeatFlag = 1 << 30;

    private readonly Win32KeyboardEventSource _keyboard = new();

    [Fact]
    public void WithoutAPressedKey_ReturnsMinusOne()
    {
        Assert.Equal(-1, _keyboard.PollKey());
    }

    [Fact]
    public void PressedKeys_AreReturnedOneByOne()
    {
        Post(OtherMessage, 'x');
        Post(CharacterMessage, 'q');
        Post(OtherMessage, 'x');
        Post(CharacterMessage, 27);

        Assert.Equal(['q', 27, -1], new[] { _keyboard.PollKey(), _keyboard.PollKey(), _keyboard.PollKey() });
    }

    // Windows keeps sending messages while a key is held.
    [Fact]
    public void HeldKey_IsOnlyReturnedOnce()
    {
        Post(CharacterMessage, 'p');
        Post(CharacterMessage, 'p', RepeatFlag);
        Post(CharacterMessage, 'p', RepeatFlag);
        Post(CharacterMessage, 'q');

        Assert.Equal(['p', 'q', -1], new[] { _keyboard.PollKey(), _keyboard.PollKey(), _keyboard.PollKey() });
    }

    private static void Post(uint message, int key, int flags = 0)
    {
        Assert.True(PostThreadMessage(GetCurrentThreadId(), message, key, flags));
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);
}
