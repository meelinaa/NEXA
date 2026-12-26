using System;
using System.Collections.Generic;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.TestSupport;

/// <summary>
/// The hand poses that can be created with <see cref="HandPoses"/>.
/// </summary>
public enum HandPose
{
    /// <summary>The index finger points up.</summary>
    Pointing,

    /// <summary>All fingers are closed.</summary>
    Fist,

    /// <summary>All fingers are extended and point up.</summary>
    Open,

    /// <summary>All fingers are extended and point sideways. An old, less strict rule treated this hand as pointing.</summary>
    OpenSideways,

    /// <summary>The index and middle finger are extended.</summary>
    Peace,

    /// <summary>The thumb points up and the other fingers are closed.</summary>
    ThumbsUp,

    /// <summary>A half-closed hand between two gestures.</summary>
    HalfClosed,

    /// <summary>The thumb and index finger form an L. Derived from <see cref="Open"/>.</summary>
    L,

    /// <summary>Four fingers are extended and the thumb is folded in. Derived from <see cref="Open"/>.</summary>
    FourFingers,

    /// <summary>The index, middle and ring finger are extended. Derived from <see cref="FourFingers"/>.</summary>
    ThreeFingers,

    /// <summary>The tips of the thumb and the index finger touch, like the OK sign. Derived from <see cref="Open"/>.</summary>
    Pinch,

    /// <summary>The thumb reaches the tip of the pointing index finger. Derived from <see cref="Pointing"/>.</summary>
    PointingPinch,

    /// <summary>The index finger points and the thumb touches the tip of the bent middle finger. Derived from <see cref="Pointing"/>.</summary>
    ThumbOnMiddle,

    /// <summary>All fingers are half folded, like a claw. Derived from <see cref="Open"/>.</summary>
    Claw,

    /// <summary>The edge of the hand points to the camera. Derived from <see cref="Open"/>.</summary>
    EdgeOn
}

