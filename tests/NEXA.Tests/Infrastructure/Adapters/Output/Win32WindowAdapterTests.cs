using System;
using System.Runtime.InteropServices;
using System.Threading;
using NEXA.Infrastructure.Adapters.Output;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output;

/// <summary>
/// Unit tests for <see cref="Win32WindowAdapter"/>. They use a window that only receives messages. It never appears on
/// the screen, but it can hang like the window of any other program.
/// </summary>
public sealed class Win32WindowAdapterTests
{
    private static readonly Rect StartBounds = new(100, 100, 600, 400);

    private readonly Win32WindowAdapter _adapter = new();

    [Fact]
    public void SetWindowRect_DoesNotWaitForTheProgram()
    {
        WindowState window = ChangeHangingWindow(handle => _adapter.SetWindowRect(handle, 10, 20, 300, 200));

        Assert.Equal(new Rect(10, 20, 300, 200), window.Bounds);
    }

    [Fact]
    public void MoveWindow_DoesNotWaitForTheProgram_AndKeepsTheSize()
    {
        WindowState window = ChangeHangingWindow(handle => _adapter.MoveWindow(handle, 10, 20));

        Assert.Equal(new Rect(10, 20, StartBounds.Width, StartBounds.Height), window.Bounds);
    }

    [Fact]
    public void ResizeWindow_DoesNotWaitForTheProgram_AndKeepsThePosition()
    {
        WindowState window = ChangeHangingWindow(handle => _adapter.ResizeWindow(handle, 300, 200));

        Assert.Equal(new Rect(StartBounds.X, StartBounds.Y, 300, 200), window.Bounds);
    }

    [Fact]
    public void BringWindowToForeground_DoesNotWaitForTheProgram_AndKeepsTheBounds()
    {
        WindowState window = ChangeHangingWindow(_adapter.BringWindowToForeground);

        Assert.Equal(StartBounds, window.Bounds);
    }

    [Fact]
    public void MaximizeWindow_DoesNotWaitForTheProgram()
    {
        WindowState window = ChangeHangingWindow(_adapter.MaximizeWindow);

        Assert.True(window.IsMaximized);
    }

    [Fact]
    public void MinimizeWindow_DoesNotWaitForTheProgram()
    {
        WindowState window = ChangeHangingWindow(_adapter.MinimizeWindow);

        Assert.True(window.IsMinimized);
    }

    [Fact]
    public void RestoreWindow_DoesNotWaitForTheProgram()
    {
        WindowState window = ChangeHangingWindow(handle =>
        {
            _adapter.MaximizeWindow(handle);
            _adapter.RestoreWindow(handle);
        });

        Assert.Equal(new WindowState(StartBounds, IsMaximized: false, IsMinimized: false), window);
    }

    /// <summary>
    /// Creates a window that hangs until the function returns. Then the window makes all changes.
    /// </summary>
    /// <param name="change">The function to test. It receives the window handle.</param>
    /// <returns>The window after the changes.</returns>
    private static WindowState ChangeHangingWindow(Action<IntPtr> change)
    {
        using ManualResetEventSlim isCreated = new();
        using ManualResetEventSlim hasReturned = new();
        IntPtr handle = IntPtr.Zero;
        bool hasWaited = false;
        WindowState? state = null;

        Thread thread = new(() =>
        {
            handle = CreateWindowEx(0, "STATIC", "NEXA test", OverlappedWindow,
                StartBounds.X, StartBounds.Y, StartBounds.Width, StartBounds.Height,
                MessageOnly, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            isCreated.Set();

            // If the function waits for this window, only the time limit ends the wait
            hasWaited = !hasReturned.Wait(TimeSpan.FromSeconds(5));

            while (PeekMessage(out Message message, IntPtr.Zero, 0, 0, RemoveMessage))
            {
                DispatchMessage(in message);
            }

            GetWindowRect(handle, out Edges edges);
            state = new WindowState(
                Rect.FromLTRB(edges.Left, edges.Top, edges.Right, edges.Bottom), IsZoomed(handle), IsIconic(handle));
            DestroyWindow(handle);
        });

        thread.Start();
        isCreated.Wait();
        change(handle);
        hasReturned.Set();
        thread.Join();

        Assert.NotEqual(IntPtr.Zero, handle);
        Assert.False(hasWaited, "The function waited for the program.");
        return state!;
    }

    private sealed record WindowState(Rect Bounds, bool IsMaximized, bool IsMinimized);

    private const uint OverlappedWindow = 0x00CF0000; // WS_OVERLAPPEDWINDOW
    private const uint RemoveMessage = 1;             // PM_REMOVE
    private static readonly IntPtr MessageOnly = -3;  // HWND_MESSAGE

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int CursorX;
        public int CursorY;
        public uint Reserved;
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    private static extern bool PeekMessage(out Message message, IntPtr window, uint firstId, uint lastId, uint options);

    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static extern IntPtr DispatchMessage(in Message message);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
}
