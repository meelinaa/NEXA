using System;
using System.Numerics;
using Microsoft.ML.OnnxRuntime;
using NEXA.Application.Configuration;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Face;

/// <summary>
/// Stage 2 Face Landmark Estimator model based on Google MediaPipe FaceMesh running via ONNX Runtime.
/// <para>
/// <b>What it is:</b> A high-precision deep learning regressor that estimates 468 3D facial landmarks from an isolated face crop.
/// </para>
/// <para>
/// <b>What it does:</b> Takes the detected face box from BlazeFace, aligns rotation according to eye angle, warps the patch to 192x192,
/// executes ONNX inference, and maps all 468 points back to full camera frame coordinates via inverse affine transformation.
/// </para>
/// </summary>
public class FaceLandmarkEstimator : IDisposable
{
    private readonly OnnxModel _model;
    private readonly float _confThreshold;
    private const int InputSize = 192;

    // Reused for every frame
    private readonly Mat _warpedMat = new();
    private readonly Mat _rgbMat = new();
    private readonly Mat _invRotMat = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="FaceLandmarkEstimator"/> class.
    /// </summary>
    /// <param name="modelPath">File path to face_mesh.onnx.</param>
    /// <param name="confThreshold">Minimum confidence score threshold (default: 0.5f).</param>
    /// <param name="options">Optional inference settings. The defaults are used if none are given.</param>
    public FaceLandmarkEstimator(string modelPath, float confThreshold = 0.5f, TrackingOptions? options = null)
    {
        _confThreshold = confThreshold;

        _model = new OnnxModel(modelPath, "input", [1, 3, InputSize, InputSize], options);
    }

    /// <summary>
    /// Estimates 468 facial landmark coordinates from the provided image and face detection result.
    /// </summary>
    /// <param name="image">The camera BGR frame.</param>
    /// <param name="face">The Stage 1 BlazeFace detection result.</param>
    /// <param name="confidence">Output detection confidence score.</param>
    /// <returns>An array of 468 2D landmark points in original image coordinates if successful; otherwise, <c>null</c>.</returns>
    public Vector2[]? Estimate(Mat image, BlazeFaceDetectionResult face, out float confidence)
    {
        confidence = 0f;
        if (image == null || image.Empty() || face == null)
            return null;

        // 1. Calculate face center, scale, and rotation angle from eye keypoints
        Point2f rightEye = face.Keypoints[0];
        Point2f leftEye = face.Keypoints[1];

        float deltaX = leftEye.X - rightEye.X;
        float deltaY = leftEye.Y - rightEye.Y;
        double angleRad = Math.Atan2(deltaY, deltaX);
        double angleDeg = angleRad * (180.0 / Math.PI);

        float centerX = (float)(face.Box.X + face.Box.Width / 2.0);
        float centerY = (float)(face.Box.Y + face.Box.Height / 2.0);

        // Enlarge crop to encompass forehead and chin
        float boxSize = (float)Math.Max(face.Box.Width, face.Box.Height) * 1.50f;
        if (boxSize < 10f)
            return null;

        // 2. Compute Affine Transformation Matrix to crop & rotate 192x192 patch
        Point2f center = new(centerX, centerY);
        using Mat rotMat = Cv2.GetRotationMatrix2D(center, angleDeg, InputSize / (double)boxSize);

        // Adjust translation so face center maps to center of 192x192 patch
        rotMat.Set(0, 2, rotMat.At<double>(0, 2) - centerX + InputSize / 2.0);
        rotMat.Set(1, 2, rotMat.At<double>(1, 2) - centerY + InputSize / 2.0);

        Cv2.WarpAffine(image, _warpedMat, rotMat, new Size(InputSize, InputSize), InterpolationFlags.Linear, BorderTypes.Constant, Scalar.All(0));
        Cv2.CvtColor(_warpedMat, _rgbMat, ColorConversionCodes.BGR2RGB);

        // 3. Fill the model input [1, 3, 192, 192]
        ImageTensorWriter.WriteChw(_rgbMat, _model.InputBuffer);

        // 4. Run ONNX Inference
        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _model.Run();
        ReadOnlySpan<float> rawLandmarks = OnnxModel.GetOutput(outputs, "landmarks");
        float score = OnnxModel.GetOutput(outputs, "score")[0];

        // The model returns a raw value. In a test with photos, it was above 8 for faces and below -7 for everything else.
        confidence = 1.0f / (1.0f + MathF.Exp(-score));
        if (confidence < _confThreshold || rawLandmarks.Length < 468 * 3)
            return null;

        // 5. Invert Affine Transform to unproject landmarks back to original camera pixel coordinates
        Cv2.InvertAffineTransform(rotMat, _invRotMat);

        double m00 = _invRotMat.At<double>(0, 0);
        double m01 = _invRotMat.At<double>(0, 1);
        double m02 = _invRotMat.At<double>(0, 2);
        double m10 = _invRotMat.At<double>(1, 0);
        double m11 = _invRotMat.At<double>(1, 1);
        double m12 = _invRotMat.At<double>(1, 2);

        Vector2[] landmarks = new Vector2[468];
        for (int i = 0; i < 468; i++)
        {
            float cropX = rawLandmarks[i * 3 + 0];
            float cropY = rawLandmarks[i * 3 + 1];

            float unwarpedX = (float)(m00 * cropX + m01 * cropY + m02);
            float unwarpedY = (float)(m10 * cropX + m11 * cropY + m12);

            landmarks[i] = new Vector2(unwarpedX, unwarpedY);
        }

        return landmarks;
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
        _warpedMat.Dispose();
        _rgbMat.Dispose();
        _invRotMat.Dispose();
        _model.Dispose();
        GC.SuppressFinalize(this);
    }
}
