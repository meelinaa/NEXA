using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using NEXA.Application.Configuration;
using Serilog;

namespace NEXA.Infrastructure.Vision.Onnx;

/// <summary>
/// Loads an ONNX model, owns its reusable input tensor and runs the inference.
/// <para>
/// <b>Why it exists:</b> NEXA runs four models on every frame. They all need the same session settings,
/// so these settings live in one place.
/// </para>
/// </summary>
internal sealed class OnnxModel : IDisposable
{
    private const string AllowSpinningKey = "session.intra_op.allow_spinning";
    private const string DirectMlProvider = "DmlExecutionProvider";

    private static readonly ILogger Logger = Log.ForContext<OnnxModel>();

    private readonly string _name;
    private readonly InferenceSession _session;
    private readonly DenseTensor<float> _input;
    private readonly NamedOnnxValue[] _inputs;

    /// <summary>
    /// Initializes a new instance of the <see cref="OnnxModel"/> class.
    /// </summary>
    /// <param name="modelPath">File path to the ONNX model.</param>
    /// <param name="inputName">Name of the model input.</param>
    /// <param name="inputShape">Shape of the model input.</param>
    /// <param name="options">Optional inference settings. The defaults are used if none are given.</param>
    public OnnxModel(string modelPath, string inputName, int[] inputShape, TrackingOptions? options = null)
    {
        _name = Path.GetFileName(modelPath);
        _input = new DenseTensor<float>(inputShape);
        _inputs = [NamedOnnxValue.CreateFromTensor(inputName, _input)];
        _session = CreateSession(modelPath, options ?? new TrackingOptions());
    }

    /// <summary>
    /// Gets the input values. Fill them before calling <see cref="Run"/>.
    /// </summary>
    public Span<float> InputBuffer => _input.Buffer.Span;

    /// <summary>
    /// Runs the model with the current input values.
    /// </summary>
    /// <returns>The model outputs. Dispose them after reading, because they own native memory.</returns>
    public IDisposableReadOnlyCollection<DisposableNamedOnnxValue> Run()
    {
        return _session.Run(_inputs);
    }

    /// <summary>
    /// Returns the values of a named model output without copying them.
    /// </summary>
    /// <param name="outputs">The result of <see cref="Run"/>. The returned values are only valid until it is disposed.</param>
    /// <param name="name">Name of the output.</param>
    /// <returns>The output values.</returns>
    /// <exception cref="InvalidOperationException">The model has no such output.</exception>
    public static ReadOnlySpan<float> GetOutput(IEnumerable<DisposableNamedOnnxValue> outputs, string name)
    {
        foreach (DisposableNamedOnnxValue output in outputs)
        {
            if (output.Name == name && output.Value is DenseTensor<float> tensor)
            {
                return tensor.Buffer.Span;
            }
        }

        throw new InvalidOperationException($"The model has no output named '{name}'.");
    }

    /// <summary>
    /// Runs the model once, so that the first real frame is not slowed down by one-time initialization.
    /// </summary>
    public void WarmUp()
    {
        try
        {
            using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = Run();
        }
        catch (OnnxRuntimeException ex)
        {
            Logger.Warning(ex, "Warm-up of {Model} failed", _name);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _session.Dispose();
    }

    private static InferenceSession CreateSession(string modelPath, TrackingOptions options)
    {
        // "using" keeps the options alive until the native session exists. Without it, the garbage collector can free
        // them too early once .NET has optimized this method. The native code then reads freed memory, which can crash
        // the whole process with an access violation (0xC0000005).
        using SessionOptions sessionOptions = new()
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            IntraOpNumThreads = options.IntraOpThreads
        };
        sessionOptions.AddSessionConfigEntry(AllowSpinningKey, options.AllowThreadSpinning ? "1" : "0");

        bool usesDirectMl = options.EnableGpuAcceleration && TryEnableDirectMl(sessionOptions);

        InferenceSession session = new(modelPath, sessionOptions);
        Logger.Information(
            "Loaded {Model} on {Provider} (threads: {Threads}, spinning: {Spinning})",
            Path.GetFileName(modelPath),
            usesDirectMl ? "DirectML" : "CPU",
            options.IntraOpThreads == 0 ? "default" : options.IntraOpThreads.ToString(CultureInfo.InvariantCulture),
            options.AllowThreadSpinning);

        return session;
    }

    private static bool TryEnableDirectMl(SessionOptions sessionOptions)
    {
        if (!OrtEnv.Instance().GetAvailableProviders().Contains(DirectMlProvider))
        {
            Logger.Warning("GPU acceleration is enabled, but this ONNX Runtime package does not include DirectML. Using the CPU instead.");
            return false;
        }

        try
        {
            // DirectML does not support memory patterns.
            sessionOptions.EnableMemoryPattern = false;
            sessionOptions.AppendExecutionProvider_DML(0);
            return true;
        }
        catch (OnnxRuntimeException ex)
        {
            Logger.Warning(ex, "DirectML could not be enabled. Using the CPU instead.");
            return false;
        }
    }
}
