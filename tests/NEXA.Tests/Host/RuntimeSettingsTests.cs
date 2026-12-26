using System;
using System.IO;
using System.Text.Json;
using Xunit;

namespace NEXA.Tests.Host;

/// <summary>
/// Checks the settings that .NET reads when NEXA starts.
/// </summary>
public class RuntimeSettingsTests
{
    // Otherwise, numbers and dates would depend on the region of Windows, although all texts are in English.
    [Fact]
    public void TheRegionOfWindows_IsIgnored()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "NEXA.runtimeconfig.json");
        using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(path));

        JsonElement properties = settings.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");
        Assert.True(properties.GetProperty("System.Globalization.Invariant").GetBoolean());
    }
}
