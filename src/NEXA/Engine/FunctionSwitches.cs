using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Presentation.Overlays;
using Serilog;

namespace NEXA.Engine;

/// <summary>
/// The functions that the user switches on and off with a key. At the first start, only the basics are on. After that,
/// NEXA remembers every change for the next start.
/// <para>
/// <b>Only what was switched:</b> A function that the user never switched is not saved. It keeps starting as at the
/// first start, so a lamp that is set up later in appsettings.json still starts as configured there.
/// </para>
/// <para>
/// <b>Why only the basics:</b> With about 40 functions, nobody knows every gesture, and a gesture that you do not know
/// can still trigger by mistake. The overview on the key 0 shows all functions, how they work and how to switch them on.
/// </para>
/// </summary>
public sealed class FunctionSwitches
{
    /// <summary>
    /// The last line of the overview, with the keys that start an action instead of switching a function.
    /// </summary>
    public const string Actions = "P stops all gestures   4 practice   6 record an own gesture   2 calibration   H HUD   Q quit";

    private static readonly ILogger Logger = Log.ForContext<FunctionSwitches>();

    // The newer gestures, by their name: title, how they work and how they start. "Settings" means that the value from
    // appsettings.json applies until the user switches the function with its key for the first time.
    private static readonly Dictionary<string, (string Title, string How, Start StartsAs)> Newer = new()
    {
        ["DesktopSwitch"] = ("Virtual desktops", "Swipe three fingers to the side", Start.Off),
        ["TrackSkip"] = ("Next or previous title", "Fist with the thumb to the side", Start.Off),
        ["PinchZoom"] = ("Zoom", "Pinch with both hands, then move them apart or together", Start.Off),
        ["Brightness"] = ("Brightness", "Turn an L of the left hand like a knob", Start.Off),
        ["Presentation"] = ("Presentation mode", "In slides: swipe an open hand, point for a light dot", Start.Off),
        ["Drawing"] = ("Drawing", "Pinch to draw, hold an open hand still to erase", Start.Off),
        ["Head"] = ("Head control", "Turn the head, close the eyes a little longer to click", Start.Off),
        ["Custom"] = ("Own gestures", "Your recorded hand shapes, record a new one with 6", Start.On),
        ["SmartHome"] = ("Smart home lamp", "Open hand: on, fist: off, turned L: dim", Start.Settings),
        ["Obs"] = ("OBS scenes", "Show one, two or three fingers", Start.Settings),
        ["Plugins"] = ("Plugins", "Gestures from the DLLs in the folder plugins", Start.On),
        ["AwayLock"] = ("Lock when away", "Locks the PC when nobody is in front of it", Start.Settings),
    };

    private readonly IFunctionSwitchStore _store;

    // Only the functions that the user switched, with their state
    private Dictionary<string, bool> _remembered = [with(StringComparer.Ordinal)];

    /// <summary>
    /// Initializes a new instance of the <see cref="FunctionSwitches"/> class.
    /// </summary>
    /// <param name="controllers">All gestures.</param>
    /// <param name="store">Remembers the switches for the next start.</param>
    /// <param name="desktop">Optional feedback on the desktop, which can also be switched.</param>
    public FunctionSwitches(NexaControllerBundle controllers, IFunctionSwitchStore store, DesktopFeedback? desktop = null)
    {
        _store = store;
        List<FunctionSwitch> all =
        [
            Create("Mouse", 'C', "Pointer and dwell click", "Point with the index finger, hold still to click", Start.On, controllers.Mouse),
            new("PinchClicks", 'K', "Pinch clicks", "Pinch to click, pinch twice to double-click, hold to drag", true,
                () => controllers.Mouse.Buttons.Enabled, value => controllers.Mouse.Buttons.Enabled = value, () => true),
            Create("Scroll", 'W', "Scrolling", "Swipe an open hand up or down", Start.On, controllers.Scroll),
            Create("WindowGrab", 'G', "Windows", "Fist over a window for 2 s, then move it", Start.On, controllers.WindowGrab),
            Create("Volume", 'V', "Volume", "Turn an L like a knob", Start.On, controllers.Volume),
            Create("TwoHand", 'T', "Two hands", "Maximize, minimize, screenshot with two L, clap to play", Start.Off, controllers.TwoHand),
            Create("MonitorThrow", 'M', "Monitor throw", "After holding a window, swipe the edge of the hand", Start.Off, controllers.MonitorThrow),
            Create("LockSequence", 'L', "Lock the PC", "Both hands: open, fist, open, fist", Start.Off, controllers.Lock),
            Create("CircleUndo", 'U', "Undo and redo", "Turn a peace sign to the left or right", Start.Off, controllers.CircleUndo),
            Create("ShhhMute", 'X', "Microphone", "Four fingers in front of the mouth for 2 s", Start.Off, controllers.ShhhMute),
            Create("HearNoEvil", 'E', "Speakers", "Both hands at the ears for 2 s", Start.Off, controllers.HearNoEvil),
        ];

        foreach (ISwitchableGesture gesture in controllers.ExtraGestures)
        {
            // The calibration is an action, it only runs until it is finished
            if (Newer.TryGetValue(gesture.Name, out (string Title, string How, Start StartsAs) known))
            {
                all.Add(new FunctionSwitch(gesture.Name, gesture.Key, known.Title, known.How, IsOnAtStart(known.StartsAs, gesture.Enabled),
                    () => gesture.Enabled, value => gesture.Enabled = value, () => gesture.IsAvailable));
            }
        }

        if (desktop != null)
        {
            all.Add(new FunctionSwitch("DesktopFeedback", 'O', "Feedback on the desktop", "Shows rings, arrows and texts at the pointer",
                desktop.Enabled, () => desktop.Enabled, value => desktop.Enabled = value, () => true));
        }

        All = all;
    }

