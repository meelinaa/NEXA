using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.CustomGestures;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Custom;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Custom;

/// <summary>
/// Runs the own gestures of the user and records new ones. A new gesture first presses F13, which most programs
/// ignore. Its action is then set in the file of the own gestures.
/// </summary>
public sealed class CustomGestureController : ISwitchableGesture, IHudStatusProvider
{
    /// <summary>
    /// The action of a new gesture until the user changes it.
    /// </summary>
    public static readonly CustomAction DefaultAction = new KeyAction("F13");

    private static readonly Scalar Color = new(200, 120, 255);
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromSeconds(3);

    private readonly IInputSink _inputSink;
    private readonly IProgramLauncher _launcher;
    private readonly ICustomGestureStore _store;
    private readonly TimeProvider _time;
    private List<CustomGesture> _gestures;
    private string? _message;
    private long _messageTime;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomGestureController"/> class.
    /// </summary>
    /// <param name="inputSink">Presses keys and media keys.</param>
    /// <param name="launcher">Starts programs.</param>
    /// <param name="store">Keeps the own gestures.</param>
    /// <param name="detector">Recognizes and records the gestures.</param>
    /// <param name="time">The source of the time.</param>
    public CustomGestureController(
        IInputSink inputSink, IProgramLauncher launcher, ICustomGestureStore store, CustomGestureDetector detector, TimeProvider time)
    {
        _inputSink = inputSink;
        _launcher = launcher;
        _store = store;
        _time = time;
        Detector = detector;
        _gestures = [];
        Reload();
    }

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public CustomGestureDetector Detector { get; }

    /// <summary>
    /// Gets the own gestures.
    /// </summary>
    public IReadOnlyList<CustomGesture> Gestures => _gestures;

    /// <inheritdoc />
    public string Name => "Custom";

    /// <inheritdoc />
    public char Key => '5';

    /// <inheritdoc />
    public string Description => "Toggle Own Gestures (record a new one with 6)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc />
    /// <remarks>Switching the own gestures on reads the file again, so changed actions work without a restart.</remarks>
    public bool Enabled
    {
        get => Detector.Enabled;
        set
        {
            if (value && !Detector.Enabled)
            {
                Reload();
            }

            Detector.Enabled = value;
        }
    }

    /// <inheritdoc />
    public bool IsEngaged => Detector.IsRecording || Detector.HeldTemplate != null;

    /// <summary>
    /// Reads the own gestures again, for example after the actions were changed in the file. Switching the gestures on
    /// calls it.
    /// </summary>
    public void Reload()
    {
        _gestures = [.. _store.Load()];
        Detector.Templates = [.. _gestures.Select(gesture => gesture.Template)];
    }

    /// <summary>
    /// Starts recording a new gesture. The user holds the new shape still for a moment.
    /// </summary>
    public void StartRecording()
    {
        Detector.StartRecording();
        _message = null;
    }

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        switch (Detector.Update(context.PrimaryHand))
        {
            case CustomGestureEvent.Triggered triggered:
                Run(_gestures[triggered.Index].Action);
                Show($"{_gestures[triggered.Index].Name}");
                break;
            case CustomGestureEvent.Recorded recorded:
                string name = $"Gesture {_gestures.Count + 1}";
                _gestures.Add(new CustomGesture(name, recorded.Template, DefaultAction));
                Detector.Templates = [.. _gestures.Select(gesture => gesture.Template)];
                _store.Save(_gestures);
                Show($"{name} saved. It presses F13 until you change it in gestures.json");
                break;
            case CustomGestureEvent.Rejected rejected:
                Show($"Not saved: {rejected.Reason}");
                break;
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        Detector.Suspend();
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        string? text = Detector.IsRecording
            ? $"RECORDING: hold the new shape still ({Detector.RecordedFrames}/{HandTemplate.FramesToRecord})"
            : _message != null && _time.GetElapsedTime(_messageTime) < FeedbackDuration ? _message : null;
        if (text != null)
        {
            OverlayText.Draw(context.Frame, text, new Point(20, context.FrameHeight - 140), 0.6, Color, 2);
        }

        if (context.PrimaryHand is { } hand && Detector.Progress > 0f)
        {
            Cv2.Ellipse(context.Frame, hand.PalmCenter.ToPixel(), new Size(45, 45), -90, 0, 360 * Detector.Progress, Color, 4, LineTypes.AntiAlias);
        }
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press 5)"
            : Detector.IsRecording ? "Recording a new gesture"
            : $"{_gestures.Count} own gestures (record with 6)";
        return $"Own gestures (5): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Color;
    }

    private void Run(CustomAction action)
    {
        switch (action)
        {
            case KeyAction keys when KeyCombination.TryParse(keys.Keys, out KeyCombination combination):
                _inputSink.SendKeys(combination);
                break;
            case ProgramAction program:
                _launcher.Start(program.Path);
                break;
            case MediaAction { Media: MediaKey.PlayPause }:
                _inputSink.SendMediaPlayPause();
                break;
            case MediaAction media:
                _inputSink.SkipTrack(media.Media == MediaKey.Next);
                break;
        }
    }

    private void Show(string message)
    {
        _message = message;
        _messageTime = _time.GetTimestamp();
    }
}
