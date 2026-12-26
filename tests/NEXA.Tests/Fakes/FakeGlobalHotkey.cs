using System;
using NEXA.Application.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces the shortcut that works in all programs. Nothing is registered in Windows.
/// </summary>
public sealed class FakeGlobalHotkey : IGlobalHotkey
{
    private Action? _pressed;

    /// <summary>Gets or sets a value indicating whether the shortcut can be registered.</summary>
    public bool IsAvailable { get; set; } = true;

    /// <summary>Gets a value indicating whether the shortcut is registered.</summary>
    public bool IsRegistered => _pressed != null;

    /// <inheritdoc/>
    public string Keys => "Ctrl+Alt+P";

    /// <summary>
    /// Presses the keys.
    /// </summary>
    public void Press()
    {
        _pressed?.Invoke();
    }

    /// <inheritdoc/>
    public IDisposable? TryRegister(Action pressed)
    {
        if (!IsAvailable)
        {
            return null;
        }

        _pressed = pressed;
        return new Registration(this);
    }

    private sealed class Registration(FakeGlobalHotkey hotkey) : IDisposable
    {
        public void Dispose()
        {
            hotkey._pressed = null;
        }
    }
}
