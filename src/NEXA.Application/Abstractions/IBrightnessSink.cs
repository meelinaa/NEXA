namespace NEXA.Application.Abstractions;

/// <summary>
/// Sets the brightness of the screens. Screens can react slowly, so nothing here may wait for them.
/// </summary>
public interface IBrightnessSink
{
    /// <summary>
    /// Gets the brightness that was read or set last, in percent, or <c>null</c> if no screen supports it.
    /// </summary>
    int? Brightness { get; }

    /// <summary>
    /// Sets the brightness of all screens that support it. It returns at once. If several values follow quickly,
    /// only the last one is sent.
    /// </summary>
    /// <param name="percent">The brightness from 0 to 100 percent.</param>
    void SetBrightness(int percent);
}
