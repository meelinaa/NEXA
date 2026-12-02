using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Presentation;
using NEXA.Domain.Profiles;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Presentation;

/// <summary>
/// Controls a presentation while a presentation program is in front: swipes change the slide, a fist blacks it out,
/// and the pointing finger shows a light dot on the screen.
/// <para>
/// <b>Only the presentation:</b> While a hand is visible in a presentation, the other gestures wait, so that talking
/// hands neither move the pointer nor scroll.
/// </para>
/// </summary>
public sealed class PresentationController : ISwitchableGesture, IHudStatusProvider
{
    private static readonly Scalar Color = new(80, 80, 255);
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromMilliseconds(700);
    private static readonly KeyCombination NextSlide = KeyCombination.Parse("Right");
    private static readonly KeyCombination PreviousSlide = KeyCombination.Parse("Left");
    private static readonly KeyCombination Blackout = KeyCombination.Parse("B");

    private readonly IInputSink _inputSink;
    private readonly ScreenCoordinateMapper _mapper;
    private readonly IForegroundApp _foreground;
    private readonly FrozenSet<string> _apps;
    private bool _handVisible;

    /// <summary>
    /// Initializes a new instance of the <see cref="PresentationController"/> class.
    /// </summary>
    /// <param name="inputSink">Sends the keys of the presentation.</param>
    /// <param name="detector">Recognizes the gestures.</param>
    /// <param name="mapper">Converts the pointing finger into a position on the screen.</param>
    /// <param name="foreground">Tells which program is in front.</param>
    /// <param name="apps">The presentation programs, for example <c>POWERPNT</c>.</param>
    public PresentationController(
        IInputSink inputSink,
        SlideDetector detector,
        ScreenCoordinateMapper mapper,
        IForegroundApp foreground,
        IEnumerable<string> apps)
    {
        _inputSink = inputSink;
        Detector = detector;
        _mapper = mapper;
        _foreground = foreground;
        // An empty name would match a window whose program is unknown
        _apps = apps.Select(AppProfile.NormalizeApp).Where(app => app.Length > 0).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public SlideDetector Detector { get; }

    /// <summary>
    /// Gets a value indicating whether a presentation program is in front and the mode is switched on.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets the light dot in screen pixels, or <c>null</c> if no finger points in a presentation.
    /// </summary>
    public (int X, int Y)? LightDotOnScreen { get; private set; }

    /// <inheritdoc />
    public string Name => "Presentation";

    /// <inheritdoc />
    public char Key => 'I';

    /// <inheritdoc />
    public string Description => "Toggle Presentation Mode (Swipe Slides, Light Dot, Fist Blackout)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.Exclusive;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc />
    public bool IsEngaged => IsActive && _handVisible;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        if (!Enabled || !_apps.Contains(AppProfile.NormalizeApp(_foreground.ProcessName)))
        {
            Suspend();
            return;
        }

        IsActive = true;
        _handVisible = context.PrimaryHand != null;

        SlideAction? action = Detector.Update(context.PrimaryHand);
        LightDotOnScreen = Detector.LightDot is { } dot ? ToScreen(dot.X, dot.Y, context) : null;
        switch (action)
        {
            case SlideAction.Next:
                _inputSink.SendKeys(NextSlide);
                break;
            case SlideAction.Previous:
                _inputSink.SendKeys(PreviousSlide);
                break;
            case SlideAction.ToggleBlackout:
                _inputSink.SendKeys(Blackout);
                break;
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        // A mode that is switched off or stopped must neither draw nor block the other gestures
        IsActive = false;
        _handVisible = false;
        Detector.Suspend();
        LightDotOnScreen = null;
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (!IsActive)
        {
            return;
        }

        OverlayText.Draw(context.Frame, "PRESENTATION", new Point(context.FrameWidth - 190, context.FrameHeight - 20), 0.6, Color, 2);
        if (context.PrimaryHand is { } hand && Detector.BlackoutProgress > 0f)
        {
            Cv2.Ellipse(context.Frame, hand.PalmCenter.ToPixel(), new Size(40, 40), -90, 0, 360 * Detector.BlackoutProgress, Color, 4, LineTypes.AntiAlias);
        }

        if (Detector.LastAction is { } last && Detector.SinceLastSlide.IsWithin(FeedbackDuration))
        {
            string text = last switch
            {
                SlideAction.Next => "NEXT SLIDE >>",
                SlideAction.Previous => "<< PREVIOUS SLIDE",
                _ => Detector.IsBlackedOut ? "SLIDE HIDDEN" : "SLIDE SHOWN"
            };
            Size size = OverlayText.GetSize(text, 1.0, 2);
            OverlayText.Draw(context.Frame, text, new Point((context.FrameWidth - size.Width) / 2, context.FrameHeight / 2), 1.0, Color, 2);
        }
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press I)"
            : !IsActive ? "Waiting for a presentation"
            : Detector.IsBlackedOut ? "Slide hidden (hold a fist)"
            : "Presenting (swipe, point, fist)";
        return $"Slides (I): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : IsActive ? Color : new Scalar(0, 255, 120);
    }

    private (int X, int Y) ToScreen(float x, float y, FrameContext context)
    {
        (double screenX, double screenY) = _mapper.MapToScreen(x, y, context.FrameWidth, context.FrameHeight);
        return ((int)Math.Round(screenX), (int)Math.Round(screenY));
    }
}
