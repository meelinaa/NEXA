using System;
using NEXA.Domain.Abstractions;

namespace NEXA.Domain.Gestures.Arbitration;

/// <summary>
/// Thread-safe default implementation of <see cref="IGestureArbitrator"/> managing exclusive gesture ownership.
/// </summary>
public class GestureArbitrator : IGestureArbitrator
{
    private readonly object _lock = new();
    private string? _activeGesture;
    private GesturePriority _activePriority;

    /// <inheritdoc/>
    public string? ActiveGesture
    {
        get
        {
            lock (_lock)
            {
                return _activeGesture;
            }
        }
    }

    /// <inheritdoc/>
    public bool CanExecute(string gestureName, GesturePriority priority = GesturePriority.OneHand)
    {
        lock (_lock)
        {
            return IsAllowed(gestureName, priority);
        }
    }

    /// <inheritdoc/>
    public bool TryAcquire(string gestureName, GesturePriority priority = GesturePriority.OneHand)
    {
        lock (_lock)
        {
            if (!IsAllowed(gestureName, priority))
            {
                return false;
            }

            _activeGesture = gestureName;
            _activePriority = priority;
            return true;
        }
    }

    /// <inheritdoc/>
    public void Release(string gestureName)
    {
        lock (_lock)
        {
            if (IsActive(gestureName))
            {
                _activeGesture = null;
            }
        }
    }

    /// <inheritdoc/>
    public void Reset()
    {
        lock (_lock)
        {
            _activeGesture = null;
        }
    }

    private bool IsAllowed(string gestureName, GesturePriority priority)
    {
        if (string.IsNullOrEmpty(gestureName))
        {
            return false;
        }

        return _activeGesture == null || IsActive(gestureName) || priority > _activePriority;
    }

    private bool IsActive(string gestureName)
    {
        return _activeGesture != null && string.Equals(_activeGesture, gestureName, StringComparison.OrdinalIgnoreCase);
    }
}
