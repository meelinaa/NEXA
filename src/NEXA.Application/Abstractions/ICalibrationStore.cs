using NEXA.Domain.Calibration;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Keeps the result of the calibration for the next start, separately from <c>appsettings.json</c>.
/// </summary>
public interface ICalibrationStore
{
    /// <summary>
    /// Reads the saved result.
    /// </summary>
    /// <returns>The result, or <c>null</c> if there is none or it cannot be read.</returns>
    CalibrationResult? Load();

    /// <summary>
    /// Saves the result.
    /// </summary>
    /// <param name="result">The result.</param>
    void Save(CalibrationResult result);
}
