using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NEXA.Application.Configuration;
using NEXA.Domain.Filter;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Face;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;
using Serilog;
using RectangleF = System.Drawing.RectangleF;

namespace NEXA.Infrastructure.Vision.Face;

/// <summary>
/// Two-stage deep-learning Face Tracker based on Google MediaPipe BlazeFace and FaceMesh running via ONNX Runtime.
/// <para>
/// <b>What it is:</b> 100% pure ONNX facial tracking engine providing sub-millisecond face bounding boxes and 468 3D landmark points.
/// </para>
/// </summary>
public class FaceTracker : IDisposable
{
    private static readonly ILogger Logger = Log.ForContext<FaceTracker>();

    private readonly GestureTimer _clock;
    private readonly BlazeFaceDetector? _blazeFaceDetector;
    private readonly FaceLandmarkEstimator? _landmarkEstimator;

    private readonly OneEuroFilter2D _boxPosFilter = new(30.0, 1.2, 0.005);
    private readonly OneEuroFilter2D _boxSizeFilter = new(30.0, 1.2, 0.005);
    private readonly OneEuroFilter2D[] _landmarkFilters = new OneEuroFilter2D[468];

    /// <summary>
    /// Gets or sets a value indicating whether face tracking is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="FaceTracker"/> class. Face tracking stays off if a model is missing.
    /// </summary>
    /// <param name="options">Optional model paths and inference settings. The defaults are used if none are given.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public FaceTracker(TrackingOptions? options = null, TimeProvider? time = null)
    {
        options ??= new TrackingOptions();
        _clock = new GestureTimer(time ?? TimeProvider.System);
        _clock.Restart();

        for (int i = 0; i < 468; i++)
        {
            _landmarkFilters[i] = new OneEuroFilter2D(30.0, 1.5, 0.007);
        }

        string? detectionModel = ModelFile.Find(options.FaceDetectionModelPath);
        string? meshModel = ModelFile.Find(options.FaceMeshModelPath);

        if (detectionModel == null || meshModel == null)
        {
            Logger.Warning(
                "Face tracking is off, because {Detection} or {Mesh} was not found",
                options.FaceDetectionModelPath,
                options.FaceMeshModelPath);
            return;
        }

        _blazeFaceDetector = new BlazeFaceDetector(detectionModel, scoreThreshold: 0.60f, nmsThreshold: 0.30f, options);
        _landmarkEstimator = new FaceLandmarkEstimator(meshModel, confThreshold: 0.50f, options);
    }

    private readonly TrackedFace _trackedFace = new();

    /// <summary>
    /// Analyzes the camera frame to detect human faces and regress all 468 landmark tracking points.
    /// </summary>
    /// <param name="frame">The camera BGR frame.</param>
    /// <returns>A <see cref="TrackedFace"/> instance if detected; otherwise, <c>null</c>.</returns>
    public TrackedFace? ProcessFrame(Mat frame)
    {
        if (!Enabled || frame == null || frame.Empty() || _blazeFaceDetector == null || _landmarkEstimator == null)
            return null;

        double timestamp = _clock.Elapsed.TotalSeconds;

        // 1. Stage 1: Detect face bounding boxes & orientation keypoints via BlazeFace SSD
        List<BlazeFaceDetectionResult> faceDetections = _blazeFaceDetector.Detect(frame);
        if (faceDetections.Count == 0)
            return null;

        // Select the primary (largest) face
        BlazeFaceDetectionResult primaryFace = faceDetections
            .OrderByDescending(f => f.Box.Width * f.Box.Height)
            .First();

        // 2. Stage 2: Regress 468 facial landmarks from the cropped/aligned face patch
        Vector2[]? rawLandmarks = _landmarkEstimator.Estimate(frame, primaryFace, out float confidence);
        if (rawLandmarks == null || rawLandmarks.Length < 468)
            return null;

        // 3. Apply Isotropic 2D OneEuroFilter smoothing in-place to all 468 landmark points
        for (int i = 0; i < 468; i++)
        {
            _trackedFace.Landmarks[i] = _landmarkFilters[i].Filter(rawLandmarks[i], timestamp);
        }

        // 4. Smooth the Head Bounding Box
        Rect2d rawBox = primaryFace.Box;
        Vector2 smoothedPos = _boxPosFilter.Filter(new Vector2((float)rawBox.X, (float)rawBox.Y), timestamp);
        Vector2 smoothedSize = _boxSizeFilter.Filter(new Vector2((float)rawBox.Width, (float)rawBox.Height), timestamp);
        RectangleF smoothedBox = new(smoothedPos.X, smoothedPos.Y, smoothedSize.X, smoothedSize.Y);

        // 5. Derive Anatomical Keypoints from 468-point MediaPipe Index Standard
        // Top Lip: 0, Bottom Lip: 17
        Vector2 topLip = _trackedFace.Landmarks[0];
        Vector2 bottomLip = _trackedFace.Landmarks[17];
        Vector2 mouthCenter = (topLip + bottomLip) / 2.0f;

        // Mouth Corners: Right: 61, Left: 291
        Vector2 rightCorner = _trackedFace.Landmarks[61];
        Vector2 leftCorner = _trackedFace.Landmarks[291];
        double mouthWidth = Vector2.Distance(leftCorner, rightCorner);
        float mouthRadius = (float)Math.Max(35.0, mouthWidth * 0.70);

        Vector2 leftEar = _trackedFace.Landmarks[454];   // Left ear tragion / head side
        Vector2 rightEar = _trackedFace.Landmarks[234];  // Right ear tragion / head side
        double earDist = Vector2.Distance(leftEar, rightEar);
        float earRadius = (float)Math.Max(50.0, earDist * 0.35);

        _trackedFace.BoundingBox = smoothedBox;
        _trackedFace.MouthCenter = mouthCenter;
        _trackedFace.MouthRadius = mouthRadius;
        _trackedFace.LeftEar = leftEar;
        _trackedFace.RightEar = rightEar;
        _trackedFace.EarRadius = earRadius;
        _trackedFace.Confidence = confidence;

        return _trackedFace;
    }

    /// <summary>
    /// Runs both face models once, so that the first real frame is not slowed down.
    /// </summary>
    public void WarmUp()
    {
        _blazeFaceDetector?.WarmUp();
        _landmarkEstimator?.WarmUp();
    }

    /// <summary>
    /// Disposes ONNX detector and estimator resources.
    /// </summary>
    public void Dispose()
    {
        _blazeFaceDetector?.Dispose();
        _landmarkEstimator?.Dispose();
        GC.SuppressFinalize(this);
    }
}
