using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using NEXA.Domain.Abstractions;
using NEXA.Infrastructure.Adapters.Output;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output;

/// <summary>
/// Unit tests for <see cref="Win32WindowAdapter"/>. They use a window that only receives messages. It never appears on
/// the screen, but it can hang like the window of any other program.
/// </summary>
public sealed class Win32WindowAdapterTests
{
    private static readonly Rectangle StartBounds = new(100, 100, 600, 400);

    private readonly Win32WindowAdapter _adapter = new();

    [Fact]
    public void SetWindowArea_DoesNotWaitForTheProgram()
    {
        WindowState window = ChangeHangingWindow(handle => _adapter.SetWindowArea(handle, new Rectangle(10, 20, 300, 200)));

        Assert.Equal(new Rectangle(10, 20, 300, 200), window.Bounds);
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

    // The window hangs, so the order of both changes matters.
    [Fact]
    public void AMaximizedWindow_CanBeRestoredAndMoved()
    {
        WindowState window = ChangeHangingWindow(
            handle =>
            {
                _adapter.RestoreWindow(handle);
                _adapter.SetWindowArea(handle, new Rectangle(10, 20, 300, 200));
            },
            isMaximized: true);

        Assert.Equal(new WindowState(new Rectangle(10, 20, 300, 200), IsMaximized: false, IsMinimized: false), window);
    }

    // This is how a maximized window is moved to another monitor.
    [Fact]
    public void AMaximizedWindow_CanBeRestoredMovedAndMaximizedAgain()
    {
        WindowInfo? info = null;
        WindowState window = ChangeHangingWindow(
            handle =>
            {
                _adapter.RestoreWindow(handle);
                _adapter.SetWindowArea(handle, new Rectangle(10, 20, 300, 200));
                _adapter.MaximizeWindow(handle);
            },
            isMaximized: true,
            afterwards: handle => info = Win32WindowAdapter.GetWindowInfo(handle));

        Assert.True(window.IsMaximized);
        Assert.Equal(new Rectangle(10, 20, 300, 200), info?.RestoredArea);
    }

    // This window belongs to the same process, so Windows would wait for it to get the title. It does not wait for
    // windows of other programs. This was checked once with a second process.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetWindowInfo_ReturnsTheTitleTheAreaAndTheState(bool isMaximized)
    {
        WindowInfo? info = null;

        WindowState window = ChangeHangingWindow(_ => { }, isMaximized, handle => info = Win32WindowAdapter.GetWindowInfo(handle));

        Assert.Equal(new WindowInfo("NEXA test", window.Bounds, StartBounds, isMaximized), info);
    }

    // After a minimized window is moved, Windows still restores it at its old position. NEXA does not move it at all.
    [Fact]
    public void AMinimizedWindow_KeepsItsNormalPosition()
    {
        Rectangle moved = new(1000, 500, 300, 200);
        WindowInfo? info = null;

        WindowState window = ChangeHangingWindow(
            handle =>
            {
                _adapter.MinimizeWindow(handle);
                _adapter.SetWindowArea(handle, moved);
            },
            afterwards: handle => info = Win32WindowAdapter.GetWindowInfo(handle));

        Assert.Equal(moved.Location, window.Bounds.Location);
        Assert.Equal(new WindowInfo("NEXA test", window.Bounds, StartBounds, IsMaximized: false, IsMinimized: true), info);
    }

    [Fact]
    public void AClosedWindow_HasNoInfo()
    {
        Assert.Null(Win32WindowAdapter.GetWindowInfo(IntPtr.Zero));
        Assert.Null(Win32WindowAdapter.GetWindowInfo(0x7FFFFFF1));
    }

    /// <summary>
    /// Creates a window that hangs until the function returns. Then the window makes all changes.
    /// </summary>
    /// <param name="change">The function to test. It receives the window handle.</param>
    /// <param name="isMaximized">Whether the window is maximized at the start.</param>
    /// <param name="afterwards">Optional function that is called when the window has made all changes.</param>
    /// <returns>The window after the changes.</returns>
    private static WindowState ChangeHangingWindow(
        Action<IntPtr> change, bool isMaximized = false, Action<IntPtr>? afterwards = null)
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
            if (isMaximized)
            {
                ShowWindow(handle, ShowMaximized);
            }

            isCreated.Set();

            // If the function waits for this window, only the time limit ends the wait
            hasWaited = !hasReturned.Wait(TimeSpan.FromSeconds(5));

            while (PeekMessage(out Message message, IntPtr.Zero, 0, 0, RemoveMessage))
            {
                DispatchMessage(in message);
            }

            afterwards?.Invoke(handle);
            GetWindowRect(handle, out Edges edges);
            state = new WindowState(
                Rectangle.FromLTRB(edges.Left, edges.Top, edges.Right, edges.Bottom), IsZoomed(handle), IsIconic(handle));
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

    private sealed record WindowState(Rectangle Bounds, bool IsMaximized, bool IsMinimized);

    private const uint OverlappedWindow = 0x00CF0000; // WS_OVERLAPPEDWINDOW
    private const uint RemoveMessage = 1;             // PM_REMOVE
    private const int ShowMaximized = 3;              // SW_SHOWMAXIMIZED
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
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
}
