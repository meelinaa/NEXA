using System;
using System.IO;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Presentation.Gestures.Custom;
using NEXA.Presentation.Overlays;

namespace NEXA.Engine;

/// <summary>
/// Switches functions on and off with the keyboard.
/// </summary>
/// <param name="vision">The recognition, for switching the smoothing on and off.</param>
/// <param name="controllers">All gestures.</param>
/// <param name="emergencyStop">Stops all gestures.</param>
/// <param name="handRenderer">Draws the hands.</param>
/// <param name="faceRenderer">Draws the face.</param>
/// <param name="hudRenderer">Draws the HUD.</param>
/// <param name="desktop">Optional feedback on the desktop.</param>
/// <param name="practice">Optional practice of the gestures.</param>
public class KeyboardCommandHandler(
    IVisionPipeline vision,
    NexaControllerBundle controllers,
    EmergencyStop emergencyStop,
    HandMeshRenderer handRenderer,
    FaceMeshRenderer faceRenderer,
    HudRenderer hudRenderer,
    DesktopFeedback? desktop = null,
    PracticeCoach? practice = null)
{
    /// <summary>
    /// Prints the console summary of all interactive keyboard hotkeys.
    /// </summary>
    /// <param name="output">Where the list is written.</param>
    public void PrintControls(TextWriter output)
    {
        output.WriteLine("\nControls:");
        output.WriteLine("  [ESC] / [Q] : Exit application");
        output.WriteLine("  [P]         : Stop all gestures or continue");
        output.WriteLine("  [C]         : Toggle Mouse Navigation & Dwell-Click");
        output.WriteLine("  [K]         : Toggle Pinch Clicks (Click, Double Click, Drag, Right Click)");
        output.WriteLine("  [O]         : Show or hide the feedback directly on the desktop");
        output.WriteLine("  [4]         : Start or end the practice with hints for each gesture");
        output.WriteLine("  [6]         : Record a new own gesture (hold the shape still)");
        output.WriteLine("  [W]         : Toggle Swipe Scrolling");
        output.WriteLine("  [G]         : Toggle Real Window Grabbing & Pinch-Resizing");
        output.WriteLine("  [T]         : Toggle 2-Hand Gestures (Maximize/Minimize/Screenshot/PlayPause)");
        output.WriteLine("  [M]         : Toggle Multi-Monitor Throw (Blade Swipe)");
        output.WriteLine("  [V]         : Toggle Volume Control (L-Gesture Rotary Dial)");
        output.WriteLine("  [L]         : Toggle PC Lock Gesture (Open-Fist-Open-Fist)");
        output.WriteLine("  [U]         : Toggle Undo/Redo Gesture (Peace Wrist-Twist)");
        output.WriteLine("  [X]         : Toggle Shhh Mute Gesture (Four Fingers to Mouth)");
        output.WriteLine("  [E]         : Toggle Hear No Evil Gesture (Hands to Ears Sound Mute)");
        output.WriteLine("  [S]         : Toggle OneEuroFilter Smoothing");
        output.WriteLine("  [J]         : Toggle Skeleton Joint Nodes");
        output.WriteLine("  [B]         : Toggle Bounding Box & HUD Tag");
        output.WriteLine("  [R]         : Reset Virtual Object (Pos & Zoom, only with --demo)");
        output.WriteLine("  [H]         : Toggle Telemetry HUD Overlay");
        output.WriteLine("  [F]         : Show or hide the face overlay");
        foreach (ISwitchableGesture gesture in controllers.ExtraGestures)
        {
            output.WriteLine($"  [{gesture.Key}]         : {gesture.Description}");
        }

        output.WriteLine();
    }

    /// <summary>
    /// Handles a pressed key.
    /// </summary>
    /// <param name="key">The character code of the key.</param>
    /// <param name="frameWidth">Width of the current frame, for resetting the test object.</param>
    /// <param name="frameHeight">Height of the current frame, for resetting the test object.</param>
    /// <returns><c>false</c> if the app should be closed; otherwise, <c>true</c>.</returns>
    public bool ProcessKey(int key, int frameWidth, int frameHeight)
    {
        if (key is 27 or 'q' or 'Q') // ESC or Q
        {
            return false;
        }

        if (key is 'p' or 'P')
        {
            if (emergencyStop.IsActive)
            {
                emergencyStop.Reset();
            }
            else
            {
                emergencyStop.Activate();
            }
        }
        else if (key is 'c' or 'C')
        {
            controllers.Mouse.Enabled = !controllers.Mouse.Enabled;
        }
        else if (key is 'w' or 'W')
        {
            controllers.Scroll.Enabled = !controllers.Scroll.Enabled;
        }
        else if (key is 'g' or 'G')
        {
            controllers.WindowGrab.Enabled = !controllers.WindowGrab.Enabled;
        }
        else if (key is 't' or 'T')
        {
            controllers.TwoHand.Enabled = !controllers.TwoHand.Enabled;
        }
        else if (key is 'm' or 'M')
        {
            controllers.MonitorThrow.Enabled = !controllers.MonitorThrow.Enabled;
        }
        else if (key is 'v' or 'V')
        {
            controllers.Volume.Enabled = !controllers.Volume.Enabled;
        }
        else if (key is 'l' or 'L')
        {
            controllers.Lock.Enabled = !controllers.Lock.Enabled;
        }
        else if (key is 'u' or 'U')
        {
            controllers.CircleUndo.Enabled = !controllers.CircleUndo.Enabled;
        }
        else if (key is 'x' or 'X')
        {
            controllers.ShhhMute.Enabled = !controllers.ShhhMute.Enabled;
        }
        else if (key is 'e' or 'E')
        {
            controllers.HearNoEvil.Enabled = !controllers.HearNoEvil.Enabled;
        }
        else if (key is 'f' or 'F')
        {
            faceRenderer.IsVisible = !faceRenderer.IsVisible;
        }
        else if (key is 's' or 'S')
        {
            vision.SmoothingEnabled = !vision.SmoothingEnabled;
        }
        else if (key is 'j' or 'J')
        {
            handRenderer.ShowJoints = !handRenderer.ShowJoints;
        }
        else if (key is 'b' or 'B')
        {
            handRenderer.ShowBoundingBox = !handRenderer.ShowBoundingBox;
        }
        else if (key is 'r' or 'R')
        {
            controllers.VirtualObject?.Reset(frameWidth, frameHeight);
        }
        else if (key is 'h' or 'H')
        {
            hudRenderer.IsVisible = !hudRenderer.IsVisible;
        }
        else if (key is 'k' or 'K')
        {
            controllers.Mouse.Buttons.Enabled = !controllers.Mouse.Buttons.Enabled;
        }
        else if (key is 'o' or 'O' && desktop != null)
        {
            desktop.Enabled = !desktop.Enabled;
        }
        else if (key == '4' && practice != null)
        {
            practice.Toggle();
        }
        else if (key == '6' && controllers.ExtraGestures.OfType<CustomGestureController>().FirstOrDefault() is { } custom)
        {
            custom.StartRecording();
        }
        else
        {
            foreach (ISwitchableGesture gesture in controllers.ExtraGestures)
            {
                if (char.ToUpperInvariant((char)key) == gesture.Key)
                {
                    gesture.Enabled = !gesture.Enabled;
                }
            }
        }

        return true;
    }
}
