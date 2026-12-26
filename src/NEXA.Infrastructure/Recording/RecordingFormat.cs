using System;
using System.Drawing;
using System.Numerics;
using System.Text.Json.Serialization;
using NEXA.Application.Abstractions;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Infrastructure.Recording;

/// <summary>
/// The first line of a recording. It shows what the file contains and which version of the format it uses.
/// </summary>
/// <param name="Format">Always <see cref="RecordingFormat.Name"/>.</param>
/// <param name="Version">The version of the format.</param>
internal sealed record RecordingHeader(string Format, int Version);

/// <summary>
/// One frame of a recording. It contains no image, only what the recognition found.
/// </summary>
/// <param name="Time">The time since the first frame, in microseconds. One decimal place is exactly the precision of .NET.</param>
/// <param name="Width">The width of the camera image.</param>
/// <param name="Height">The height of the camera image.</param>
/// <param name="Hands">The hands.</param>
/// <param name="Face">The face, or <c>null</c> if there was none.</param>
internal sealed record RecordedFrame(double Time, int Width, int Height, RecordedHand[] Hands, RecordedFace? Face);

/// <summary>
/// A hand as the gestures see it, after tracking and smoothing.
/// </summary>
/// <param name="Id">The number of the hand.</param>
/// <param name="IsPrimary">Whether this hand controls the one-hand gestures.</param>
/// <param name="Gesture">The recognized pose.</param>
/// <param name="Side">The probability that it is a right hand.</param>
/// <param name="Confidence">How certain the model was.</param>
/// <param name="Box">The bounding box: x, y, width and height.</param>
/// <param name="Points">The 21 landmarks in the image, as x and y one after another.</param>
internal sealed record RecordedHand(int Id, bool IsPrimary, HandGesture Gesture, float Side, float Confidence, float[] Box, float[] Points);

/// <summary>
/// The parts of a face that the gestures use. The 468 landmarks of the face are not saved on purpose.
/// </summary>
/// <param name="Box">The bounding box: x, y, width and height.</param>
/// <param name="Mouth">The center of the mouth: x and y.</param>
/// <param name="MouthRadius">The radius around the mouth.</param>
/// <param name="LeftEar">The left ear: x and y.</param>
/// <param name="RightEar">The right ear: x and y.</param>
/// <param name="EarRadius">The radius around the ears.</param>
/// <param name="Confidence">How certain the model was.</param>
internal sealed record RecordedFace(float[] Box, float[] Mouth, float MouthRadius, float[] LeftEar, float[] RightEar, float EarRadius, float Confidence);

/// <summary>
/// Reads and writes the parts of a recording as JSON without reflection.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(RecordingHeader))]
[JsonSerializable(typeof(RecordedFrame))]
internal sealed partial class RecordingJson : JsonSerializerContext;

/// <summary>
/// The file format for recorded movements: JSON Lines, compressed with Zstandard. The first line is a
/// <see cref="RecordingHeader"/>, and every further line is a <see cref="RecordedFrame"/>.
/// <para>
/// <b>Why only landmarks:</b> A recording should be useful for tests without showing the person. It therefore contains no
/// images and not the shape of the face, only the hands and the few values of the face that gestures need.
/// </para>
/// </summary>
internal static class RecordingFormat
{
    /// <summary>
    /// The name in the first line of every recording.
    /// </summary>
    public const string Name = "NEXA movements";

    /// <summary>
    /// The current version of the format.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// Converts the result of the recognition into a frame of a recording.
    /// </summary>
    /// <param name="time">The time since the first frame.</param>
    /// <param name="width">The width of the camera image.</param>
    /// <param name="height">The height of the camera image.</param>
    /// <param name="result">The result of the recognition.</param>
    /// <returns>The frame.</returns>
    public static RecordedFrame ToFrame(TimeSpan time, int width, int height, VisionResult result)
    {
        RecordedHand[] hands = [.. result.Hands.ConvertAll(ToRecord)];
        return new RecordedFrame(time.Ticks / 10.0, width, height, hands, result.Face is { } face ? ToRecord(face) : null);
    }

    /// <summary>
    /// Creates new hands and a new face from a frame. Every call returns new objects, because gestures can change them.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The result as the recognition returned it.</returns>
    public static VisionResult ToResult(RecordedFrame frame)
    {
        return new VisionResult([.. Array.ConvertAll(frame.Hands, ToHand)], frame.Face is { } face ? ToFace(face) : null);
    }

    private static RecordedHand ToRecord(TrackedHand hand)
    {
        float[] points = new float[hand.SmoothedLandmarks2D.Length * 2];
        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            points[2 * i] = hand.SmoothedLandmarks2D[i].X;
            points[2 * i + 1] = hand.SmoothedLandmarks2D[i].Y;
        }

        return new RecordedHand(hand.Id, hand.IsPrimary, hand.Gesture, hand.RawResult.HandednessScore, hand.Confidence, ToArray(hand.BoundingBox), points);
    }

    private static TrackedHand ToHand(RecordedHand record)
    {
        TrackedHand hand = new()
        {
            Id = record.Id,
            IsPrimary = record.IsPrimary,
            Gesture = record.Gesture,
            RawResult = new HandLandmarkResult
            {
                HandednessScore = record.Side,
                Confidence = record.Confidence,
                BoundingBox = ToRectangle(record.Box)
            }
        };

        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            Vector2 point = new(record.Points[2 * i], record.Points[2 * i + 1]);
            hand.SmoothedLandmarks2D[i] = point;
            hand.SmoothedLandmarks3D[i] = new Vector3(point, 0);
            hand.RawResult.Landmarks2D[i] = point;
            hand.RawResult.Landmarks[i] = new Vector3(point, 0);
        }

        return hand;
    }

    private static RecordedFace ToRecord(TrackedFace face)
    {
        return new RecordedFace(
            ToArray(face.BoundingBox), ToArray(face.MouthCenter), face.MouthRadius,
            ToArray(face.LeftEar), ToArray(face.RightEar), face.EarRadius, face.Confidence);
    }

    private static TrackedFace ToFace(RecordedFace record)
    {
        return new TrackedFace
        {
            BoundingBox = ToRectangle(record.Box),
            Landmarks = [], // Not saved, so the face mesh is not shown
            MouthCenter = ToVector(record.Mouth),
            MouthRadius = record.MouthRadius,
            LeftEar = ToVector(record.LeftEar),
            RightEar = ToVector(record.RightEar),
            EarRadius = record.EarRadius,
            Confidence = record.Confidence
        };
    }

    private static float[] ToArray(RectangleF box) => [box.X, box.Y, box.Width, box.Height];

    private static float[] ToArray(Vector2 point) => [point.X, point.Y];

    private static RectangleF ToRectangle(float[] box) => new(box[0], box[1], box[2], box[3]);

    private static Vector2 ToVector(float[] point) => new(point[0], point[1]);
}
