using System;
using System.Runtime.InteropServices;
using NEXA.Application.Abstractions;
using OpenCvSharp;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Display;

/// <summary>
/// A transparent window above all others that shows the feedback of the gestures directly on the desktop.
/// <para>
/// <b>Clicks go through:</b> The window is transparent for the mouse and never becomes active, so every click reaches
/// the program below. It is only as large as the shapes it shows, and it is hidden without shapes.
/// </para>
/// </summary>
public sealed partial class Win32DesktopOverlay : IDesktopOverlay, IDisposable
{
    /// <summary>The window lies above all others.</summary>
    internal const int TopMost = 0x00000008;

    /// <summary>The mouse goes through the window.</summary>
    internal const int Transparent = 0x00000020;

    /// <summary>The window does not appear in the taskbar or with Alt+Tab.</summary>
    internal const int ToolWindow = 0x00000080;

    /// <summary>The window is drawn with its own transparency.</summary>
    internal const int Layered = 0x00080000;

    /// <summary>The window never becomes the active window.</summary>
    internal const int NoActivate = 0x08000000;

    private const int Popup = unchecked((int)0x80000000);
    private const int HideWindow = 0;
    private const int ShowWithoutActivating = 4;
    private const int AlphaFormatWithAlpha = 0x01;
    private const int UpdateWithAlpha = 0x00000002;

    private static readonly ILogger Logger = Log.ForContext<Win32DesktopOverlay>();

    private readonly WindowProcedure _procedure;
    private IntPtr _window;
    private bool _isVisible;
    private bool _hasFailed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32DesktopOverlay"/> class. The window is only created when it
    /// shows something for the first time.
    /// </summary>
    public Win32DesktopOverlay()
    {
        _procedure = DefWindowProc; // Kept in a field, so that the garbage collector does not free it
    }

    private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Gets a value indicating whether the window exists.
    /// </summary>
    internal bool HasWindow => _window != IntPtr.Zero;

    /// <summary>
    /// Gets the extended window styles. Together they make sure that clicks always reach the program below.
    /// </summary>
    internal static int ExtendedStyle => Layered | Transparent | TopMost | ToolWindow | NoActivate;

    /// <inheritdoc />
    public void Show(Mat? image, int left, int top)
    {
        if (_hasFailed)
        {
            return;
        }

        if (image == null || image.Empty())
        {
            if (_isVisible)
            {
                ShowWindow(_window, HideWindow);
                _isVisible = false;
            }

            return;
        }

        if (_window == IntPtr.Zero && !TryCreate())
        {
            return;
        }

        if (!Update(image, left, top))
        {
            _hasFailed = true;
            Logger.Warning("The feedback on the desktop could not be drawn. It stays hidden. Error: {Error}", Marshal.GetLastPInvokeError());
            return;
        }

        if (!_isVisible)
        {
            ShowWindow(_window, ShowWithoutActivating);
            _isVisible = true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_window != IntPtr.Zero)
        {
            DestroyWindow(_window);
            _window = IntPtr.Zero;
        }
    }

    private bool TryCreate()
    {
        IntPtr instance = GetModuleHandle(null);
        string className = "NEXA desktop feedback " + Environment.ProcessId;
        WindowClass windowClass = new()
        {
            Size = Marshal.SizeOf<WindowClass>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
            Instance = instance,
            ClassName = className
        };

        if (RegisterClassEx(in windowClass) == 0)
        {
            return Fail("register the window class");
        }

        _window = CreateWindowEx(ExtendedStyle, className, "NEXA feedback", Popup, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        return _window != IntPtr.Zero || Fail("create the window");
    }

    private bool Fail(string step)
    {
        _hasFailed = true;
        Logger.Warning("The feedback on the desktop is not available, because Windows could not {Step} (error {Error}).",
            step, Marshal.GetLastPInvokeError());
        return false;
    }

    private bool Update(Mat image, int left, int top)
    {
        // The pixels are copied in one piece, so the image must not have gaps between its rows
        Mat pixels = image.IsContinuous() ? image : image.Clone();
        BitmapInfo info = new()
        {
            Size = Marshal.SizeOf<BitmapHeader>(),
            Width = pixels.Width,
            Height = -pixels.Height, // From top to bottom, like the image
            Planes = 1,
            BitCount = 32
        };

        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateDIBSection(memory, in info, 0, out IntPtr bits, IntPtr.Zero, 0);
        IntPtr previous = bitmap == IntPtr.Zero ? IntPtr.Zero : SelectObject(memory, bitmap);
        try
        {
            if (bitmap == IntPtr.Zero)
            {
                return false;
            }

            int length = pixels.Width * pixels.Height * 4;
            unsafe
            {
                Buffer.MemoryCopy((void*)pixels.Data, (void*)bits, length, length);
            }

            WindowPoint position = new(left, top);
            WindowSize size = new(pixels.Width, pixels.Height);
            WindowPoint source = new(0, 0);
            BlendFunction blend = new() { SourceConstantAlpha = 255, AlphaFormat = AlphaFormatWithAlpha };
            return UpdateLayeredWindow(_window, screen, in position, in size, memory, in source, 0, in blend, UpdateWithAlpha);
        }
        finally
        {
            if (previous != IntPtr.Zero)
            {
                SelectObject(memory, previous);
            }

            if (bitmap != IntPtr.Zero)
            {
                DeleteObject(bitmap);
            }

            DeleteDC(memory);
            _ = ReleaseDC(IntPtr.Zero, screen);
            if (pixels != image)
            {
                pixels.Dispose();
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public int Size;
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        [MarshalAs(UnmanagedType.LPWStr)] public string? MenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
        public int Colors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct WindowPoint(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct WindowSize(int Width, int Height);

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(in WindowClass windowClass);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateWindowEx(
        int extendedStyle, string className, string title, int style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(IntPtr window);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr window, int command);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateLayeredWindow(
        IntPtr window, IntPtr screen, in WindowPoint position, in WindowSize size, IntPtr source, in WindowPoint sourcePosition,
        int colorKey, in BlendFunction blend, int flags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr GetModuleHandle(string? name);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetDC(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(IntPtr window, IntPtr context);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateCompatibleDC(IntPtr context);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr context);

    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial IntPtr CreateDIBSection(IntPtr context, in BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr SelectObject(IntPtr context, IntPtr gdiObject);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr gdiObject);
}
