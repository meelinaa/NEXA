using NEXA.Domain.Practice;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Keeps the results of the practice on the PC of the user.
/// </summary>
public interface IPracticeStore
{
    /// <summary>
    /// Reads the saved results.
    /// </summary>
    /// <returns>The results, or empty results if there are none.</returns>
    PracticeResults Load();

    /// <summary>
    /// Saves the results.
    /// </summary>
    /// <param name="results">The results.</param>
    void Save(PracticeResults results);
}
