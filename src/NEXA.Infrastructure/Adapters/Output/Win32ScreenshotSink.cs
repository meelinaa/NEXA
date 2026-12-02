using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NEXA.Domain.Abstractions;
using OpenCvSharp;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Output;

/// <summary>
/// Concrete Windows OS implementation of <see cref="IScreenshotSink"/> utilizing native Win32 GDI BitBlt, OpenCvSharp image encoders, and Windows toast notifications.
/// <para>
/// <b>What it is:</b> Screen grabber for Windows desktops.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description>Captures the primary screen at its real resolution using GDI BitBlt, regardless of the Windows display scaling.</description></item>
/// <item><description>Saves a lossless PNG file with a timestamp in the target output directory.</description></item>
/// <item><description>Puts a copy of the bitmap onto the Windows system clipboard (<c>CF_BITMAP</c>).</description></item>
/// <item><description>Dispatches an asynchronous Windows desktop toast notification to alert the user.</description></item>
/// </list>
/// </para>
/// </summary>
public class Win32ScreenshotSink : IScreenshotSink
{
    private static readonly ILogger Logger = Log.ForContext<Win32ScreenshotSink>();

    /// <inheritdoc/>
    public ScreenshotResult CapturePrimaryScreen(string outputDirectory)
    {
        // With display scaling, Windows reports a smaller screen to programs that are not DPI aware. The screenshot
        // would then only contain the top left part of the screen. Only this thread becomes DPI aware, and only for
        // the screenshot, so the mouse and window coordinates do not change.
        IntPtr previousContext = Native.SetThreadDpiAwarenessContext(Native.PerMonitorAwareV2);
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        try
        {
            if (screen == IntPtr.Zero)
            {
                Logger.Error("The screen could not be accessed for a screenshot.");
                return ScreenshotResult.Failed;
            }

            ScreenshotResult result = Capture(
                screen,
                Native.GetSystemMetrics(Native.ScreenWidthMetric),
                Native.GetSystemMetrics(Native.ScreenHeightMetric),
                outputDirectory,
                copyToClipboard: true);

            if (result.IsSaved)
            {
                string clipboardText = result.CopiedToClipboard ? "\nAlso copied to the clipboard" : string.Empty;
                ShowWindowsToastNotification(
                    "N.E.X.A. Screenshot",
                    $"Screenshot saved:\n{Path.GetFileName(result.FilePath)}{clipboardText}");
            }

            return result;
        }
        finally
        {
            if (screen != IntPtr.Zero)
            {
                _ = Native.ReleaseDC(IntPtr.Zero, screen);
            }

            if (previousContext != IntPtr.Zero)
            {
                Native.SetThreadDpiAwarenessContext(previousContext);
            }
        }
    }

    /// <summary>
    /// Copies an area from a device context into a file and, optionally, to the clipboard. All native objects
    /// are released in every case.
    /// </summary>
    internal static ScreenshotResult Capture(IntPtr source, int width, int height, string outputDirectory, bool copyToClipboard)
    {
        IntPtr memory = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            memory = Native.CreateCompatibleDC(source);
            bitmap = Native.CreateCompatibleBitmap(source, width, height);
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero)
            {
                Logger.Error("No memory could be reserved for a screenshot with {Width}x{Height} pixels.", width, height);
                return ScreenshotResult.Failed;
            }

            IntPtr previous = Native.SelectObject(memory, bitmap);
            bool copied = Native.BitBlt(memory, 0, 0, width, height, source, 0, 0, Native.SourceCopy | Native.CaptureLayeredWindows);
            Native.SelectObject(memory, previous); // The bitmap must not be selected when its pixels are read

            if (!copied)
            {
                Logger.Error("The screen content could not be copied.");
                return ScreenshotResult.Failed;
            }

