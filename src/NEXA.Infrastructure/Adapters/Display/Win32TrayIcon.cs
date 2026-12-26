using System;
using System.Runtime.InteropServices;
using NEXA.Application.Abstractions;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Display;

/// <summary>
/// Shows the state of NEXA as a colored icon next to the clock. A right click opens a menu to stop the gestures or to
/// end NEXA, and a double click stops the gestures or switches them on again.
/// <para>
/// <b>Thread:</b> The icon is created at the first <see cref="Show"/>. Its window receives messages on the same thread,
/// which already processes the messages of the NEXA window.
/// </para>
/// </summary>
public sealed partial class Win32TrayIcon : IStatusIndicator
{
    private const int CallbackMessage = 0x8000 + 77; // WM_APP + 77
    private const int IconSize = 16;
    private const int MenuStop = 1;
    private const int MenuExit = 2;

    private static readonly ILogger Logger = Log.ForContext<Win32TrayIcon>();

    private readonly WindowProcedure _procedure;
    private readonly IntPtr[] _icons = new IntPtr[3];
    private IntPtr _window;
    private uint _taskbarCreated;
    private NexaStatus? _shown;
    private StatusCommand? _pending;
    private bool _hasFailed;
    private bool _isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32TrayIcon"/> class. Nothing is shown yet.
    /// </summary>
    public Win32TrayIcon()
    {
        _procedure = HandleMessage; // Kept in a field, so that the garbage collector does not free it
    }

    private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    /// <inheritdoc />
    public void Show(NexaStatus status)
    {
        if (_shown == status || _hasFailed || _isDisposed)
        {
            return;
        }

        if (_window == IntPtr.Zero && !TryCreate())
        {
            return;
        }

        bool isNew = _shown == null;
        _shown = status;
        if (!Update(isNew ? AddIcon : ModifyIcon))
        {
            Logger.Warning("The icon next to the clock could not be shown");
        }
    }

    /// <inheritdoc />
    public StatusCommand? ReadCommand()
    {
        StatusCommand? command = _pending;
        _pending = null;
        return command;
    }

    /// <summary>
    /// Removes the icon.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_window != IntPtr.Zero)
        {
            Update(DeleteIcon);
            DestroyWindow(_window);
        }

