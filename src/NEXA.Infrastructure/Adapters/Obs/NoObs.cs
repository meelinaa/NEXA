using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Adapters.Obs;

/// <summary>
/// Stands in for OBS while it is not set up. Every scene change is dropped.
/// </summary>
public sealed class NoObs : ISceneSwitcher
{
    /// <inheritdoc />
    public bool IsConnected => false;

    /// <inheritdoc />
    public bool IsSetUp => false;

    /// <inheritdoc />
    public void ShowScene(string sceneName)
    {
    }
}