/// <summary>
/// Creates realistic hands for tests. The real models detected these landmarks in public MediaPipe test photos,
/// and the real classifier assigns the gesture. The folded thumb of <see cref="HandPose.FourFingers"/> and the
/// fingers of <see cref="HandPose.Claw"/> match typical values from the HaGRIDv2 dataset. The other derived poses
/// were adjusted until the code recognized them.
/// </summary>
public static class HandPoses
{
    // The base of the middle finger is at 0/0. Its distance to the wrist is 100.
    private static readonly Dictionary<HandPose, (float X, float Y)[]> Landmarks = new()
    {
        [HandPose.Pointing] =
        [
            (25.5f, 96.7f), (-4.4f, 75.4f), (-21.5f, 46.1f), (-22.1f, 15.4f), (-19.8f, -10.2f), (-23.9f, -1.3f), (-37.2f, -46.5f),
            (-41.6f, -76.4f), (-43.6f, -102.2f), (0.0f, 0.0f), (-0.7f, -30.4f), (3.2f, 2.2f), (4.8f, 27.1f), (23.3f, 7.5f),
            (24.7f, -19.8f), (19.8f, 10.5f), (16.5f, 30.2f), (44.5f, 21.3f), (43.9f, -1.7f), (34.7f, 16.8f), (28.6f, 30.8f)
        ],
        [HandPose.Fist] =
        [
            (4.4f, 99.9f), (37.0f, 67.1f), (58.7f, 34.6f), (55.9f, 3.5f), (27.1f, -5.4f), (23.2f, -6.3f), (36.7f, -27.4f),
            (38.3f, 3.5f), (31.4f, 12.0f), (0.0f, 0.0f), (11.7f, -22.3f), (16.1f, 18.3f), (8.5f, 19.3f), (-21.5f, 8.9f),
            (-12.2f, -13.3f), (-3.0f, 23.2f), (-10.1f, 29.0f), (-44.0f, 19.3f), (-36.1f, -0.9f), (-24.7f, 22.9f), (-28.5f, 32.5f)
        ],
        [HandPose.Open] =
        [
            (21.4f, 97.7f), (-21.7f, 87.2f), (-53.2f, 56.1f), (-72.7f, 24.5f), (-93.2f, 1.0f), (-28.0f, 6.4f), (-41.9f, -43.6f),
            (-49.4f, -73.6f), (-54.9f, -97.8f), (0.0f, 0.0f), (-4.4f, -56.5f), (-7.3f, -91.1f), (-8.0f, -118.4f), (25.9f, 2.8f),
            (28.9f, -48.9f), (31.5f, -81.3f), (34.7f, -107.5f), (49.1f, 11.7f), (58.2f, -27.6f), (64.3f, -52.6f), (70.4f, -74.0f)
        ],
        [HandPose.OpenSideways] =
        [
            (-100.0f, -2.6f), (-67.5f, 29.7f), (-28.6f, 50.4f), (7.4f, 49.6f), (28.9f, 33.3f), (2.2f, 23.8f), (34.0f, 23.3f),
            (52.5f, 19.5f), (67.1f, 14.5f), (0.0f, 0.0f), (33.7f, -3.7f), (53.8f, -9.3f), (69.5f, -14.1f), (-9.7f, -21.8f),
            (19.9f, -28.7f), (37.1f, -33.2f), (47.8f, -34.3f), (-23.7f, -42.9f), (0.1f, -52.0f), (14.8f, -53.9f), (25.9f, -52.8f)
        ],
        [HandPose.Peace] =
        [
            (-52.3f, 85.2f), (-14.6f, 91.0f), (11.2f, 76.5f), (-4.8f, 50.7f), (-21.5f, 25.2f), (41.6f, 24.3f), (98.5f, -27.0f),
            (130.0f, -65.5f), (156.4f, -100.6f), (0.0f, 0.0f), (23.5f, -78.1f), (34.7f, -133.3f), (44.8f, -178.1f), (-39.7f, -8.6f),
            (-56.1f, -22.4f), (-71.0f, 24.7f), (-75.7f, 59.2f), (-75.9f, -7.4f), (-91.3f, -1.7f), (-98.5f, 35.6f), (-95.9f, 63.8f)
        ],
        [HandPose.ThumbsUp] =
        [
            (-76.5f, 64.4f), (-73.6f, 17.2f), (-61.8f, -17.4f), (-49.4f, -45.0f), (-47.3f, -69.2f), (-12.9f, -19.7f), (-0.3f, -11.4f),
            (-10.2f, 1.5f), (-23.0f, 5.0f), (0.0f, 0.0f), (6.9f, 9.7f), (-4.2f, 18.8f), (-17.1f, 21.6f), (6.8f, 22.9f),
            (11.0f, 29.7f), (-0.1f, 35.8f), (-12.9f, 38.1f), (9.6f, 45.6f), (16.7f, 50.6f), (5.1f, 53.3f), (-7.5f, 53.4f)
        ],
        [HandPose.HalfClosed] =
        [
            (30.3f, 95.3f), (55.3f, 54.5f), (67.9f, 15.9f), (65.1f, -9.2f), (50.9f, -10.5f), (25.2f, -5.8f), (15.4f, -29.4f),
            (11.7f, -30.4f), (6.7f, -26.3f), (0.0f, 0.0f), (-15.3f, -34.5f), (-21.7f, -54.9f), (-26.1f, -69.0f), (-19.4f, 12.6f),
            (-35.9f, -20.9f), (-34.9f, -30.8f), (-30.5f, -33.2f), (-34.4f, 30.0f), (-48.4f, 2.4f), (-49.3f, -10.6f), (-45.0f, -17.0f)
        ],
        [HandPose.L] =
        [
            (21.4f, 97.7f), (-21.7f, 87.2f), (-63.4f, 72.4f), (-94.5f, 51.9f), (-122.9f, 39.3f), (-28.0f, 6.4f), (-41.9f, -43.6f),
            (-49.4f, -73.6f), (-54.9f, -97.8f), (0.0f, 0.0f), (-2.0f, -25.4f), (-0.4f, -5.6f), (1.5f, 19.8f), (25.9f, 2.8f),
            (27.2f, -20.5f), (26.2f, -2.4f), (24.8f, 20.8f), (49.1f, 11.7f), (53.2f, -6.0f), (50.0f, 7.8f), (45.9f, 25.5f)
        ],
        [HandPose.FourFingers] =
        [
            (21.4f, 97.7f), (-15.0f, 82.0f), (-36.0f, 52.0f), (-8.0f, 32.0f), (20.0f, 22.0f), (-28.0f, 6.4f), (-41.9f, -43.6f),
            (-49.4f, -73.6f), (-54.9f, -97.8f), (0.0f, 0.0f), (-4.4f, -56.5f), (-7.3f, -91.1f), (-8.0f, -118.4f), (25.9f, 2.8f),
            (28.9f, -48.9f), (31.5f, -81.3f), (34.7f, -107.5f), (49.1f, 11.7f), (58.2f, -27.6f), (64.3f, -52.6f), (70.4f, -74.0f)
        ],
        [HandPose.ThreeFingers] =
        [
            (21.4f, 97.7f), (-15.0f, 82.0f), (-36.0f, 52.0f), (-8.0f, 32.0f), (20.0f, 22.0f), (-28.0f, 6.4f), (-41.9f, -43.6f),
            (-49.4f, -73.6f), (-54.9f, -97.8f), (0.0f, 0.0f), (-4.4f, -56.5f), (-7.3f, -91.1f), (-8.0f, -118.4f), (25.9f, 2.8f),
            (28.9f, -48.9f), (31.5f, -81.3f), (34.7f, -107.5f), (49.1f, 11.7f), (52.0f, -8.0f), (48.0f, 4.0f), (44.0f, 14.0f)
        ],
        [HandPose.Pinch] =
        [
            (21.4f, 97.7f), (-21.7f, 87.2f), (-53.2f, 56.1f), (-72.7f, 24.5f), (-93.2f, 1.0f), (-28.0f, 6.4f), (-50.0f, -30.0f),
            (-68.0f, -25.0f), (-85.0f, -8.0f), (0.0f, 0.0f), (-4.4f, -56.5f), (-7.3f, -91.1f), (-8.0f, -118.4f), (25.9f, 2.8f),
            (28.9f, -48.9f), (31.5f, -81.3f), (34.7f, -107.5f), (49.1f, 11.7f), (58.2f, -27.6f), (64.3f, -52.6f), (70.4f, -74.0f)
        ],
        [HandPose.PointingPinch] =
        [
            (25.5f, 96.7f), (-4.4f, 75.4f), (-21.5f, 46.1f), (-30.0f, -40.0f), (-37.6f, -94.2f), (-23.9f, -1.3f), (-37.2f, -46.5f),
            (-41.6f, -76.4f), (-43.6f, -102.2f), (0.0f, 0.0f), (-0.7f, -30.4f), (3.2f, 2.2f), (4.8f, 27.1f), (23.3f, 7.5f),
            (24.7f, -19.8f), (19.8f, 10.5f), (16.5f, 30.2f), (44.5f, 21.3f), (43.9f, -1.7f), (34.7f, 16.8f), (28.6f, 30.8f)
        ],
        [HandPose.ThumbOnMiddle] =
        [
            (25.5f, 96.7f), (-4.4f, 75.4f), (-21.5f, 46.1f), (-18.0f, -20.0f), (-12.0f, -42.0f), (-23.9f, -1.3f), (-37.2f, -46.5f),
            (-41.6f, -76.4f), (-43.6f, -102.2f), (0.0f, 0.0f), (-0.7f, -30.4f), (-4.0f, -50.0f), (-10.0f, -45.0f), (23.3f, 7.5f),
            (24.7f, -19.8f), (19.8f, 10.5f), (16.5f, 30.2f), (44.5f, 21.3f), (43.9f, -1.7f), (34.7f, 16.8f), (28.6f, 30.8f)
        ],
        [HandPose.Claw] =
        [
            (21.4f, 97.7f), (-21.7f, 87.2f), (-53.2f, 56.1f), (-72.7f, 24.5f), (-93.2f, 1.0f), (-28.0f, 6.4f), (-41.9f, -43.6f),
            (-48.0f, -58.0f), (-45.7f, -52.1f), (0.0f, 0.0f), (-4.4f, -56.5f), (-8.0f, -72.0f), (-5.9f, -65.8f), (25.9f, 2.8f),
            (28.9f, -48.9f), (31.0f, -64.0f), (29.4f, -57.7f), (49.1f, 11.7f), (58.2f, -27.6f), (62.0f, -41.0f), (60.4f, -35.1f)
        ]
    };

