using System;
using System.Runtime.InteropServices;
using System.Threading;
using NEXA.Infrastructure.Adapters.Input;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Input;

/// <summary>
/// Unit tests for <see cref="Win32GlobalHotkey"/>. They use a key that keyboards no longer have, so they do not
/// affect any other program. The key press is simulated with the same message that Windows sends.
/// </summary>
public class Win32GlobalHotkeyTests
{
    private const uint AllModifiers = 0x0007; // Alt, Ctrl and Shift
    private const uint HotkeyMessage = 0x0312; // WM_HOTKEY
    private const uint OtherMessage = 0x8000;  // WM_APP

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void PressingTheKeys_CallsTheAction(int times)
    {
        using CountdownEvent calls = new(times);
        Win32GlobalHotkey hotkey = Create(0x87); // F24

        using (IDisposable? registration = hotkey.TryRegister(() => calls.Signal()))
        {
            uint threadId = Assert.IsType<Win32GlobalHotkey.Registration>(registration).ThreadId;
            Assert.True(PostThreadMessage(threadId, OtherMessage, 1, 0));
            for (int i = 0; i < times; i++)
            {
                Assert.True(PostThreadMessage(threadId, HotkeyMessage, 1, 0));
            }

            Assert.True(calls.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        }

        Assert.Equal(0, calls.CurrentCount);
    }

    // Windows reports that the keys are already in use, just like when another program uses them.
    [Fact]
    public void KeysInUse_CannotBeRegistered_UntilTheyAreReleased()
    {
        Win32GlobalHotkey hotkey = Create(0x86); // F23

        IDisposable? first = hotkey.TryRegister(() => { });
        Assert.NotNull(first);
        Assert.Null(hotkey.TryRegister(() => { }));

        first.Dispose();
        first.Dispose(); // Must not have any effect

        using IDisposable? second = hotkey.TryRegister(() => { });
        Assert.NotNull(second);
    }

    private static Win32GlobalHotkey Create(uint key)
    {
        return new Win32GlobalHotkey("test", AllModifiers, key);
    }

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);
}
