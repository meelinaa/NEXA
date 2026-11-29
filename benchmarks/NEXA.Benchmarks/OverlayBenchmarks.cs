using BenchmarkDotNet.Attributes;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Benchmarks;

/// <summary>
/// Compares two ways to draw a semi-transparent box with the size of the HUD.
/// </summary>
[MemoryDiagnoser]
public class OverlayBenchmarks
{
    private static readonly Rect Area = new(10, 10, 390, 256);
    private static readonly Scalar Color = new(10, 10, 15);

    private Mat _frame = null!;

    [GlobalSetup]
    public void Setup()
    {
        _frame = new Mat(720, 1280, MatType.CV_8UC3, new Scalar(90, 120, 150));
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _frame.Dispose();
    }

    /// <summary>
    /// The previous way: copies and blends the whole frame.
    /// </summary>
    [Benchmark(Baseline = true)]
    public void WholeFrame()
    {
        using Mat overlay = _frame.Clone();
        Cv2.Rectangle(overlay, Area, Color, -1);
        Cv2.AddWeighted(overlay, 0.7, _frame, 0.3, 0, _frame);
    }

    /// <summary>
    /// The current way: only changes the box.
    /// </summary>
    [Benchmark]
    public void OnlyTheBox()
    {
        TranslucentBox.Fill(_frame, Area, Color, 0.7);
    }
}
