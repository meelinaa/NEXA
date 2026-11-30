using NEXA.Domain.Gestures.TwoHand;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.TwoHand;

/// <summary>
/// How the actions with both hands are shown to the user.
/// </summary>
internal static class TwoHandActionExtensions
{
    extension(TwoHandAction action)
    {
        /// <summary>
        /// Gets the name of the action.
        /// </summary>
        public string Name => action switch
        {
            PlayPauseAction => "PLAY / PAUSE",
            ScreenshotAction => "SCREENSHOT",
            MaximizeAction => "MAXIMIZE",
            MinimizeAction => "MINIMIZE"
        };

        /// <summary>
        /// Gets the color of the animation.
        /// </summary>
        public Scalar Color => action switch
        {
            PlayPauseAction => new Scalar(0, 220, 255),    // Yellow
            ScreenshotAction => new Scalar(255, 255, 255), // White
            MaximizeAction => new Scalar(0, 255, 120),     // Green
            MinimizeAction => new Scalar(0, 100, 255)      // Orange
        };
    }
}
