using System;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Application.Profiles;
using NEXA.Domain.Gestures.Wake;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Engine;

/// <summary>
/// Draws everything that is shown on top of the camera image.
/// </summary>
/// <param name="gestures">Draws the feedback of the gestures.</param>
/// <param name="controllers">All gestures, for their status lines in the HUD.</param>
/// <param name="vision">The recognition, for showing whether the smoothing is on.</param>
/// <param name="emergencyStop">Whether all gestures are stopped.</param>
/// <param name="handRenderer">Draws the hands.</param>
/// <param name="faceRenderer">Draws the face.</param>
/// <param name="hudRenderer">Draws the HUD.</param>
/// <param name="time">The source of the time.</param>
public sealed class OverlayRenderer(
    GestureCoordinator gestures,
    NexaControllerBundle controllers,
    IVisionPipeline vision,
    EmergencyStop emergencyStop,
    HandMeshRenderer handRenderer,
    FaceMeshRenderer faceRenderer,
    HudRenderer hudRenderer,
    TimeProvider time,
    WakeDetector? wake = null,
    ProfileSelector? profiles = null,
    DesktopFeedback? desktop = null,
    PracticeCoach? practice = null)
{
    private readonly FrameRateCounter _frameRate = new(time);

    /// <summary>
    /// Draws the overlays onto the frame.
    /// </summary>
    /// <param name="context">The frame with the recognized hands and the face.</param>
    public void Render(FrameContext context)
    {
        Mat frame = context.Frame;

        faceRenderer.Render(frame, context.PrimaryFace);
        handRenderer.Render(frame, context.TrackedHands);
        gestures.Render(context);
        hudRenderer.Render(frame, _frameRate.Update(), context.TrackedHands.Count, vision.SmoothingEnabled, controllers, profiles?.Current.App);
        desktop?.Update();

        // The practice checks the gestures after they ran in this frame, and shows its hint at the bottom
        practice?.Update(context);
        practice?.Render(frame);

        if (wake != null)
        {
            WakeRenderer.Render(frame, wake);
        }

        if (vision.Status is { } status)
        {
            StatusBadge.Render(frame, status);
        }

        // Last, so that nothing covers this message
        if (emergencyStop.IsActive)
        {
            EmergencyStopRenderer.Render(frame);
        }
    }
}