            string? filePath = SaveAsPng(memory, bitmap, width, height, outputDirectory);
            return new ScreenshotResult(filePath, copyToClipboard && TryCopyToClipboard(bitmap));
        }
        finally
        {
            if (bitmap != IntPtr.Zero)
            {
                Native.DeleteObject(bitmap);
            }

            if (memory != IntPtr.Zero)
            {
                Native.DeleteDC(memory);
            }
        }
    }

    private static string? SaveAsPng(IntPtr memory, IntPtr bitmap, int width, int height, string outputDirectory)
    {
        try
        {
            using Mat bgra = new(height, width, MatType.CV_8UC4);
            Native.BitmapInfo info = Native.BitmapInfo.CreateTopDown32Bit(width, height);

            if (Native.GetDIBits(memory, bitmap, 0, (uint)height, bgra.Data, ref info, 0) != height)
            {
                Logger.Error("The pixels of the screenshot could not be read.");
                return null;
            }

            using Mat bgr = new();
            Cv2.CvtColor(bgra, bgr, ColorConversionCodes.BGRA2BGR);

            Directory.CreateDirectory(outputDirectory);
            string filePath = Path.Combine(outputDirectory, $"NEXA_Screenshot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");

            // ImWrite reports most problems only through its return value.
            if (!Cv2.ImWrite(filePath, bgr))
            {
                Logger.Error("The screenshot could not be saved as '{FilePath}'.", filePath);
                return null;
            }

            return filePath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenCVException)
        {
            Logger.Error(ex, "The screenshot could not be saved in '{OutputDirectory}'.", outputDirectory);
            return null;
        }
    }

    private static bool TryCopyToClipboard(IntPtr bitmap)
    {
        // Windows takes ownership of a bitmap in the clipboard, so it gets its own copy.
        IntPtr copy = Native.CopyImage(bitmap, Native.ImageBitmap, 0, 0, 0);
        if (copy == IntPtr.Zero)
        {
            Logger.Warning("The screenshot could not be copied for the clipboard.");
            return false;
        }

        bool ownedByWindows = false;
        if (Native.OpenClipboard(IntPtr.Zero))
        {
            Native.EmptyClipboard();
            ownedByWindows = Native.SetClipboardData(Native.ClipboardBitmap, copy) != IntPtr.Zero;
            Native.CloseClipboard();
        }

        if (!ownedByWindows)
        {
            Native.DeleteObject(copy);
            Logger.Warning("The clipboard is not available. The screenshot was not copied.");
        }

        return ownedByWindows;
    }

    /// <summary>
    /// Displays a native Windows Action Center toast notification asynchronously without blocking the camera frame pipeline.
    /// </summary>
    private static void ShowWindowsToastNotification(string title, string message)
    {
        Task.Run(() =>
        {
            try
            {
                string escapedTitle = title.Replace("\"", "`\"");
                string escapedMessage = message.Replace("\"", "`\"");
                string script = $"[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null; " +
                                $"$template = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent([Windows.UI.Notifications.ToastTemplateType]::ToastText02); " +
                                $"$textNodes = $template.GetElementsByTagName('text'); " +
                                $"$textNodes.Item(0).AppendChild($template.CreateTextNode('{escapedTitle}')) | Out-Null; " +
                                $"$textNodes.Item(1).AppendChild($template.CreateTextNode('{escapedMessage}')) | Out-Null; " +
                                $"$toast = [Windows.UI.Notifications.ToastNotification]::new($template); " +
                                $"[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('NEXA Hand Control').Show($toast);";

                ProcessStartInfo psi = new()
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -WindowStyle Hidden -Command \"{script}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using Process? process = Process.Start(psi);
            }
            catch (Exception ex)
            {
                // Non-critical: toast notifications are cosmetic only
                Logger.Debug(ex, "Windows toast notification dispatch failed. This is non-critical.");
            }
        });
    }

    private static class Native
    {
        public const int SourceCopy = 0x00CC0020;

        // Without it, windows with their own transparency are missing, for example the lines drawn in the air
        public const int CaptureLayeredWindows = 0x40000000;
        public const uint ClipboardBitmap = 2;
        public const uint ImageBitmap = 0;
        public const int ScreenWidthMetric = 0;
        public const int ScreenHeightMetric = 1;

        public static readonly IntPtr PerMonitorAwareV2 = new(-4);

        [DllImport("user32.dll")]
        public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BitBlt(IntPtr target, int targetX, int targetY, int width, int height, IntPtr source, int sourceX, int sourceY, int operation);

        [DllImport("gdi32.dll")]
        public static extern int GetDIBits(IntPtr hdc, IntPtr bitmap, uint startScan, uint scanLines, IntPtr bits, ref BitmapInfo info, uint usage);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteObject(IntPtr gdiObject);

        [DllImport("user32.dll")]
        public static extern IntPtr CopyImage(IntPtr image, uint type, int width, int height, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenClipboard(IntPtr newOwner);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        public static extern IntPtr SetClipboardData(uint format, IntPtr data);

        /// <summary>
        /// Describes the pixel format for <see cref="GetDIBits"/> (BITMAPINFO without a color table).
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct BitmapInfo
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ColorsUsed;
            public uint ColorsImportant;

            public static BitmapInfo CreateTopDown32Bit(int width, int height)
            {
                return new BitmapInfo
                {
                    Size = (uint)Marshal.SizeOf<BitmapInfo>(),
                    Width = width,
                    Height = -height, // A negative height means that the first row is the top row
                    Planes = 1,
                    BitCount = 32
                };
            }
        }
    }
}
