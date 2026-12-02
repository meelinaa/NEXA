using System;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.SmartHome;

/// <summary>
/// Controls a lamp: an open hand held still switches it on, a fist held still switches it off, and an L turned like
/// a knob dims it. Each hold switches only once.
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class LightGestureDetector(TimeProvider time)
{
    /// <summary>
    /// How long the open hand or the fist must be held.
    /// </summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// The smallest change of the brightness that is sent, in percent.
    /// </summary>
    public const int MinStep = 5;

    private readonly GestureTimer _hold = new(time);
    private LightCommandKind? _held;
    private bool _waitsForRelease;
    private double? _baselineAngle;
    private int _baselineBrightness;

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets the brightness that was sent last, in percent. Before the first command it is 100.
    /// </summary>
    public int Brightness { get; private set; } = 100;

    /// <summary>
    /// Gets how far the hold has progressed, from 0 to 1.
    /// </summary>
    public float Progress => _held != null && !_waitsForRelease ? (float)Math.Min(1.0, _hold.Elapsed / HoldTime) : 0f;

    /// <summary>
    /// Gets a value indicating whether the L is turned at the moment.
    /// </summary>
    public bool IsDimming => _baselineAngle != null;

    /// <summary>
    /// Updates the gesture with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <returns>The command for the lamp, or <c>null</c>.</returns>
    public LightCommand? Update(TrackedHand? hand)
    {
        if (!Enabled || hand == null)
        {
            Reset();
            return null;
        }

        if (hand.Gesture == HandGesture.L)
        {
            _held = null;
            return Dim(hand);
        }

        _baselineAngle = null;
        HandShape shape = HandShape.Of(hand);
        LightCommandKind? kind = shape.IsOpen ? LightCommandKind.On : shape.IsFist ? LightCommandKind.Off : null;
        if (kind == null)
        {
            _held = null;
            _waitsForRelease = false;
            return null;
        }

        if (kind != _held)
        {
            _held = kind;
            _waitsForRelease = false;
            _hold.Restart();
        }

        if (_waitsForRelease || _hold.IsWithin(HoldTime))
        {
            return null;
        }

        _waitsForRelease = true;
        return new LightCommand(kind.Value, Brightness);
    }

    /// <summary>
    /// Forgets a hold or a turn that has not been completed.
    /// </summary>
    public void Reset()
    {
        _held = null;
        _waitsForRelease = false;
        _baselineAngle = null;
    }

    private LightCommand? Dim(TrackedHand hand)
    {
        double angle = RotaryDial.GetAngle(hand);
        if (_baselineAngle is not { } baseline)
        {
            _baselineAngle = angle;
            _baselineBrightness = Brightness;
            return null;
        }

        double rotation = RotaryDial.GetRotation(angle, baseline);
        int target = (int)Math.Round(Math.Clamp(_baselineBrightness + rotation / RotaryDial.FullRangeDegrees * 100.0, 0.0, 100.0));
        if (Math.Abs(target - Brightness) < MinStep && target is not (0 or 100))
        {
            return null;
        }

        if (target == Brightness)
        {
            return null;
        }

        Brightness = target;
        return new LightCommand(LightCommandKind.Dim, target);
    }
}

/// <summary>
/// What the lamp must do.
/// </summary>
/// <param name="Kind">Switch on, switch off or dim.</param>
/// <param name="Brightness">The brightness in percent, for dimming.</param>
public readonly record struct LightCommand(LightCommandKind Kind, int Brightness);

/// <summary>
/// The kinds of commands for the lamp.
/// </summary>
public enum LightCommandKind
{
    /// <summary>Switch on.</summary>
    On,

    /// <summary>Switch off.</summary>
    Off,

    /// <summary>Change the brightness.</summary>
    Dim
}
