using System.Collections.Generic;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Application.Abstractions;

/// <summary>
/// The hands and the face that were recognized in a frame.
/// </summary>
/// <param name="Hands">The visible hands. The primary hand comes first.</param>
/// <param name="Face">The largest face, or <c>null</c> if there is none.</param>
public readonly record struct VisionResult(List<TrackedHand> Hands, TrackedFace? Face);
