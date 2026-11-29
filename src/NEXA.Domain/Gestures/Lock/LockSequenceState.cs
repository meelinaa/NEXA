using System;
using System.Numerics;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.Lock;

/// <summary>
/// State container tracking the multi-stage security sequence (Open -> Fist -> Open -> Fist), inter-step transition stopwatches, and cooldown timestamps.
/// <para>
/// <b>What it is:</b> State machine holding current milestone, transition timeout stopwatches, consecutive frame debounce counters, and cooldown tracking.
/// </para>
/// </summary>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Maintains the active <see cref="CurrentStep"/> (1 through 4).</description></item>
/// <item><description>Enforces a strict <see cref="StepTimeoutSeconds"/> (0.80s) maximum window for each posture transition.</description></item>
/// <item><description>Tracks consecutive frame debouncing counters for posture stability.</description></item>
/// <item><description>Enforces a 3.0s cooldown following an executed PC lock.</description></item>
/// </list>
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public class LockSequenceState(TimeProvider time)
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The current milestone step in the 4-stage sequence.
    /// </summary>
    public LockSequenceStep CurrentStep { get; internal set; } = LockSequenceStep.Idle;

    /// <summary>
    /// Measures the time since the most recent step transition.
    /// </summary>
    public GestureTimer StepTimer { get; } = new(time);

    /// <summary>
    /// Maximum allowed time in seconds (0.80s) between successive posture changes before the state machine resets to <see cref="LockSequenceStep.Idle"/>.
    /// </summary>
    public double StepTimeoutSeconds { get; internal set; } = 0.80;

    /// <summary>
    /// Number of consecutive frames the current required posture has been maintained (for debouncing).
    /// </summary>
    public int ConsecutivePoseFrames { get; internal set; } = 0;

    /// <summary>
    /// Measures the time since the PC was last locked, for the 3.0-second cooldown and the AR feedback.
    /// </summary>
    public GestureTimer SinceLastLock { get; } = new(time);

    /// <summary>
    /// Indicates whether the lock sequence is currently in cooldown.
    /// </summary>
    public bool InCooldown => SinceLastLock.IsWithin(Cooldown);

    /// <summary>
    /// Normalized remaining time in the current step transition window from 1.0 (just transitioned) down to 0.0 (timed out).
    /// </summary>
    public double RemainingWindowProgress
    {
        get
        {
            if (CurrentStep == LockSequenceStep.Idle || !StepTimer.IsRunning)
                return 0.0;
            double elapsed = StepTimer.Elapsed.TotalSeconds;
            return Math.Clamp(1.0 - (elapsed / StepTimeoutSeconds), 0.0, 1.0);
        }
    }

    /// <summary>
    /// 2D camera coordinates of the hand when transitioning steps (for floating HUD feedback).
    /// </summary>
    public Vector2 LastHandPos { get; internal set; }

    /// <summary>
    /// Resets the sequence state machine back to <see cref="LockSequenceStep.Idle"/>.
    /// </summary>
    public void Reset()
    {
        CurrentStep = LockSequenceStep.Idle;
        StepTimer.Reset();
        ConsecutivePoseFrames = 0;
    }
}
