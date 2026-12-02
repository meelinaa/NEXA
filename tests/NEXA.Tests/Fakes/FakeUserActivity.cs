using System;
using NEXA.Application.Abstractions;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Pretends that the mouse and the keyboard have not been used for the given time.
/// </summary>
public sealed class FakeUserActivity : IUserActivity
{
    /// <inheritdoc />
    public TimeSpan IdleTime { get; set; } = TimeSpan.FromHours(1);
}
