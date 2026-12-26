using System.Collections.Generic;
using NEXA.Application.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Remembers the brightness instead of changing the real screens.
/// </summary>
public sealed class FakeBrightnessSink : IBrightnessSink
{
    /// <inheritdoc />
    public int? Brightness { get; set; } = 50;

    /// <summary>Gets every value that was set.</summary>
    public List<int> Values { get; } = [];

    /// <inheritdoc />
    public void SetBrightness(int percent)
    {
        Values.Add(percent);
        Brightness = percent;
    }
}
