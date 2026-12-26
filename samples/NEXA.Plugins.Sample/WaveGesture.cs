using System;
using System.Collections.Generic;
using NEXA.Plugins;

namespace NEXA.Plugins.Sample;

/// <summary>
/// An example plugin: an open hand that waves (three changes of direction within 1.5 seconds) shows a greeting.
/// </summary>
public sealed class WaveGesture : IGesturePlugin
{
    private const float MinMovement = 40f; // Pixels between two changes of direction
    private static readonly TimeSpan WaveTime = TimeSpan.FromSeconds(1.5);

    private readonly Queue<TimeSpan> _turns = new();
    private float? _lastX;
    private float _extreme;
    private int _direction;

    /// <inheritdoc />
    public string Name => "Wave";

    /// <inheritdoc />
    public void OnFrame(PluginFrame frame, IPluginActions actions)
    {
        PluginHand? hand = null;
        foreach (PluginHand candidate in frame.Hands)
        {
            if (candidate.IsPrimary && candidate.Pose is "OpenPalm" or "HandUp")
            {
                hand = candidate;
            }
        }

        if (hand == null)
        {
            Reset();
            return;
        }

        float x = hand.Points[9].X;
        if (_lastX is not { } last)
        {
            _lastX = x;
            _extreme = x;
            return;
        }

        int direction = Math.Sign(x - last);
        _lastX = x;
        if (direction == 0)
        {
            return;
        }

        // A change of direction counts once the hand has moved far enough from the last turning point
        if (direction != _direction && Math.Abs(x - _extreme) >= MinMovement)
        {
            _turns.Enqueue(frame.Time);
            _direction = direction;
        }

        _extreme = direction == _direction ? x : _extreme;
        while (_turns.Count > 0 && frame.Time - _turns.Peek() > WaveTime)
        {
            _turns.Dequeue();
        }

        if (_turns.Count >= 3)
        {
            _turns.Clear();
            actions.ShowMessage("Hello!");
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        _turns.Clear();
        _lastX = null;
        _direction = 0;
    }
}
