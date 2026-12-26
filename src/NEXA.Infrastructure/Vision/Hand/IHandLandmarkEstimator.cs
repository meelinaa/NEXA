using System;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Hand;

/// <summary>
/// Finds the landmarks of a single hand.
/// </summary>
internal interface IHandLandmarkEstimator : IDisposable
{
    /// <summary>
    /// Finds the landmarks.
    /// </summary>
    /// <param name="frame">The camera image (BGR).</param>
    /// <param name="palm">The palm. It defines the part of the image that is examined.</param>
    /// <returns>The landmarks, or <c>null</c> if there is no hand in this part of the image.</returns>
    HandLandmarkResult? Estimate(Mat frame, PalmDetectionResult palm);

    /// <summary>
    /// Runs the model once, so that the first real frame is not slowed down.
    /// </summary>
    void WarmUp();
}
