using NEXA.Application.Abstractions;
using NEXA.Domain.Practice;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Keeps the results of the practice in memory instead of the folders of the user.
/// </summary>
public sealed class FakePracticeStore : IPracticeStore
{
    /// <summary>Gets or sets the saved results.</summary>
    public PracticeResults Results { get; set; } = PracticeResults.Empty();

    /// <summary>Gets how often the results were saved.</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public PracticeResults Load() => Results;

    /// <inheritdoc />
    public void Save(PracticeResults results)
    {
        Results = results;
        SaveCount++;
    }
}
