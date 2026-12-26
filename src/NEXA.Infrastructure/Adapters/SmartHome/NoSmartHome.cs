using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Adapters.SmartHome;

/// <summary>
/// Stands in for the smart home while no MQTT server is set up. Every command is dropped.
/// </summary>
public sealed class NoSmartHome : ISmartHomeSink
{
    /// <inheritdoc />
    public bool IsConnected => false;

    /// <inheritdoc />
    public bool IsSetUp => false;

    /// <inheritdoc />
    public void SetLight(bool switchOn)
    {
    }

    /// <inheritdoc />
    public void SetBrightness(int percent)
    {
    }
}
