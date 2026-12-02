using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Presentation.Gestures.CircleUndo;
using NEXA.Presentation.Gestures.HearNoEvil;
using NEXA.Presentation.Gestures.Lock;
using NEXA.Presentation.Gestures.MonitorThrow;
using NEXA.Presentation.Gestures.Mouse;
using NEXA.Presentation.Gestures.Scroll;
using NEXA.Presentation.Gestures.ShhhMute;
using NEXA.Presentation.Gestures.TwoHand;
using NEXA.Presentation.Gestures.VirtualObject;
using NEXA.Presentation.Gestures.Volume;
using NEXA.Presentation.Gestures.WindowGrab;
using NEXA.Presentation.Overlays;

namespace NEXA.Engine;

/// <summary>
/// Aggregate parameter object grouping all gesture-domain controllers injected into <see cref="NexaEngine"/>.
/// <para>
/// <b>What it is:</b> A Facade/Aggregate that collapses the 11 domain controller constructor parameters into a single,
/// cohesive object – eliminating Constructor-Overinjection while preserving full individual testability of each controller.
/// </para>
/// <para>
/// <b>Why it is used:</b> The DI container resolves each controller independently; the bundle only exists as a transport
/// object to keep the <see cref="NexaEngine"/> constructor signature lean and readable.
/// </para>
/// </summary>
public sealed class NexaControllerBundle : IEnumerable<IHudStatusProvider>
{
    /// <summary>Gets the mouse pointer and dwell-click controller.</summary>
    public MouseController Mouse { get; }

    /// <summary>Gets the physics-based palm swipe scroll controller.</summary>
    public ScrollController Scroll { get; }

    /// <summary>Gets the window grab, auto-resize, and 8-zone snap-dock controller.</summary>
    public WindowGrabController WindowGrab { get; }

    /// <summary>Gets the two-hand gesture controller (play/pause, screenshot, maximize/minimize).</summary>
    public TwoHandGestureController TwoHand { get; }

    /// <summary>Gets the monitor-throw controller for cross-display window transfer.</summary>
    public MonitorThrowController MonitorThrow { get; }

    /// <summary>Gets the L-gesture rotary volume dial controller.</summary>
    public VolumeController Volume { get; }

    /// <summary>Gets the four-step gesture lock-sequence controller.</summary>
    public LockSequenceController Lock { get; }

    /// <summary>Gets the wrist-rotation undo/redo controller.</summary>
    public CircleUndoController CircleUndo { get; }

    /// <summary>Gets the Shhh-gesture microphone mute controller.</summary>
    public ShhhMuteController ShhhMute { get; }

    /// <summary>Gets the hear-no-evil speaker mute controller.</summary>
    public HearNoEvilController HearNoEvil { get; }

    /// <summary>Gets the AR virtual test object controller, or <c>null</c> if it is not shown.</summary>
    public VirtualObjectController? VirtualObject { get; }

    /// <summary>
    /// Gets all controllers that show a status line in the HUD, in display order.
    /// </summary>
    public IReadOnlyList<IHudStatusProvider> StatusProviders { get; }

    /// <summary>
    /// Gets the newer gestures, which bring their own key.
    /// </summary>
    public IReadOnlyList<ISwitchableGesture> ExtraGestures { get; }

    /// <summary>
    /// Gets all gestures in the order in which they run. Gestures with both hands come first. Scrolling comes last,
    /// because almost any open hand can scroll.
    /// </summary>
    public IReadOnlyList<IGestureController> Gestures { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="NexaControllerBundle"/> class and connects gestures that depend on each other.
    /// </summary>
    public NexaControllerBundle(
        MouseController mouse,
        ScrollController scroll,
        WindowGrabController windowGrab,
        TwoHandGestureController twoHand,
        MonitorThrowController monitorThrow,
        VolumeController volume,
        LockSequenceController lockSeq,
        CircleUndoController circleUndo,
        ShhhMuteController shhhMute,
        HearNoEvilController hearNoEvil,
        VirtualObjectController? virtualObject = null,
        IEnumerable<ISwitchableGesture>? extraGestures = null)
    {
        ExtraGestures = [.. extraGestures ?? []];
        Mouse = mouse;
        Scroll = scroll;
        WindowGrab = windowGrab;
        TwoHand = twoHand;
        MonitorThrow = monitorThrow;
        Volume = volume;
        Lock = lockSeq;
        CircleUndo = circleUndo;
        ShhhMute = shhhMute;
        HearNoEvil = hearNoEvil;
        VirtualObject = virtualObject;

        List<IHudStatusProvider> statusProviders =
        [
            mouse,
            scroll,
            windowGrab,
            twoHand,
            monitorThrow,
            volume,
            lockSeq,
            circleUndo,
            shhhMute,
            hearNoEvil,
            .. ExtraGestures.OfType<IHudStatusProvider>()
        ];

        List<IGestureController> gestures =
        [
            twoHand,
            hearNoEvil,
            lockSeq,
            mouse,
            windowGrab,
            monitorThrow,
            volume,
            circleUndo,
            shhhMute,
            .. ExtraGestures,
            scroll
        ];

        if (virtualObject != null)
        {
            statusProviders.Add(virtualObject);
            gestures.Add(virtualObject);
        }

        StatusProviders = statusProviders.AsReadOnly();
        Gestures = gestures.AsReadOnly();

        // Some gestures unlock others for a few seconds. The connections are made here, so that no bundle can miss them.
        mouse.PointerActive += scroll.Detector.NotifyPointerActive;
        windowGrab.OnFistReleased += twoHand.Detector.NotifyFistReleased;
    }

    /// <inheritdoc/>
    public IEnumerator<IHudStatusProvider> GetEnumerator() => StatusProviders.GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

