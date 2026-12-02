using System;
using System.Numerics;
using NEXA.Domain.Filter;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Mouse;

/// <summary>
/// Domain-level mouse pointer mapping and dwell-click detector.
/// <para>
/// <b>What it is:</b> A hardware-agnostic calculator that translates fingertip camera coordinates to desktop pixel space and detects stationary dwell clicks.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description><b>Normalized Screen Mapping:</b> Uses the shared <see cref="ScreenCoordinateMapper"/> with an outer frame margin.</description></item>
/// <item><description><b>Dynamic Smoothing &amp; Deadzone:</b> Filters micro-jitter using a 2.5px stillness deadzone and speed-adaptive exponential interpolation.</description></item>
/// <item><description><b>Dwell Timer &amp; Radial Charge:</b> Tracks whether the cursor remains within a 28px anchor radius for 0.85 seconds to trigger a click. The next click needs a movement first.</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Why it is used:</b> Eliminates hand tremor and provides a reliable, gesture-free mouse click mechanism without relying on Win32 API calls directly.
/// </para>
/// <para>
/// <b>Consequence:</b> Emits smoothed cursor coordinates and click trigger booleans for consumption by <see cref="MouseController"/>.
/// </para>
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="DwellClickDetector"/> class.
/// </remarks>
/// <param name="mapper">Converts camera positions to screen positions.</param>
/// <param name="time">Optional source of the time. The system time is used by default.</param>
/// <param name="predictor">Optional prediction of the movement. Without it, the pointer follows the measured finger.</param>
public class DwellClickDetector(ScreenCoordinateMapper mapper, TimeProvider? time = null, MotionPredictor? predictor = null)
{
    private readonly PointerActivation _activation = new(time ?? TimeProvider.System);

    /// <summary>
    /// The internal dwell state model tracking hover progress and timer metrics.
    /// </summary>
    public DwellClickState DwellState { get; } = new(time ?? TimeProvider.System);

    /// <summary>
    /// Gets or sets a value indicating whether pointer tracking and dwell clicking are active.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether the user is pointing. Short interruptions are ignored.
    /// </summary>
    public bool IsPointing => _activation.IsActive;

    /// <summary>
    /// 2D camera coordinates of the index fingertip when the most recent click was triggered.
    /// </summary>
    public Vector2 LastClickPosition { get; private set; }

    /// <summary>
    /// Internal smoothed horizontal screen coordinate accumulator.
    /// </summary>
    private double _smoothedScreenX;

    /// <summary>
    /// Internal smoothed vertical screen coordinate accumulator.
    /// </summary>
    private double _smoothedScreenY;

    /// <summary>
    /// Flag indicating whether the smoothing accumulator has been initialized with the first frame's target position.
    /// </summary>
    private bool _hasInitializedPos;

    /// <summary>
    /// Processes hand tracking data for the current frame to update cursor smoothing and evaluate dwell clicking.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    /// <param name="frameWidth">Width of the camera frame in pixels.</param>
    /// <param name="frameHeight">Height of the camera frame in pixels.</param>
    /// <returns>A tuple containing optional target (moveX, moveY) screen coordinates and a boolean indicating whether a click event occurred.</returns>
    public (int? moveX, int? moveY, bool shouldClick) Update(TrackedHand? hand, int frameWidth, int frameHeight)
    {
        if (!Enabled)
        {
            Suspend();
            return (null, null, false);
        }

        if (!_activation.Update(hand) || hand == null)
        {
            // During a short interruption, the pointer stays where it is and a click in progress is kept.
            if (!IsPointing)
            {
                ResetPosition();

                // Pointing again is a new intention, so the next click does not need a movement first.
                // A hand that is already pointing again has not changed its intention.
                if (hand == null || !PointerActivation.IsPointingPose(hand))
                {
                    DwellState.WaitingForMovement = false;
                }
            }

            return (null, null, false);
        }

        // Landmark 8 = Index fingertip. The optional prediction makes up for part of the delay of camera and models.
        Vector2 indexTip = predictor?.Predict(hand.SmoothedLandmarks2D[8]) ?? hand.SmoothedLandmarks2D[8];
        (double targetX, double targetY) = MapToScreen(indexTip.X, indexTip.Y, frameWidth, frameHeight);

        // 1. Dynamic smoothing with stillness deadzone to eliminate webcam tremor
        if (!_hasInitializedPos)
        {
            _smoothedScreenX = targetX;
            _smoothedScreenY = targetY;
            _hasInitializedPos = true;
        }
        else
        {
            double dx = targetX - _smoothedScreenX;
            double dy = targetY - _smoothedScreenY;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            // Deadzone: Ignore micro-drifts smaller than 2.5 pixels to keep cursor rock-steady
            if (dist > 2.5)
            {
                // Dynamic alpha: 0.18 (heavy smoothing during slow aiming) up to 0.85 (direct tracking during fast sweeps)
                double alpha = Math.Clamp(0.18 + (dist / 150.0) * 0.55, 0.18, 0.85);
                _smoothedScreenX += dx * alpha;
                _smoothedScreenY += dy * alpha;
            }
        }

        int finalScreenX = (int)Math.Round(_smoothedScreenX);
        int finalScreenY = (int)Math.Round(_smoothedScreenY);

        // 2. Evaluate stationary dwell hover state
        bool shouldClick = UpdateDwellClick(finalScreenX, finalScreenY, indexTip);

        return (finalScreenX, finalScreenY, shouldClick);
    }

