using NEXA.Domain.Abstractions;

namespace NEXA.Application.Abstractions;

/// <summary>
/// A gesture that shares the hands with other gestures, so only one of them may act at a time.
/// <para>
/// A gesture only contains its own logic. The gesture coordinator decides when it may run and tells it when it has to stop.
/// </para>
/// </summary>
public interface IGestureController
{
    /// <summary>
    /// Gets the unique name of the gesture.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    bool Enabled { get; set; }

    /// <summary>
    /// Gets the priority, which decides whether this gesture may interrupt another one. It can change while the gesture is running.
    /// </summary>
    GesturePriority Priority { get; }

    /// <summary>
    /// Gets a value indicating whether the gesture is in progress, so that other gestures have to wait.
    /// </summary>
    bool IsEngaged { get; }

    /// <summary>
    /// Gets a value indicating whether the gesture also runs while NEXA sleeps. Only functions that do not react to
    /// the hands use this, for example locking the PC when nobody is there.
    /// </summary>
    bool WorksWhileAsleep => false;

    /// <summary>
    /// Updates the gesture for the current frame and performs its action when it is complete.
    /// </summary>
    /// <param name="context">The hands and the face in the current frame.</param>
    void Process(FrameContext context);

    /// <summary>
    /// Draws the feedback of the gesture onto the current frame.
    /// </summary>
    /// <param name="context">The current frame.</param>
    void Render(FrameContext context);

    /// <summary>
    /// Discards everything that is in progress, because another gesture is active or this one is switched off.
    /// Otherwise, the gesture would later continue with outdated values. Cooldowns keep running.
    /// This method can be called on every frame.
    /// </summary>
    void Suspend();
}
