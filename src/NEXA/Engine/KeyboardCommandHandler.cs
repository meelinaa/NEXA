using System;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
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
public class KeyboardCommandHandler(
    IVisionPipeline vision,
    NexaControllerBundle controllers,
    EmergencyStop emergencyStop,
    HandMeshRenderer handRenderer,
    FaceMeshRenderer faceRenderer,
    HudRenderer hudRenderer)
{
    /// <summary>
    /// Prints the console summary of all interactive keyboard hotkeys.
    /// </summary>
    public static void PrintControls()
    {
        Console.WriteLine("\nControls:");
        Console.WriteLine("  [ESC] / [Q] : Exit application");
        Console.WriteLine("  [P]         : Stop all gestures or continue");
        Console.WriteLine("  [C]         : Toggle Mouse Navigation & Dwell-Click");
        Console.WriteLine("  [W]         : Toggle Swipe Scrolling");
        Console.WriteLine("  [G]         : Toggle Real Window Grabbing & Pinch-Resizing");
        Console.WriteLine("  [T]         : Toggle 2-Hand Gestures (Maximize/Minimize/Screenshot/PlayPause)");
        Console.WriteLine("  [M]         : Toggle Multi-Monitor Throw (Blade Swipe)");
        Console.WriteLine("  [V]         : Toggle Volume Control (L-Gesture Rotary Dial)");
        Console.WriteLine("  [L]         : Toggle PC Lock Gesture (Open-Fist-Open-Fist)");
        Console.WriteLine("  [U]         : Toggle Undo/Redo Gesture (Peace Wrist-Twist)");
        Console.WriteLine("  [X]         : Toggle Shhh Mute Gesture (Finger to Mouth)");
        Console.WriteLine("  [E]         : Toggle Hear No Evil Gesture (Hands to Ears Sound Mute)");
        Console.WriteLine("  [S]         : Toggle OneEuroFilter Smoothing");
        Console.WriteLine("  [J]         : Toggle Skeleton Joint Nodes");
        Console.WriteLine("  [B]         : Toggle Bounding Box & HUD Tag");
        Console.WriteLine("  [R]         : Reset Virtual Object (Pos & Zoom, only with --demo)");
        Console.WriteLine("  [H]         : Toggle Telemetry HUD Overlay");
        Console.WriteLine("  [F]         : Show or hide the face overlay\n");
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

        return true;
    }
}