    /// <summary>
    /// Creates a hand.
    /// </summary>
    /// <param name="pose">The pose of the hand.</param>
    /// <param name="x">Horizontal position of the palm center in pixels.</param>
    /// <param name="y">Vertical position of the palm center in pixels.</param>
    /// <param name="size">Distance between the wrist and the palm center in pixels.</param>
    /// <param name="rotation">Clockwise rotation in degrees.</param>
    /// <param name="isLeft">Whether the model reports a left hand. By default, it is a right hand.</param>
    /// <returns>The hand with the gesture that the real classifier recognizes.</returns>
    public static TrackedHand Create(HandPose pose, float x = 640, float y = 360, float size = 100, double rotation = 0, bool isLeft = false)
    {
        (float X, float Y)[] landmarks = Landmarks[pose == HandPose.EdgeOn ? HandPose.Open : pose];
        float width = pose == HandPose.EdgeOn ? 0.3f : 1f; // From the side, the hand looks much narrower
        double cos = Math.Cos(rotation * Math.PI / 180.0);
        double sin = Math.Sin(rotation * Math.PI / 180.0);
        double scale = size / 100.0;

        TrackedHand hand = new();
        for (int i = 0; i < landmarks.Length; i++)
        {
            double px = landmarks[i].X * width * scale;
            double py = landmarks[i].Y * scale;
            hand.SmoothedLandmarks2D[i] = new Vector2((float)(x + px * cos - py * sin), (float)(y + px * sin + py * cos));
        }

        hand.Gesture = HandGestureClassifier.Classify(hand);
        hand.RawResult.HandednessScore = isLeft ? 0.1f : 0.9f; // Most test hands are right hands, like for most users
        return hand;
    }

    /// <summary>
    /// Creates a hand and places it so that its index fingertip is at the given position.
    /// </summary>
    /// <param name="pose">The pose of the hand.</param>
    /// <param name="x">Horizontal position of the index fingertip in pixels.</param>
    /// <param name="y">Vertical position of the index fingertip in pixels.</param>
    /// <param name="size">Distance between the wrist and the palm center in pixels.</param>
    /// <param name="rotation">Clockwise rotation in degrees.</param>
    /// <returns>The hand with the gesture that the real classifier recognizes.</returns>
    public static TrackedHand CreateAtFingertip(HandPose pose, float x, float y, float size = 100, double rotation = 0)
    {
        Vector2 fingertip = Create(pose, 0, 0, size, rotation).SmoothedLandmarks2D[8];
        return Create(pose, x - fingertip.X, y - fingertip.Y, size, rotation);
    }
}
