using System;
using System.Collections.Generic;
using System.IO;
using NEXA.Infrastructure.Functions;
using Xunit;

namespace NEXA.Tests.Infrastructure.Functions;

/// <summary>
/// Tests the file in which NEXA remembers the switched functions. Every test uses its own folder, never the profile of
/// the user.
/// </summary>
public sealed class JsonFunctionSwitchStoreTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nexa-functions-");

    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    [Fact]
    public void SavedSwitches_AreReadAgain_SortedByName()
    {
        string path = Path.Combine(_folder.FullName, "sub", "functions.json");
        JsonFunctionSwitchStore store = new(path);

        store.Save(new Dictionary<string, bool> { ["Volume"] = false, ["Mouse"] = true });

        Assert.Equal(new Dictionary<string, bool> { ["Mouse"] = true, ["Volume"] = false }, new JsonFunctionSwitchStore(path).Load());
        Assert.True(File.ReadAllText(path).IndexOf("Mouse", StringComparison.Ordinal) < File.ReadAllText(path).IndexOf("Volume", StringComparison.Ordinal));
    }

    // Without a file, NEXA starts with the basic functions. A damaged file counts as the first start, too.
    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("[ true, false ]")]
    public void AMissingOrDamagedFile_IsTheFirstStart(string? content)
    {
        string path = Path.Combine(_folder.FullName, "functions.json");
        if (content != null)
        {
            File.WriteAllText(path, content);
        }

        Assert.Empty(new JsonFunctionSwitchStore(path).Load());
    }

    [Fact]
    public void TheDefaultFile_IsInTheLocalAppData()
    {
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "functions.json");

        Assert.Equal(expected, new JsonFunctionSwitchStore().FilePath);
    }
}