    /// <summary>
    /// Updates the dwell hover state machine and returns <c>true</c> when the required dwell duration is achieved.
    /// </summary>
    private bool UpdateDwellClick(int screenX, int screenY, Vector2 indexTip)
    {
        Vector2 currentScreenPt = new(screenX, screenY);

        // After a click, a resting hand must not click again. The pointer has to move away first.
        if (DwellState.WaitingForMovement)
        {
            DwellState.WaitingForMovement = DistanceToAnchor(currentScreenPt) <= DwellState.DwellRadiusPx;
        }

        if (DwellState.WaitingForMovement || DwellState.InCooldown)
        {
            return false;
        }

        if (!DwellState.IsHovering)
        {
            DwellState.IsHovering = true;
            DwellState.AnchorScreenPos = currentScreenPt;
            DwellState.DwellTimer.Restart();
            DwellState.HoverProgress = 0.0;
            return false;
        }

        // Check if hand remains within allowable dwell radius
        if (DistanceToAnchor(currentScreenPt) <= DwellState.DwellRadiusPx)
        {
            double elapsed = DwellState.DwellTimer.Elapsed.TotalSeconds;
            DwellState.HoverProgress = Math.Clamp(elapsed / DwellState.RequiredDwellSeconds, 0.0, 1.0);

            // Trigger click event upon reaching 100% progress
            if (DwellState.HoverProgress >= 1.0)
            {
                LastClickPosition = indexTip;
                DwellState.SinceLastClick.Restart();
                DwellState.AnchorScreenPos = currentScreenPt;
                DwellState.WaitingForMovement = true;
                DwellState.Reset();
                return true;
            }
        }
        else
        {
            // Reset anchor when drifting outside tolerance circle
            DwellState.AnchorScreenPos = currentScreenPt;
            DwellState.DwellTimer.Restart();
            DwellState.HoverProgress = 0.0;
        }

        return false;
    }

    /// <summary>
    /// Tells the dwell click that a pinch is using the buttons. The resting pointer must then move away before the
    /// next dwell click, otherwise it would click again after a drop or a pinch click.
    /// </summary>
    public void NotifyButtonUsed()
    {
        DwellState.Reset();
        DwellState.AnchorScreenPos = new Vector2((float)_smoothedScreenX, (float)_smoothedScreenY);
        DwellState.WaitingForMovement = _hasInitializedPos;
    }

    private double DistanceToAnchor(Vector2 position)
    {
        return Vector2.Distance(position, DwellState.AnchorScreenPos);
    }

    /// <summary>
    /// Stops the pointer because another gesture is active. The position of the last click is kept, so that
    /// a resting hand does not click again when the pointer continues.
    /// </summary>
    public void Suspend()
    {
        _activation.Reset();
        ResetPosition();
    }

    private void ResetPosition()
    {
        predictor?.Reset();
        _hasInitializedPos = false;
        DwellState.Reset();
    }

    /// <summary>
    /// Maps 2D camera coordinates into desktop screen coordinates with comfort margins.
    /// </summary>
    /// <param name="x">Raw X coordinate in camera image space.</param>
    /// <param name="y">Raw Y coordinate in camera image space.</param>
    /// <param name="frameWidth">Camera frame width.</param>
    /// <param name="frameHeight">Camera frame height.</param>
    /// <returns>The scaled (screenX, screenY) pixel coordinates on the user's monitor.</returns>
    public (double screenX, double screenY) MapToScreen(float x, float y, int frameWidth, int frameHeight)
    {
        return mapper.MapToScreen(x, y, frameWidth, frameHeight);
    }
}
