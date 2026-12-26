using System.Collections.Generic;
using System.Drawing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Head;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Point = OpenCvSharp.Point;

namespace NEXA.Presentation.Gestures.Head;

/// <summary>
/// Controls the pointer without hands: turning the head moves it, and closing both eyes a little longer clicks.
/// It is off by default.
/// </summary>
/// <param name="inputSink">Moves the pointer and clicks.</param>
/// <param name="head">Turns the head into a position of the pointer.</param>
/// <param name="blink">Recognizes a long blink.</param>
public sealed class HeadController(IInputSink inputSink, HeadPointer head, BlinkClickDetector blink)
    : ISwitchableGesture, IHudStatusProvider
{
    private static readonly Scalar Color = new(255, 230, 120);
    private bool _enabled;
    private bool _faceVisible;

    /// <summary>
    /// Gets the detector for the long blink.
    /// </summary>
    public BlinkClickDetector Blink { get; } = blink;

    /// <summary>
    /// Gets the part that turns the head into a position of the pointer.
    /// </summary>
    public HeadPointer Head { get; } = head;

    /// <inheritdoc />
    public string Name => "Head";

    /// <inheritdoc />
    public char Key => '3';

    /// <inheritdoc />
    public string Description => "Toggle Head Control (Turn the Head, Close the Eyes a Little Longer to Click)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.Pointer;

    /// <inheritdoc />
    public bool Enabled
    {
        get => _enabled;
        set
        {
            // Each start measures the middle again, because the user may sit differently now
            if (value && !_enabled)
            {
                Head.Recenter();
            }

            _enabled = value;
        }
    }

    /// <inheritdoc />
    public bool IsEngaged => _faceVisible;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        _faceVisible = context.PrimaryFace != null;
        IReadOnlyList<Rectangle> monitors = inputSink.GetMonitors();
        Rectangle screen = monitors.Count > 0 ? monitors[0] : new Rectangle(0, 0, 1920, 1080);

        if (Head.Update(context.PrimaryFace, screen) is { } position)
        {
            inputSink.MoveCursor(position.X, position.Y);
        }

        if (Blink.Update(context.PrimaryFace))
        {
            inputSink.Click();
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        _faceVisible = false;
        Blink.Reset();
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (!Enabled || context.PrimaryFace is not { } face)
        {
            return;
        }

        Point nose = face.Landmarks[FaceMeasurements.NoseTip].ToPixel();
        System.Numerics.Vector2 direction = FaceMeasurements.GetDirection(face);
        Point end = new(nose.X + (int)(direction.X * 600), nose.Y + (int)(direction.Y * 600));
        Cv2.ArrowedLine(context.Frame, nose, end, Color, 3, LineTypes.AntiAlias, 0, 0.3);

        string text = !Head.IsCentered ? "HEAD: LOOK STRAIGHT AHEAD"
            : Blink.AreClosed ? $"EYES CLOSED {Blink.ClosedFor.TotalSeconds:0.0} S"
            : "HEAD CONTROL";
        OverlayText.Draw(context.Frame, text, new Point(nose.X - 80, nose.Y - 120), 0.6, Color, 2);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press 3)"
            : !Head.IsCentered ? "Look straight ahead"
            : "On (turn the head, close the eyes to click)";
        return $"Head (3): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Color;
    }
}
