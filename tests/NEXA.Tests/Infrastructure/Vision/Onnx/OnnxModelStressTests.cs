using System;
using System.IO;
using System.Threading;
using Microsoft.ML.OnnxRuntime;
using NEXA.Infrastructure.Vision.Onnx;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Onnx;

/// <summary>
/// Tests in this collection run alone, so that they do not slow down or disturb other tests.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NonParallelTests
{
    /// <summary>The name of the collection.</summary>
    public const string Name = "Non-parallel";
}

/// <summary>
/// Stress test for loading ONNX models.
/// </summary>
[Collection(NonParallelTests.Name)]
public class OnnxModelStressTests
{
    // Without "using", the garbage collector could free the session options while the native code still used them.
    // This crashed the whole process, so this test does not fail normally. Instead, the test run is aborted.
    //
    // Four things make the crash happen reliably. Without any of them, this test would not find the bug:
    // 1. Release mode, as in the CI. In Debug mode, .NET does not optimize the method.
    // 2. Many loads, because the variable only stops protecting the options once .NET has optimized the method.
    // 3. Frequent garbage collections, with short breaks. Without breaks, the crash did not occur.
    // 4. New options on another thread, which overwrite the freed memory.
    [Fact]
    public void LoadingAModelManyTimes_DoesNotCrashTheProcess()
    {
        string path = ModelFile.FindRequired(Path.Combine("models", "handpose_estimation.onnx"));
        using CancellationTokenSource stop = new();
        Thread[] helpers =
        [
            new(() => Repeat(CollectGarbage, stop.Token)),
            new(() => Repeat(ReuseFreedMemory, stop.Token))
        ];
        Array.ForEach(helpers, helper => helper.Start());

        try
        {
            for (int i = 0; i < 250; i++)
            {
                using OnnxModel model = new(path, "input_1", [1, 224, 224, 3]);
            }
        }
        finally
        {
            stop.Cancel();
            Array.ForEach(helpers, helper => helper.Join());
        }
    }

    private static void Repeat(Action action, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            action();
        }
    }

    private static void CollectGarbage()
    {
        GC.Collect(0);
        GC.WaitForPendingFinalizers();
        Thread.Sleep(5);
    }

    private static void ReuseFreedMemory()
    {
        using SessionOptions options = new();
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
    }
}
