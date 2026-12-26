using NEXA.Application.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Pretends that the given program is in front. The tests never depend on the real window in front.
/// </summary>
public sealed class FakeForegroundApp : IForegroundApp
{
    /// <inheritdoc />
    public string? ProcessName { get; set; }
}