        foreach (IntPtr icon in _icons)
        {
            if (icon != IntPtr.Zero)
            {
                DestroyIcon(icon);
            }
        }
    }

    /// <summary>
    /// Gets the text that appears when the pointer rests on the icon.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The text.</returns>
    internal static string GetTooltip(NexaStatus status) => status switch
    {
        NexaStatus.Active => "NEXA: gestures are active",
        NexaStatus.Asleep => "NEXA: asleep. Hold an open hand still to wake it.",
        NexaStatus.Stopped => "NEXA: all gestures are stopped",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    /// <summary>
    /// Gets the color of the icon as red, green and blue.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The color.</returns>
    internal static (byte Red, byte Green, byte Blue) GetColor(NexaStatus status) => status switch
    {
        NexaStatus.Active => (70, 200, 90),
        NexaStatus.Asleep => (140, 145, 150),
        NexaStatus.Stopped => (220, 50, 50),
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    /// <summary>
    /// Creates the pixels of a round icon with smooth edges, as blue, green, red and alpha.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The pixels, row by row from the top.</returns>
    internal static byte[] CreatePixels(NexaStatus status)
    {
        (byte red, byte green, byte blue) = GetColor(status);
        byte[] pixels = new byte[IconSize * IconSize * 4];
        double center = (IconSize - 1) / 2.0;
        double radius = IconSize / 2.0 - 1;

        for (int y = 0; y < IconSize; y++)
        {
            for (int x = 0; x < IconSize; x++)
            {
                double distance = Math.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                double alpha = Math.Clamp(radius - distance + 0.5, 0, 1);
                int i = (y * IconSize + x) * 4;

                // Windows expects colors that are already multiplied with the alpha value
                pixels[i] = (byte)(blue * alpha);
                pixels[i + 1] = (byte)(green * alpha);
                pixels[i + 2] = (byte)(red * alpha);
                pixels[i + 3] = (byte)(255 * alpha);
            }
        }

        return pixels;
    }

    private bool TryCreate()
    {
        IntPtr instance = GetModuleHandle(null);
        string className = "NEXA status " + Environment.ProcessId;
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

        _window = CreateWindowEx(0, className, "NEXA status", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        if (_window == IntPtr.Zero)
        {
            return Fail("create the window");
        }

        // Explorer sends this message after it has been restarted. The icon must then be added again.
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        return true;
    }

    private bool Fail(string step)
    {
        _hasFailed = true;
        Logger.Warning("The icon next to the clock is not shown, because Windows could not {Step} (error {Error})", step, Marshal.GetLastPInvokeError());
        return false;
    }

    private IntPtr GetIcon(NexaStatus status)
    {
        ref IntPtr icon = ref _icons[(int)status];
        if (icon == IntPtr.Zero)
        {
            byte[] pixels = CreatePixels(status);
            IntPtr color = CreateBitmap(IconSize, IconSize, 1, 32, pixels);
            IntPtr mask = CreateBitmap(IconSize, IconSize, 1, 1, new byte[IconSize * IconSize / 8]);
            IconInfo info = new() { IsIcon = 1, Mask = mask, Color = color };
            icon = CreateIconIndirect(in info);
            DeleteObject(color);
            DeleteObject(mask);
        }

        return icon;
    }

    private unsafe bool Update(int action)
    {
        NotifyIconData data = new()
        {
            Size = sizeof(NotifyIconData),
            Window = _window,
            Id = 1,
            Flags = action == DeleteIcon ? 0 : MessageFlag | IconFlag | TipFlag,
            CallbackMessage = CallbackMessage
        };

        if (action != DeleteIcon && _shown is { } status)
        {
            data.Icon = GetIcon(status);
            string tip = GetTooltip(status);
            tip.AsSpan(0, Math.Min(tip.Length, 127)).CopyTo(new Span<char>(data.Tip, 128));
        }

        return ShellNotifyIcon(action, in data);
    }

    private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == CallbackMessage)
        {
            int mouse = (int)(lParam.ToInt64() & 0xFFFF);
            if (mouse == LeftDoubleClick)
            {
                _pending = StatusCommand.ToggleStop;
            }
            else if (mouse == RightButtonUp)
            {
                ShowMenu();
            }

            return IntPtr.Zero;
        }

        if (message == _taskbarCreated && _taskbarCreated != 0 && _shown != null)
        {
            Update(AddIcon);
        }

        return DefWindowProc(window, message, wParam, lParam);
    }

    private void ShowMenu()
    {
        IntPtr menu = CreatePopupMenu();
        try
        {
            AppendMenu(menu, 0, MenuStop, _shown == NexaStatus.Stopped ? "Switch the gestures on again" : "Stop all gestures");
            AppendMenu(menu, MenuSeparator, 0, null);
            AppendMenu(menu, 0, MenuExit, "Exit NEXA");

            // Without this, the menu would not close when the user clicks somewhere else
            SetForegroundWindow(_window);
            GetCursorPos(out CursorPoint point);
            int chosen = TrackPopupMenu(menu, ReturnCommand | RightButton, point.X, point.Y, 0, _window, IntPtr.Zero);
            _pending = chosen switch
            {
                MenuStop => StatusCommand.ToggleStop,
                MenuExit => StatusCommand.Exit,
                _ => _pending
            };
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    // Shell_NotifyIcon
    private const int AddIcon = 0;
    private const int ModifyIcon = 1;
    private const int DeleteIcon = 2;
    private const int MessageFlag = 0x1;
    private const int IconFlag = 0x2;
    private const int TipFlag = 0x4;

    // Mouse messages and menus
    private const int LeftDoubleClick = 0x0203;
    private const int RightButtonUp = 0x0205;
    private const uint MenuSeparator = 0x800;
    private const uint ReturnCommand = 0x100;
    private const uint RightButton = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public int Id;
        public int Flags;
        public int CallbackMessage;
        public IntPtr Icon;
        public fixed char Tip[128];
        public int State;
        public int StateMask;
        public fixed char Info[256];
        public int Version;
        public fixed char InfoTitle[64];
        public int InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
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
    private struct IconInfo
    {
        public int IsIcon;
        public int HotspotX;
        public int HotspotY;
        public IntPtr Mask;
        public IntPtr Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellNotifyIcon(int action, in NotifyIconData data);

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

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr GetModuleHandle(string? name);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr gdiObject);

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreateIconIndirect(in IconInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr icon);

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(IntPtr menu, uint flags, nint id, string? text);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(IntPtr menu);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr window, IntPtr rectangle);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out CursorPoint point);
}
