using System.Collections.Generic;
using System.Threading.Tasks;
using NEXA.Application.Abstractions;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision;

/// <summary>
/// Recognizes the hands and the face at the same time. The two trackers only share the frame, which they do not change.
/// </summary>
/// <param name="handTracker">Recognizes and follows the hands.</param>
/// <param name="faceTracker">Recognizes the face.</param>
public sealed class ParallelVisionPipeline(HandTracker handTracker, FaceTracker faceTracker) : IVisionPipeline
{
    /// <inheritdoc/>
    public bool SmoothingEnabled
    {
        get => handTracker.SmoothingEnabled;
        set => handTracker.SmoothingEnabled = value;
    }

    /// <inheritdoc/>
    public VisionResult Process(Mat frame)
    {
        List<TrackedHand> hands = [];
        TrackedFace? face = null;

        // Invoke always waits for both, even if one of them fails. Otherwise, the next frame could be written
        // into the image while the other tracker is still reading it.
        Parallel.Invoke(
            () => hands = handTracker.ProcessFrame(frame),
            () => face = faceTracker.ProcessFrame(frame));

        return new VisionResult(hands, face);
    }

    /// <inheritdoc/>
    public void WarmUp()
    {
        Parallel.Invoke(handTracker.WarmUp, faceTracker.WarmUp);
    }
}
