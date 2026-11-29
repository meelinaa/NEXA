using System;
using System.Runtime.InteropServices;

namespace NEXA.Infrastructure.Adapters.Input;

/// <summary>
/// The native MSG structure. Most fields are only needed for the correct size.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct WindowMessage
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
