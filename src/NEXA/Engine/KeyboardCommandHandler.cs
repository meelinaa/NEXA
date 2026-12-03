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
/// <param name="switches">The functions that are switched with a key and remembered. Without it, nothing is saved.</param>
public class KeyboardCommandHandler(
    IVisionPipeline vision,
    NexaControllerBundle controllers,
    EmergencyStop emergencyStop,
    HandMeshRenderer handRenderer,
    FaceMeshRenderer faceRenderer,
    HudRenderer hudRenderer,
    DesktopFeedback? desktop = null,
    PracticeCoach? practice = null,
    FunctionSwitches? switches = null)
{
    private readonly FunctionSwitches _switches = switches ?? new FunctionSwitches(controllers, new MemoryFunctionSwitchStore(), desktop);

    /// <summary>
    /// Prints the console summary of all interactive keyboard hotkeys.
    /// </summary>
    /// <param name="output">Where the list is written.</param>
    public void PrintControls(TextWriter output)
    {
        output.WriteLine();
        output.WriteLine("Controls:");
        output.WriteLine("  [0]         : Show or hide the overview of all gestures");
        output.WriteLine("  [ESC] / [Q] : Exit application");
        output.WriteLine("  [P]         : Stop all gestures or continue");
        output.WriteLine("  [4]         : Start or end the practice with hints for each gesture");
        output.WriteLine("  [6]         : Record a new own gesture (hold the shape still)");
        output.WriteLine("  [S]         : Toggle OneEuroFilter Smoothing");
        output.WriteLine("  [J]         : Toggle Skeleton Joint Nodes");
        output.WriteLine("  [B]         : Toggle Bounding Box & HUD Tag");
        output.WriteLine("  [R]         : Reset Virtual Object (Pos & Zoom, only with --demo)");
        output.WriteLine("  [H]         : Toggle Telemetry HUD Overlay");
        output.WriteLine("  [F]         : Show or hide the face overlay");
        foreach (ISwitchableGesture gesture in controllers.ExtraGestures.Where(gesture => _switches.All.All(function => function.Key != gesture.Key)))
        {
            output.WriteLine($"  [{gesture.Key}]         : {gesture.Description}");
        }

        output.WriteLine();
        output.WriteLine("Functions (each key switches one on or off, NEXA remembers it for the next start):");
        foreach (FunctionSwitch function in _switches.All)
        {
            string state = function.IsOn() ? "ON " : function.IsAvailable() ? "OFF" : "NOT SET UP";
            output.WriteLine($"  [{function.Key}] {state,-10} {function.Title}: {function.How}");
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
        else if (key == '0')
        {
            _switches.ShowsOverview = !_switches.ShowsOverview;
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
        else if (key == '4' && practice != null)
        {
            practice.Toggle();
        }
        else if (key == '6' && controllers.ExtraGestures.OfType<CustomGestureController>().FirstOrDefault() is { } custom)
        {
            custom.StartRecording();
        }
        else if (!_switches.Toggle(key))
        {
            // Gestures that start an action instead of a function, such as the calibration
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
