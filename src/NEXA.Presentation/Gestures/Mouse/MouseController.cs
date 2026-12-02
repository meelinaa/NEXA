using System;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Mouse;

/// <summary>
/// Application adapter bridging domain pointer mapping and dwell-clicking with OS mouse events and visual feedback rendering.
/// <para>
/// <b>What it is:</b> The controller responsible for moving the Windows mouse cursor and issuing left clicks based on hand gestures.
/// </para>
/// </summary>
public class MouseController : IHudStatusProvider, IGestureController
{
    private readonly IInputSink _inputSink;

    // The last position sent to Windows, the distance between the fingertip and the held pointer while dragging,
    // and the place of the last short pinch
    private (int X, int Y)? _cursor;
    private (int X, int Y) _dragOffset;
    private (int X, int Y)? _lastTap;

    /// <summary>
    /// The core domain detector handling screen mapping, smoothing, and dwell clicking.
    /// </summary>
    public DwellClickDetector Detector { get; }

    /// <summary>
    /// Gets or sets a value indicating whether mouse tracking and clicking are enabled.
    /// </summary>
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc/>
    public string Name => "Mouse";

    /// <inheritdoc/>
    public GesturePriority Priority => GesturePriority.Pointer;

    /// <inheritdoc/>
    public bool IsEngaged => Detector.IsPointing;

    /// <summary>
    /// Gets the internal dwell state machine from the detector.
    /// </summary>
    public DwellClickState DwellState => Detector.DwellState;

    /// <summary>
    /// Raised on every frame in which the pointer is active.
    /// </summary>
    public event Action? PointerActive;

    /// <summary>
    /// Gets the last position of the pointer that NEXA sent to Windows, or <c>null</c> while no hand points.
    /// </summary>
    public (int X, int Y)? CursorPosition => _cursor;

    /// <summary>
    /// Gets the buttons that pinches press: click, double click, drag and right click.
    /// </summary>
    public PinchButtonDetector Buttons { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="MouseController"/> class.
    /// </summary>
    /// <param name="inputSink">The output adapter for OS inputs.</param>
    /// <param name="detector">Calculates the pointer position and detects clicks.</param>
    /// <param name="buttons">Optional buttons for pinches. By default, they use the system time.</param>
    public MouseController(
        IInputSink inputSink,
        DwellClickDetector detector,
        PinchButtonDetector? buttons = null)
    {
        _inputSink = inputSink;
        Detector = detector;
        Buttons = buttons ?? new PinchButtonDetector(TimeProvider.System);
    }

    /// <summary>
    /// Processes hand tracking data for the current frame, updating physical cursor position and triggering clicks if ready.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    /// <param name="frameWidth">Width of the camera frame in pixels.</param>
    /// <param name="frameHeight">Height of the camera frame in pixels.</param>
    public void Update(TrackedHand? hand, int frameWidth, int frameHeight)
    {
        (int? moveX, int? moveY, bool shouldClick) = Detector.Update(hand, frameWidth, frameHeight);
        MouseButtonAction action = Buttons.Update(Detector.IsPointing ? hand : null);

        if (moveX is int x && moveY is int y)
        {
            if (action == MouseButtonAction.Press)
            {
                // Pinching moves the fingertip. The held pointer must not jump by that distance.
                (int heldX, int heldY) = _cursor ?? (x, y);
                _dragOffset = (x - heldX, y - heldY);
            }

            if (Buttons.IsDragging)
            {
                MoveCursor(x - _dragOffset.X, y - _dragOffset.Y);
            }
            else if (!Buttons.IsPinching || _cursor == null)
            {
                // While a pinch closes, the pointer stays still, so that a click and a double click hit their target
                MoveCursor(x, y);
            }
        }

        if (Buttons.IsPinching || action != MouseButtonAction.None)
        {
            Detector.NotifyButtonUsed();
            shouldClick = false;
        }

        if (shouldClick)
        {
            _inputSink.Click();
        }

        Perform(action);
    }

    /// <inheritdoc/>
    public void Process(FrameContext context)
    {
        Update(context.PrimaryHand, context.FrameWidth, context.FrameHeight);

        if (Detector.IsPointing)
        {
            PointerActive?.Invoke();
        }
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        // A button that stays pressed would turn every later movement of the real mouse into dragging
        if (Buttons.Suspend())
        {
            _inputSink.ReleaseLeftButton();
        }

        Detector.Suspend();
        _cursor = null;
    }

    private void MoveCursor(int x, int y)
    {
        _inputSink.MoveCursor(x, y);
        _cursor = (x, y);
    }

    private void Perform(MouseButtonAction action)
    {
        switch (action)
        {
            case MouseButtonAction.Click:
                _inputSink.Click();
                _lastTap = _cursor;
                break;
            case MouseButtonAction.DoubleClick:
                // Windows only sees a double click if both clicks hit the same place
                if (_lastTap is { } tap)
                {
                    MoveCursor(tap.X, tap.Y);
                }

                _inputSink.Click();
                break;
            case MouseButtonAction.RightClick:
                _inputSink.RightClick();
                break;
            case MouseButtonAction.Press:
                _inputSink.PressLeftButton();
                break;
            case MouseButtonAction.Release:
                _inputSink.ReleaseLeftButton();
                break;
        }
    }

    /// <summary>
    /// Renders visual feedback (radial charging arc and click ripple flash) onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="hand">The currently tracked hand.</param>
    public void RenderFeedback(Mat frame, TrackedHand? hand)
    {
        MouseFeedbackRenderer.Render(frame, hand, DwellState, Detector.LastClickPosition);
        MouseFeedbackRenderer.RenderButtons(frame, Buttons);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame, context.PrimaryHand);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string mouseStatus = !Enabled ? "OFF (press C)"
            : Buttons.IsDragging ? "Dragging (open the pinch)"
            : DwellState.IsHovering && DwellState.HoverProgress > 0.05 ? $"Click: {(int)(DwellState.HoverProgress * 100)}%"
            : Buttons.Enabled ? "On (point, pinch to click)"
            : "On (point)";
        return $"Mouse (C): {mouseStatus}";
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor() =>
        Enabled ? new Scalar(0, 255, 120) : new Scalar(160, 160, 160);
}

