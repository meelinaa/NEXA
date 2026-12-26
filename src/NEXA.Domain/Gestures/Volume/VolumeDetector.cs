using System;
using System.Numerics;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Volume;

/// <summary>
/// Domain-level analyzer detecting L-gesture activation gates and continuous rotary hand angle tilting for system volume adjustment.
/// <para>
/// <b>What it is:</b> A continuous angular dial analyzer translating hand orientation into master audio volume scalars.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description><b>L-Gesture Recognition:</b> Only reacts to <see cref="HandGesture.L"/>.</description></item>
/// <item><description><b>Rotary Angle Estimation:</b> Tracks the angular orientation of the Index finger vector relative to the locked baseline angle.</description></item>
/// <item><description><b>Continuous Dial Mapping:</b> Maps clock-wise tilt to volume increments and counter-clockwise tilt to volume decrements with a +/-2.0° deadzone.</description></item>
/// <item><description><b>Adaptive Exponential Smoothing:</b> Smooths volume changes to prevent abrupt audio stepping or jitter.</description></item>
/// </list>
/// </para>
/// </summary>
public class VolumeDetector
{
    /// <summary>
    /// The volume changes by at most 2 percentage points per frame. Even if the hand is detected incorrectly,
    /// the sound can never suddenly become loud.
    /// </summary>
    public const float MaxChangePerFrame = 0.02f;

    /// <summary>
    /// If the volume differs from the last value by more than this, something else has changed it. Smaller
    /// differences can come from devices that round the volume.
    /// </summary>
    public const float MaxRoundingError = 0.05f;

    private readonly PoseTolerance _pose;

    /// <summary>
    /// Initializes a new instance of the <see cref="VolumeDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public VolumeDetector(TimeProvider? time = null)
    {
        _pose = new PoseTolerance(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Gets the internal state container tracking baseline angles, volume levels, and dial geometry.
    /// </summary>
    public VolumeState State { get; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether rotary volume detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether an L of the left hand is ignored, because it changes the brightness.
    /// </summary>
    public bool IgnoreLeftHand { get; set; }

    /// <summary>
    /// Evaluates tracked hand data for the current frame to compute master audio volume adjustments.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    /// <param name="audioSink">The audio adapter used to query and update Windows master volume.</param>
    /// <returns>The new volume from 0 to 1, or <c>null</c> if it must not be changed. Setting the old volume again
    /// could undo a change that something else has just made.</returns>
    public float? Update(TrackedHand? hand, IAudioSink audioSink)
    {
        if (!Enabled || hand == null)
        {
            Reset();
            return null;
        }

        State.DialCenter = hand.SmoothedLandmarks2D[9];
        State.IndexTip = hand.SmoothedLandmarks2D[8];

        // 1. Check the L Gesture. With the brightness gesture, the L of the left hand is for the brightness.
        bool isL = hand.Gesture == HandGesture.L && !(IgnoreLeftHand && hand.Handedness == "Left");
        if (!_pose.Update(isL))
        {
            Reset();
            return null;
        }

        if (!isL)
        {
            return null; // A short interruption
        }

        // 2. Compute Index Finger Rotary Angle
        // Angle in degrees: 0 is horizontal right, -90 is straight up, +90 is straight down
        double currentAngle = RotaryDial.GetAngle(hand);

        // 3. Gesture Initiation: Lock Baseline Angle & Capture Starting System Volume
        // If the volume was changed by something else, the gesture starts over with this value. After switching to
        // headphones, for example, they would otherwise suddenly play at the volume of the speakers.
        float currentVolume = audioSink.GetMasterVolume();
        if (!State.IsActive || Math.Abs(currentVolume - State.SmoothedVolume) > MaxRoundingError)
        {
            State.IsActive = true;
            State.BaselineAngle = currentAngle;
            State.BaselineVolume = currentVolume;
            State.SmoothedVolume = State.BaselineVolume;
            State.AngleDelta = 0.0;
            return null;
        }

        // 4. Compute Angular Delta with Circular Wrap-Around Protection and a dead zone of +/- 2 degrees
        double delta = RotaryDial.GetRotation(currentAngle, State.BaselineAngle);
        State.AngleDelta = delta;

        // Clockwise rotation (tilting right) increases volume; Counter-clockwise decreases volume
        // Sensitivity: 75 degrees rotation maps to 100% full-scale volume range
        double volumeChange = delta / RotaryDial.FullRangeDegrees;
        float rawTargetVolume = (float)Math.Clamp(State.BaselineVolume + volumeChange, 0.0, 1.0);

        // Adaptive smoothing
        float step = (rawTargetVolume - State.SmoothedVolume) * 0.40f;
        State.SmoothedVolume += Math.Clamp(step, -MaxChangePerFrame, MaxChangePerFrame);

        return State.SmoothedVolume;
    }

    /// <summary>
    /// Resets the rotary state machine upon gesture release.
    /// </summary>
    public void Reset()
    {
        _pose.Reset();
        State.IsActive = false;
        State.BaselineAngle = 0.0;
        State.AngleDelta = 0.0;
    }
}
