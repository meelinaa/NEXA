using System;
using System.Collections.Generic;
using Microsoft.ML.OnnxRuntime;
using NEXA.Application.Configuration;
using NEXA.Domain.Tracking.Detection;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Detection;

/// <summary>
/// Stage 1 Object Detector based on the Google MediaPipe BlazePalm architecture running via ONNX Runtime.
/// <para>
/// <b>What it is:</b> A Single-Shot Detector (SSD) neural network optimized for mobile and real-time palm detection.
/// </para>
/// <para>
/// <b>What it does:</b> Takes a raw camera frame, performs aspect-ratio preserving letterbox scaling to 192x192 pixels,
/// runs ONNX neural network inference, and delegates anchor decoding and Non-Maximum Suppression to <see cref="PalmBoxDecoder"/>.
/// </para>
/// </summary>
public class PalmDetector : IDisposable
{
    private readonly OnnxModel _model;
    private readonly float[][] _anchors;
    private readonly float _scoreThreshold;
    private readonly float _nmsThreshold;

    private const int InputWidth = 192;
    private const int InputHeight = 192;

    // Reused for every frame
    private readonly Mat _resizedMat = new();
    private readonly Mat _paddedMat = new();
    private readonly Mat _rgbMat = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="PalmDetector"/> class, loading the ONNX model and generating anchor boxes.
    /// </summary>
    /// <param name="modelPath">The file path to the palm_detection.onnx model.</param>
    /// <param name="scoreThreshold">Minimum confidence score required for candidate boxes (default: 0.6f).</param>
    /// <param name="nmsThreshold">IoU threshold used during Non-Maximum Suppression to remove duplicates (default: 0.3f).</param>
    /// <param name="options">Optional inference settings. The defaults are used if none are given.</param>
    public PalmDetector(string modelPath, float scoreThreshold = 0.6f, float nmsThreshold = 0.3f, TrackingOptions? options = null)
    {
        _scoreThreshold = scoreThreshold;
        _nmsThreshold = nmsThreshold;

        _model = new OnnxModel(modelPath, "input_1", [1, InputHeight, InputWidth, 3], options);
        _anchors = PalmAnchorGenerator.GenerateAnchors();
    }

    /// <summary>
    /// Detects all visible hands/palms in the given input image frame.
    /// </summary>
    /// <param name="image">The original camera frame (BGR Mat).</param>
    /// <returns>A list of detected palms with bounding boxes, keypoints, and confidence scores mapped to the original image dimensions.</returns>
    public List<PalmDetectionResult> Detect(Mat image)
    {
        int origW = image.Width;
        int origH = image.Height;

        // 1. Calculate uniform scale ratio to preserve aspect ratio without distortion
        float ratio = Math.Min((float)InputWidth / origW, (float)InputHeight / origH);
        int targetW = Math.Max(1, (int)Math.Round(origW * ratio)); // Can be 0 if the image is extremely narrow
        int targetH = Math.Max(1, (int)Math.Round(origH * ratio));

        // 2. Compute symmetric black border padding (Letterbox)
        int padW = InputWidth - targetW;
        int padH = InputHeight - targetH;
        int padLeft = padW / 2;
        int padTop = padH / 2;
        int padRight = padW - padLeft;
        int padBottom = padH - padTop;

        Cv2.Resize(image, _resizedMat, new Size(targetW, targetH));
        Cv2.CopyMakeBorder(_resizedMat, _paddedMat, padTop, padBottom, padLeft, padRight, BorderTypes.Constant, Scalar.All(0));
        Cv2.CvtColor(_paddedMat, _rgbMat, ColorConversionCodes.BGR2RGB);

        // 3. Fill the model input [Batch=1, Height=192, Width=192, Channels=3]
        ImageTensorWriter.WriteHwc(_rgbMat, _model.InputBuffer);

        // 4. Execute ONNX inference
        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _model.Run();
        ReadOnlySpan<float> boxData = OnnxModel.GetOutput(outputs, "Identity");
        ReadOnlySpan<float> scoreData = OnnxModel.GetOutput(outputs, "Identity_1");

        // 5. Decode anchor boxes and evaluate classification confidence via PalmBoxDecoder
        float padBiasX = padLeft / ratio;
        float padBiasY = padTop / ratio;
        float scale = Math.Max(origW, origH);

        return PalmBoxDecoder.Decode(
            boxData,
            scoreData,
            _anchors,
            _scoreThreshold,
            _nmsThreshold,
            scale,
            padBiasX,
            padBiasY,
            InputWidth,
            InputHeight);
    }

    /// <summary>
    /// Runs the model once, so that the first real frame is not slowed down.
    /// </summary>
    public void WarmUp()
    {
        _model.WarmUp();
    }

    /// <summary>
    /// Releases the model and the reusable image buffers.
    /// </summary>
    public void Dispose()
    {
        _resizedMat.Dispose();
        _paddedMat.Dispose();
        _rgbMat.Dispose();
        _model.Dispose();
        GC.SuppressFinalize(this);
    }
}
