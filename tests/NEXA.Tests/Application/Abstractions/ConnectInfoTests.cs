using NEXA.Application.Abstractions;
using Xunit;

namespace NEXA.Tests.Application.Abstractions;

/// <summary>
/// Unit tests for <see cref="ConnectInfo"/>.
/// </summary>
public class ConnectInfoTests
{
    // Records normally contain all their values in this text, and log messages use it.
    [Fact]
    public void Text_DoesNotContainTheAccessCode()
    {
        ConnectInfo info = new("https://192.168.1.2:50000/#secret", "0123456789ABCDEF");

        Assert.DoesNotContain("secret", info.ToString());
        Assert.DoesNotContain("secret", $"{info}");
    }
}