    private enum Start
    {
        On,
        Off,
        Settings
    }

    /// <summary>
    /// Gets all functions that can be switched, the basic ones first.
    /// </summary>
    public IReadOnlyList<FunctionSwitch> All { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the overview of all functions is shown.
    /// </summary>
    public bool ShowsOverview { get; set; }

    /// <summary>
    /// Switches every function as the user left it. A function that was never switched starts as at the first start,
    /// where only the basics are on. The app calls this once before the main loop starts.
    /// </summary>
    public void ApplySaved()
    {
        IReadOnlyDictionary<string, bool> saved = _store.Load();
        _remembered = [with(saved, StringComparer.Ordinal)];
        foreach (FunctionSwitch function in All)
        {
            bool isOn = saved.TryGetValue(function.Id, out bool value) ? value : function.IsOnAtFirstStart;

            // A function that is not set up stays off. Its switch stays saved, so it is on again once it is set up.
            function.Set(isOn && function.IsAvailable());
        }

        if (saved.Count == 0)
        {
            Logger.Information("Only the basic functions are on. Press 0 for the overview of all gestures.");
        }
        else
        {
            Logger.Information("{Count} functions are switched as you left them. Press 0 for the overview of all gestures.", saved.Count);
        }
    }

    /// <summary>
    /// Switches the function of a key on or off and remembers it. A function that is not set up stays off.
    /// </summary>
    /// <param name="key">The character code of the key.</param>
    /// <returns><c>true</c> if the key belongs to a function.</returns>
    public bool Toggle(int key)
    {
        char upper = char.ToUpperInvariant((char)key);
        FunctionSwitch? function = All.FirstOrDefault(candidate => candidate.Key == upper);
        if (function == null)
        {
            return false;
        }

        bool isOn = !function.IsOn();
        if (isOn && !function.IsAvailable())
        {
            Logger.Warning("{Function} cannot be switched on, because it is not set up in appsettings.json", function.Title);
            return true;
        }

        function.Set(isOn);
        Remember(function.Id, isOn);
        return true;
    }

    /// <summary>
    /// Remembers that a function was switched in another way, for example in the settings window.
    /// </summary>
    /// <param name="id">The name of the function.</param>
    /// <param name="isOn">Whether it is on now.</param>
    public void Remember(string id, bool isOn)
    {
        _remembered[id] = isOn;

        // Only the switches of the user are saved. A gesture that the practice switched on for a moment is not.
        _store.Save(_remembered);
    }

    /// <summary>
    /// Returns the lines of the overview.
    /// </summary>
    /// <returns>One line for each function.</returns>
    public IReadOnlyList<FunctionOverviewEntry> GetOverview()
    {
        return [.. All.Select(function => new FunctionOverviewEntry(function.Key, function.Title, function.How, function.IsOn(), function.IsAvailable()))];
    }

    private static FunctionSwitch Create(string id, char key, string title, string how, Start start, IGestureController gesture)
    {
        return new FunctionSwitch(id, key, title, how, IsOnAtStart(start, gesture.Enabled), () => gesture.Enabled, value => gesture.Enabled = value, () => true);
    }

    private static bool IsOnAtStart(Start start, bool fromSettings)
    {
        return start switch
        {
            Start.On => true,
            Start.Off => false,
            _ => fromSettings
        };
    }
}

/// <summary>
/// A function that can be switched on and off with a key.
/// </summary>
/// <param name="Id">The name under which the switch is saved.</param>
/// <param name="Key">The key as an upper-case letter or digit.</param>
/// <param name="Title">The name in the overview.</param>
/// <param name="How">How the gesture works, in a few words.</param>
/// <param name="IsOnAtFirstStart">Whether the function is on at the first start.</param>
/// <param name="IsOn">Reads whether the function is on.</param>
/// <param name="Set">Switches the function on or off.</param>
/// <param name="IsAvailable">Reads whether the function can be switched on.</param>
public sealed record FunctionSwitch(
    string Id,
    char Key,
    string Title,
    string How,
    bool IsOnAtFirstStart,
    Func<bool> IsOn,
    Action<bool> Set,
    Func<bool> IsAvailable);
