namespace NEXA.Domain.Abstractions;

/// <summary>
/// A gesture that shares the hands with other gestures, so only one of them may act at a time.
/// <para>
/// A gesture only contains its own logic. The gesture coordinator decides when it may run and tells it when it has to stop.
/// </para>
/// </summary>
public interface IGestureController : IFrameProcessor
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
    /// Discards everything that is in progress, because another gesture is active or this one is switched off.
    /// Otherwise, the gesture would later continue with outdated values. Cooldowns keep running.
    /// This method can be called on every frame.
    /// </summary>
    void Suspend();
}
