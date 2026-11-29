using System.Numerics;

namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// Recognizes the pose of a single hand. It uses the state of each finger (see <see cref="HandShape"/>).
/// All limits are relative to the size of the hand.
/// </summary>
public static class HandGestureClassifier
{
    /// <summary>
    /// Recognizes the pose of a tracked hand.
    /// </summary>
    /// <param name="hand">The hand with its smoothed landmarks.</param>
    /// <returns>The recognized pose.</returns>
    public static HandGesture Classify(TrackedHand hand)
    {
        double palmSize = hand.Distance(0, 9); // From the wrist to the base of the middle finger
        if (palmSize <= 1.0)
        {
            return HandGesture.Unknown;
        }

        HandShape shape = HandShape.Of(hand);

        if (shape.IsOpen)
        {
            return shape.Thumb == FingerState.Extended && HasSpockGap(hand)
                ? HandGesture.Spock
                : GetDirection(hand, palmSize);
        }

        if (shape.IsFist)
        {
            return shape.Thumb == FingerState.Extended && IsThumbUp(hand, palmSize)
                ? HandGesture.ThumbsUp
                : HandGesture.Fist;
        }

        // The tip of the thumb touches the tip of the index finger. Without an extended finger, many relaxed hands
        // would look like a pinch and move the pointer.
        if (shape.HasExtendedFinger && hand.Distance(4, 8) < palmSize * 0.25)
        {
            return shape is { Middle: FingerState.Extended } or { Ring: FingerState.Extended } or { Pinky: FingerState.Extended }
                ? HandGesture.Pinch
                : HandGesture.PinchClosed;
        }

        return shape switch
        {
            { Index: FingerState.Extended, Middle: FingerState.Extended, Ring: FingerState.Folded, Pinky: FingerState.Folded } =>
                HandGesture.Peace,

            { Index: FingerState.Extended, Middle: FingerState.Folded, Ring: FingerState.Folded, Pinky: FingerState.Extended } =>
                HandGesture.Rock,

            { Index: FingerState.Extended, Middle: FingerState.Folded, Ring: FingerState.Folded, Pinky: FingerState.Folded } =>
                shape.Thumb == FingerState.Extended ? HandGesture.L : HandGesture.Pointing,

            _ => HandGesture.Other
        };
    }

    // The gap between the middle and the ring finger is much wider than the other gaps
    private static bool HasSpockGap(TrackedHand hand)
    {
        double indexMiddleGap = hand.Distance(8, 12);
        double middleRingGap = hand.Distance(12, 16);
        double ringPinkyGap = hand.Distance(16, 20);

        return middleRingGap > indexMiddleGap * 1.5 && middleRingGap > ringPinkyGap * 1.5;
    }

    private static HandGesture GetDirection(TrackedHand hand, double palmSize)
    {
        Vector2[] landmarks = hand.SmoothedLandmarks2D;
        float wrist = landmarks[0].Y;
        float middleTip = landmarks[12].Y;
        float middleBase = landmarks[9].Y;

        if (middleTip < wrist - palmSize * 0.5 && middleTip < middleBase)
        {
            return HandGesture.HandUp;
        }

        bool pointsDown = middleTip > middleBase ||
                          landmarks[8].Y > landmarks[5].Y ||
                          middleTip > wrist - palmSize * 0.2;

        return pointsDown ? HandGesture.HandDown : HandGesture.OpenPalm;
    }

    private static bool IsThumbUp(TrackedHand hand, double palmSize)
    {
        return hand.SmoothedLandmarks2D[4].Y < hand.SmoothedLandmarks2D[2].Y - palmSize * 0.15;
    }
}
