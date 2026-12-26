using System;
using System.Linq;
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
/// <param name="wake">Optional wake gesture.</param>
/// <param name="profiles">Optional profiles for single programs.</param>
/// <param name="desktop">Optional feedback on the desktop.</param>
/// <param name="practice">Optional practice of the gestures.</param>
/// <param name="switches">Optional functions with their overview on the key 0.</param>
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
    PracticeCoach? practice = null,
    FunctionSwitches? switches = null)
{
    /// <summary>
    /// The last line of the HUD, so that the overview of all gestures can be found.
    /// </summary>
    public const string OverviewHint = "Press 0 for all gestures";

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
        hudRenderer.Render(frame, _frameRate.Update(), context.TrackedHands.Count, vision.SmoothingEnabled,
            controllers.Where(IsShownInHud), profiles?.Current.App, switches == null ? null : OverviewHint);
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

        if (switches?.ShowsOverview == true)
        {
            FunctionOverviewRenderer.Render(frame, switches.GetOverview(), FunctionSwitches.Actions);
        }

        // Last, so that nothing covers this message
        if (emergencyStop.IsActive)
        {
            EmergencyStopRenderer.Render(frame);
        }
    }

    /// <summary>
    /// Returns whether a status line belongs into the HUD. Only functions that are on are shown, so that the HUD stays
    /// short. The overview on the key 0 shows all of them.
    /// </summary>
    /// <param name="provider">The function with its status line.</param>
    /// <returns><c>true</c> if the line is shown.</returns>
    internal static bool IsShownInHud(IHudStatusProvider provider)
    {
        return provider is not IGestureController { Enabled: false };
    }
}
