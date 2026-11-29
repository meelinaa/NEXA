using System;
using System.Runtime.InteropServices;
using System.Threading;
using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Adapters.Input;

/// <summary>
/// Registers a keyboard shortcut for all programs with the Windows function RegisterHotKey.
/// <para>
/// Windows sends key presses to the thread that registered the shortcut. A separate thread waits for them,
/// so the shortcut also works while the main loop is busy.
/// </para>
/// </summary>
public sealed partial class Win32GlobalHotkey : IGlobalHotkey
{
    private const uint Alt = 0x0001;
    private const uint Control = 0x0002;
    private const uint KeyP = 0x50;

    private readonly uint _modifiers;
    private readonly uint _key;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32GlobalHotkey"/> class for Ctrl+Alt+P.
    /// </summary>
    public Win32GlobalHotkey()
        : this("Ctrl+Alt+P", Control | Alt, KeyP)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32GlobalHotkey"/> class.
    /// </summary>
    /// <param name="keys">The keys as they are shown to the user.</param>
    /// <param name="modifiers">The Windows code of Ctrl, Alt and Shift.</param>
    /// <param name="key">The Windows code of the other key.</param>
    internal Win32GlobalHotkey(string keys, uint modifiers, uint key)
    {
        Keys = keys;
        _modifiers = modifiers;
        _key = key;
    }

    /// <inheritdoc/>
    public string Keys { get; }

    /// <inheritdoc/>
    public IDisposable? TryRegister(Action pressed)
    {
        Registration registration = new(_modifiers, _key, pressed);
        return registration.Start() ? registration : null;
    }

    /// <summary>
    /// A registered shortcut together with its thread.
    /// </summary>
    internal sealed partial class Registration : IDisposable
    {
        private const int HotkeyId = 1;
        private const uint NoRepeat = 0x4000;      // MOD_NOREPEAT: holding the keys only counts once
        private const uint QuitMessage = 0x0012;   // WM_QUIT
        private const uint HotkeyMessage = 0x0312; // WM_HOTKEY

        private readonly uint _modifiers;
        private readonly uint _key;
        private readonly Action _pressed;
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _isReady = new();
        private bool _isRegistered;
        private bool _isDisposed;

        public Registration(uint modifiers, uint key, Action pressed)
        {
            _modifiers = modifiers;
            _key = key;
            _pressed = pressed;
            _thread = new Thread(Run) { Name = "NEXA hotkey", IsBackground = true };
        }

        /// <summary>Gets the Windows ID of the thread.</summary>
        public uint ThreadId { get; private set; }

        /// <summary>
        /// Starts the thread.
        /// </summary>
        /// <returns><c>true</c> if the shortcut was registered.</returns>
        public bool Start()
        {
            _thread.Start();
            _isReady.Wait();
            return _isRegistered;
        }

        public void Dispose()
        {
            // Windows can give the ID of an ended thread to another program, which must not receive the message
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            PostThreadMessage(ThreadId, QuitMessage, IntPtr.Zero, IntPtr.Zero);
            _thread.Join();
            _isReady.Dispose();
        }

        private void Run()
        {
            ThreadId = GetCurrentThreadId();
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // Creates the message queue, so that Dispose can send a message
            _isRegistered = RegisterHotKey(IntPtr.Zero, HotkeyId, _modifiers | NoRepeat, _key);
            _isReady.Set();

            if (!_isRegistered)
            {
                return;
            }

            while (GetMessage(out WindowMessage message, IntPtr.Zero, 0, 0) > 0)
            {
                if (message.Id == HotkeyMessage)
                {
                    _pressed();
                }
            }

            UnregisterHotKey(IntPtr.Zero, HotkeyId);
        }

        [LibraryImport("kernel32.dll")]
        private static partial uint GetCurrentThreadId();

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool UnregisterHotKey(IntPtr window, int id);

        [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
        private static partial int GetMessage(out WindowMessage message, IntPtr window, uint firstId, uint lastId);

        [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool PeekMessage(out WindowMessage message, IntPtr window, uint firstId, uint lastId, uint options);

        [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool PostThreadMessage(uint threadId, uint id, IntPtr wParam, IntPtr lParam);
    }
}
