using System;
using System.Collections.Generic;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.Scroll;

/// <summary>
/// State container tracking temporal position history, recoil protection, and physics momentum for swipe gestures.
/// <para>
/// <b>What it is:</b> The state machine memory model for <see cref="ScrollDetector"/>.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Maintains a sliding 250ms history queue of timestamped vertical palm coordinates.</description></item>
/// <item><description>Tracks hand recoil rest states to prevent accidental reverse-scroll triggers upon hand return.</description></item>
/// <item><description>Stores physical inertia velocity and accumulated sub-notch scroll deltas for smooth momentum coasting.</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Why it is used:</b> Encapsulates dynamic gesture metrics and physics tuning constants in a clean domain structure.
/// </para>
/// <para>
/// <b>Consequence:</b> Provides stable, jitter-free swipe evaluation across consecutive frames.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public class SwipeState(TimeProvider time)
{
    /// <summary>
    /// Sliding window queue of vertical palm positions (Y coordinate in pixels, time since the start of the detector).
    /// </summary>
    public Queue<(double Y, TimeSpan Time)> History { get; } = new();

    /// <summary>
    /// Measures the time since the most recent swipe.
    /// </summary>
    public GestureTimer SinceLastSwipe { get; } = new(time);

    /// <summary>
    /// Flag indicating that a swipe occurred and the detector is waiting for the hand to come to a rest before allowing a new swipe.
    /// </summary>
    public bool WaitingForRest { get; internal set; } = false;

    /// <summary>
    /// The current velocity of the hand in palm sizes per second (negative = up, positive = down).
    /// </summary>
    public double LastVelocity { get; internal set; } = 0.0;

    /// <summary>
    /// Current virtual physics momentum velocity (scroll units per frame). Decays over time via <see cref="MomentumDecay"/>.
    /// </summary>
    public double MomentumVelocity { get; internal set; } = 0.0;

    /// <summary>
    /// Accumulated fractional scroll delta waiting to reach full whole WHEEL_DELTA (120) units.
    /// </summary>
    public double AccumulatedDelta { get; internal set; } = 0.0;

    /// <summary>
    /// Measures the time since the last frame in which momentum decay and scroll ticks were processed.
    /// </summary>
    public GestureTimer SinceMomentumUpdate { get; } = new(time);

    /// <summary>
    /// Duration of the sliding history sample window (250 milliseconds).
    /// </summary>
    public static readonly TimeSpan WindowSize = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Hard minimum cooldown interval (350 milliseconds) immediately following a detected swipe.
    /// </summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(350);

    /// <summary>
    /// A swipe must be longer than this, in palm sizes.
    /// </summary>
    public const double MinDistance = 0.25;

    /// <summary>
    /// A swipe must be faster than this, in palm sizes per second.
    /// </summary>
    public const double MinSpeed = 1.6;

    /// <summary>
    /// A swipe that is faster than the minimum by this much scrolls at full speed, in palm sizes per second.
    /// </summary>
    public const double SpeedRange = 5.0;

    /// <summary>
    /// After a swipe, the hand must become slower than this before the next one, in palm sizes per second.
    /// </summary>
    public const double RestSpeedThreshold = 0.4;

    /// <summary>
    /// Exponential friction decay multiplier applied per 16ms tick (0.91) to simulate natural touchpad inertia.
    /// </summary>
    public const double MomentumDecay = 0.91;

    /// <summary>
    /// Minimum momentum velocity cutoff below which virtual coasting stops completely.
    /// </summary>
    public const double MinMomentumVelocity = 3.0;

    /// <summary>
    /// Indicates whether the swipe detector is currently in refractory cooldown.
    /// </summary>
    public bool InCooldown => SinceLastSwipe.IsWithin(Cooldown);

    /// <summary>
    /// Indicates whether inertial momentum coasting is actively generating scroll ticks.
    /// </summary>
    public bool HasActiveMomentum => Math.Abs(MomentumVelocity) >= MinMomentumVelocity;

    /// <summary>
    /// Indicates whether a swipe interaction or momentum coasting is currently active.
    /// </summary>
    public bool IsSwiping => WaitingForRest || InCooldown || HasActiveMomentum;
}
