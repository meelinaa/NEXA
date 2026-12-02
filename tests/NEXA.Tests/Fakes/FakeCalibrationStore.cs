using System.Collections.Generic;
using NEXA.Application.Abstractions;
using NEXA.Domain.Calibration;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Keeps the calibration in memory instead of the folders of the user.
/// </summary>
public sealed class FakeCalibrationStore : ICalibrationStore
{
    /// <summary>Gets every result that was saved.</summary>
    public List<CalibrationResult> Saved { get; } = [];

    /// <summary>Gets or sets the result that is loaded.</summary>
    public CalibrationResult? Stored { get; set; }

    /// <inheritdoc />
    public CalibrationResult? Load() => Stored;

    /// <inheritdoc />
    public void Save(CalibrationResult result)
    {
        Saved.Add(result);
        Stored = result;
    }
}
