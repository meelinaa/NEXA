using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Calibration;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Calibration;

/// <summary>
/// Guides the user through the calibration: point at the four corners and hold the hand still at each. The result is
/// saved for the next start, and the click values apply at once.
/// <para>
/// <b>Only calibrating:</b> While it runs, the other gestures wait, so that pointing does not click.
/// </para>
/// </summary>
/// <param name="session">Measures reach and trembling.</param>
/// <param name="store">Saves the result.</param>
/// <param name="dwell">The dwell click, which gets the new values at once.</param>
public sealed class CalibrationController(CalibrationSession session, ICalibrationStore store, DwellClickDetector dwell)
    : ISwitchableGesture, IHudStatusProvider
{
    private static readonly Scalar Color = new(255, 160, 255);

    /// <summary>
    /// Gets the session.
    /// </summary>
    public CalibrationSession Session { get; } = session;

    /// <inheritdoc />
    public string Name => "Calibration";

    /// <inheritdoc />
    public char Key => '2';

    /// <inheritdoc />
    public string Description => "Start or cancel the Calibration (Point at the Four Corners)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.Exclusive;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Session.IsRunning;
        set
        {
            if (value)
            {
                Session.Start();
            }
            else
            {
                Session.Cancel();
            }
        }
    }

    /// <inheritdoc />
    public bool IsEngaged => Session.IsRunning;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        if (!Session.Update(context.PrimaryHand, context.FrameWidth, context.FrameHeight) || Session.Result is not { } result)
        {
            return;
        }

        store.Save(result);

        // The margin and the filter need a new start. The click values can change at once.
        dwell.DwellState.DwellRadiusPx = result.DwellRadiusPixels;
        dwell.DwellState.RequiredDwellSeconds = result.DwellClickMilliseconds / 1000.0;
    }

    /// <inheritdoc />
    public void Suspend()
    {
        // The session goes on. Only the current hold starts again with the next frame.
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (Session.CurrentCorner is not { } corner)
        {
            return;
        }

        Mat frame = context.Frame;
        Point target = corner switch
        {
            CalibrationCorner.TopLeft => new Point(40, 40),
            CalibrationCorner.TopRight => new Point(frame.Width - 40, 40),
            CalibrationCorner.BottomRight => new Point(frame.Width - 40, frame.Height - 40),
            _ => new Point(40, frame.Height - 40)
        };

        Cv2.Circle(frame, target, 18, Color, 3, LineTypes.AntiAlias);
        Cv2.Ellipse(frame, target, new Size(28, 28), -90, 0, 360 * Session.Progress, Color, 5, LineTypes.AntiAlias);

        string text = $"CALIBRATION {(int)corner + 1}/4: point to the {GetName(corner)} corner you can reach and hold still";
        Size size = OverlayText.GetSize(text, 0.55, 2);
        OverlayText.Draw(frame, text, new Point((frame.Width - size.Width) / 2, frame.Height / 2), 0.55, Color, 2);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = Session.CurrentCorner is { } corner ? $"Point to the {GetName(corner)} corner"
            : Session.Result is { } result ? $"Saved (radius {result.DwellRadiusPixels:0} px, margin {result.MarginPercent:P0})"
            : "OFF (press 2)";
        return $"Calibration (2): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return Session.IsRunning ? Color : new Scalar(160, 160, 160);
    }

    private static string GetName(CalibrationCorner corner) => corner switch
    {
        CalibrationCorner.TopLeft => "top left",
        CalibrationCorner.TopRight => "top right",
        CalibrationCorner.BottomRight => "bottom right",
        _ => "bottom left"
    };
}
