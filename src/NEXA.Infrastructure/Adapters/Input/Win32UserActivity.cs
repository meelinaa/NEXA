using System;
using System.Runtime.InteropServices;
using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Adapters.Input;

/// <summary>
/// Reads the time of the last input from Windows (<c>GetLastInputInfo</c>). It only reads and changes nothing.
/// </summary>
public sealed partial class Win32UserActivity : IUserActivity
{
    /// <inheritdoc />
    public TimeSpan IdleTime
    {
        get
        {
            LastInputInfo info = new() { Size = (uint)Marshal.SizeOf<LastInputInfo>() };

            // Without an answer, the user counts as active, so that the PC is never locked by mistake
            return GetLastInputInfo(ref info) ? GetIdleTime((uint)Environment.TickCount, info.Time) : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Returns the time between the last input and now. Both are milliseconds since the start of Windows, which start
    /// at 0 again after 49.7 days.
    /// </summary>
    /// <param name="now">The milliseconds now.</param>
    /// <param name="lastInput">The milliseconds at the last input.</param>
    /// <returns>The time without input.</returns>
    internal static TimeSpan GetIdleTime(uint now, uint lastInput)
    {
        return TimeSpan.FromMilliseconds(unchecked(now - lastInput));
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInputInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }
}
