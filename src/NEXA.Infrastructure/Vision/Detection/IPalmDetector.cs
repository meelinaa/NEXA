using System;
using System.Collections.Generic;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Detection;

/// <summary>
/// Searches the whole image for palms.
/// </summary>
internal interface IPalmDetector : IDisposable
{
    /// <summary>
    /// Searches for palms.
    /// </summary>
    /// <param name="image">The camera image (BGR).</param>
    /// <returns>All palms that were found.</returns>
    List<PalmDetectionResult> Detect(Mat image);

    /// <summary>
    /// Runs the model once, so that the first real frame is not slowed down.
    /// </summary>
    void WarmUp();
}
