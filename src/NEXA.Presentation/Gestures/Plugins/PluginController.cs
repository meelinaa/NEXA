using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Plugins;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Serilog;

namespace NEXA.Presentation.Gestures.Plugins;

/// <summary>
/// Runs the gestures from plugins. Each plugin is shielded on its own: if it fails in three images in a row, only this
/// plugin is switched off, like the coordinator does it with the gestures of NEXA.
/// </summary>
public sealed class PluginController : ISwitchableGesture, IHudStatusProvider
{
    /// <summary>
    /// After this number of failed images in a row, a plugin is switched off.
    /// </summary>
    public const int MaxFailedFrames = 3;

    private static readonly ILogger Logger = Log.ForContext<PluginController>();
    private static readonly Scalar Color = new(200, 200, 120);
    private static readonly TimeSpan MessageTime = TimeSpan.FromSeconds(3);

    private readonly List<Entry> _entries;
    private readonly Actions _actions;
    private readonly TimeProvider _time;
    private readonly long _start;

    /// <summary>
    /// Initializes a new instance of the <see cref="PluginController"/> class.
    /// </summary>
    /// <param name="plugins">The loaded plugins.</param>
    /// <param name="inputSink">Presses the keys of the plugins.</param>
    /// <param name="time">The source of the time.</param>
    public PluginController(IEnumerable<IGesturePlugin> plugins, IInputSink inputSink, TimeProvider time)
    {
        _entries = [.. plugins.Select(plugin => new Entry(plugin))];
        _time = time;
        _start = time.GetTimestamp();
        _actions = new Actions(inputSink, time);
    }

    /// <summary>
    /// Gets the names of the plugins that still run.
    /// </summary>
    public IEnumerable<string> RunningPlugins => _entries.Where(entry => !entry.IsSwitchedOff).Select(entry => entry.Plugin.Name);

    /// <summary>
    /// Gets the names of the plugins that were switched off after errors.
    /// </summary>
    public IEnumerable<string> FailedPlugins => _entries.Where(entry => entry.IsSwitchedOff).Select(entry => entry.Plugin.Name);

    /// <inheritdoc />
    public string Name => "Plugins";

    /// <inheritdoc />
    public char Key => '9';

    /// <inheritdoc />
    public string Description => "Toggle the Gestures from Plugins";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc />
    public bool Enabled { get; set; } = true;

    /// <inheritdoc />
    public bool IsEngaged => false;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        if (_entries.Count == 0)
        {
            return;
        }

        PluginFrame frame = new(
            _time.GetElapsedTime(_start),
            context.FrameWidth,
            context.FrameHeight,
            [.. context.TrackedHands.Select(hand => new PluginHand(
                hand.Id, hand.IsPrimary, hand.Handedness == "Left", [.. hand.SmoothedLandmarks2D], hand.Gesture.ToString()))]);

        foreach (Entry entry in _entries.Where(entry => !entry.IsSwitchedOff))
        {
            Run(entry, plugin => plugin.OnFrame(frame, _actions));
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        foreach (Entry entry in _entries.Where(entry => !entry.IsSwitchedOff))
        {
            Run(entry, plugin => plugin.Reset());
        }
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (_actions.Message is { } message && _actions.SinceMessage < MessageTime)
        {
            OverlayText.Draw(context.Frame, message, new Point(20, context.FrameHeight - 230), 0.7, Color, 2);
        }
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press 9)"
            : _entries.Count == 0 ? "No plugins"
            : string.Join(", ", RunningPlugins.Concat(FailedPlugins.Select(name => $"{name} (off after errors)")));
        return $"Plugins (9): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Color;
    }

    // A plugin that fails must not stop the other plugins or the gestures of NEXA
    private static void Run(Entry entry, Action<IGesturePlugin> action)
    {
        try
        {
            action(entry.Plugin);
            entry.FailedFrames = 0;
        }
        catch (Exception ex)
        {
            entry.FailedFrames++;
            Logger.Error(ex, "The plugin {Plugin} failed ({Count} of {Max})", entry.Plugin.Name, entry.FailedFrames, MaxFailedFrames);
            if (entry.FailedFrames >= MaxFailedFrames)
            {
                entry.IsSwitchedOff = true;
                Logger.Error("The plugin {Plugin} was switched off", entry.Plugin.Name);
            }
        }
    }

    private sealed class Entry(IGesturePlugin plugin)
    {
        public IGesturePlugin Plugin { get; } = plugin;

        public int FailedFrames { get; set; }

        public bool IsSwitchedOff { get; set; }
    }

    private sealed class Actions(IInputSink inputSink, TimeProvider time) : IPluginActions
    {
        private long _messageTime;

        public string? Message { get; private set; }

        public TimeSpan SinceMessage => time.GetElapsedTime(_messageTime);

        public void PressKeys(string keys)
        {
            if (KeyCombination.TryParse(keys, out KeyCombination combination))
            {
                inputSink.SendKeys(combination);
            }
        }

        public void ShowMessage(string text)
        {
            Message = text;
            _messageTime = time.GetTimestamp();
        }
    }
}
