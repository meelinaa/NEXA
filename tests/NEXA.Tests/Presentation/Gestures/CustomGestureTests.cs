using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.CustomGestures;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Custom;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.CustomGestures;
using NEXA.Presentation.Gestures.Custom;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the own gestures: recording, recognizing, the actions and the file.
/// </summary>
public sealed class CustomGestureTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly CustomGestureController _controller;

    public CustomGestureTests()
    {
        _controller = _simulator.Controllers.ExtraGestures.OfType<CustomGestureController>().Single();
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    // Only the middle and the ring finger are extended. No gesture of NEXA uses this shape.
    public static TrackedHand CustomPose(float x = 640, float y = 360, float size = 100, double rotation = 0)
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open, x, y, size, rotation);
        Vector2[] points = hand.SmoothedLandmarks2D;
        points[7] = points[5] + (points[6] - points[5]) * 0.4f;
        points[8] = points[5] + (points[0] - points[5]) * 0.05f;
        points[19] = points[17] + (points[18] - points[17]) * 0.4f;
        points[20] = points[17] + (points[0] - points[17]) * 0.05f;
        points[3] = points[9] + (points[13] - points[9]) * 0.5f + new Vector2(0, (float)(0.25 * hand.PalmSize));
        points[4] = points[13] + new Vector2(0, (float)(0.15 * hand.PalmSize)); // The thumb lies across the palm
        hand.Gesture = HandGestureClassifier.Classify(hand);
        return hand;
    }

    [Fact]
    public void TheCustomPose_IsNoGestureOfNexa()
    {
        TrackedHand hand = CustomPose();

        Assert.Equal(HandGesture.Other, hand.Gesture);
        Assert.Null(HandTemplate.GetConflict(hand));
    }

    // The template is independent of the size and the position of the hand
    [Theory]
    [InlineData(300f, 200f, 60f)]
    [InlineData(900f, 500f, 180f)]
    public void TheTemplate_IgnoresSizeAndPosition(float x, float y, float size)
    {
        HandTemplate template = HandTemplate.FromHands([CustomPose()]);

        Assert.InRange(template.DistanceTo(CustomPose(x, y, size)), 0, 0.01);
        Assert.True(template.DistanceTo(HandPoses.Create(HandPose.Open, x, y, size)) > HandTemplate.MatchDistance);
    }

    [Theory]
    [InlineData(HandPose.Pointing, "Pointing")]
    [InlineData(HandPose.Fist, "Fist")]
    [InlineData(HandPose.ThreeFingers, "three fingers")]
    public void ShapesOfNexa_CannotBecomeOwnGestures(HandPose pose, string reason)
    {
        Assert.Contains(reason, HandTemplate.GetConflict(HandPoses.Create(pose)));
    }

    [Fact]
    public void AFistWithTheThumbToTheSide_CannotBecomeAnOwnGesture()
    {
        Assert.NotNull(HandTemplate.GetConflict(HandPoses.Create(HandPose.ThumbsUp, rotation: 90)));
    }

    [Fact]
    public void Recording_SavesANewGesture_ThatPressesF13()
    {
        _controller.StartRecording();
        Assert.True(_controller.IsEngaged);

        _simulator.ShowFor(1, CustomPose());

        CustomGesture gesture = Assert.Single(_simulator.CustomGestures.Gestures);
        Assert.Equal("Gesture 1", gesture.Name);
        Assert.Equal(CustomGestureController.DefaultAction, gesture.Action);
        Assert.False(_controller.Detector.IsRecording);
        Assert.Equal("Own gestures (5): 1 own gestures (record with 6)", _controller.GetStatusText());

        _simulator.ShowFor(1);
        _simulator.ShowFor(1, CustomPose(500, 300, 80));

        Assert.Equal([KeyCombination.Parse("F13")], _simulator.Input.SentKeys);
    }

    [Fact]
    public void TheTemplate_IsTheAverageOfTheFrames()
    {
        TrackedHand first = CustomPose(rotation: -4);
        TrackedHand second = CustomPose(rotation: 4);

        float[] average = HandTemplate.FromHands([first, second]).Points;

        float[] expected = [.. HandTemplate.Normalize(first).Zip(HandTemplate.Normalize(second), (a, b) => (a + b) / 2)];
        Assert.Equal(expected, average);
    }

    // A second recording only uses its own frames
    [Fact]
    public void ASecondGesture_CanBeRecorded()
    {
        _controller.StartRecording();
        _simulator.ShowFor(1, CustomPose());
        _simulator.ShowFor(1);

        _controller.StartRecording();
        _simulator.ShowFor(1, CustomPose(rotation: 60));

        Assert.Equal(2, _simulator.CustomGestures.Gestures.Count);
        Assert.InRange(_simulator.CustomGestures.Gestures[1].Template.DistanceTo(CustomPose(rotation: 60)), 0, 0.01);
    }

    [Fact]
    public void AShapeOfNexa_IsRejectedAtOnce()
    {
        _controller.StartRecording();

        _simulator.ShowFor(0.2, HandPoses.Create(HandPose.Pointing));

        Assert.False(_controller.Detector.IsRecording);
        Assert.Empty(_simulator.CustomGestures.Gestures);
    }

    // Similar shapes would trigger each other
    [Fact]
    public void AShapeLikeAnOwnGesture_IsRejected()
    {
        _controller.StartRecording();
        _simulator.ShowFor(1, CustomPose());
        _simulator.ShowFor(1);

        _controller.StartRecording();
        _simulator.ShowFor(1, CustomPose(rotation: 8));

        Assert.Single(_simulator.CustomGestures.Gestures);
    }

    // No hand of the other tests may ever trigger an own gesture, in any position, size or rotation
    [Fact]
    public void NoHandOfNexa_EverTriggersAnOwnGesture()
    {
        CustomGestureDetector detector = new(_simulator.Time) { Templates = [HandTemplate.FromHands([CustomPose()])] };
        List<string> triggered = [];

        foreach (HandPose pose in Enum.GetValues<HandPose>())
        {
            for (int rotation = -60; rotation <= 60; rotation += 15)
            {
                foreach (float size in new[] { 60f, 100f, 160f })
                {
                    detector.Suspend();
                    for (int frame = 0; frame < 20; frame++)
                    {
                        _simulator.Time.Advance(TimeSpan.FromMilliseconds(33));
                        if (detector.Update(HandPoses.Create(pose, 640, 360, size, rotation)) is CustomGestureEvent.Triggered)
                        {
                            triggered.Add($"{pose} {rotation} {size}");
                        }
                    }
                }
            }
        }

        Assert.Empty(triggered);
    }

    [Fact]
    public void AnOwnGesture_TriggersOncePerHold()
    {
        FakeTimeProvider time = new();
        CustomGestureDetector detector = new(time) { Templates = [HandTemplate.FromHands([CustomPose()])] };

        List<CustomGestureEvent> events = Show(detector, time, CustomPose(), 60);
        Assert.Single(events, e => e is CustomGestureEvent.Triggered { Index: 0 });
        Assert.InRange(events.FindIndex(e => e is CustomGestureEvent.Triggered), 12, 14); // After 400 ms

        Show(detector, time, HandPoses.Create(HandPose.Open), 5);
        Assert.Single(Show(detector, time, CustomPose(), 20), e => e is CustomGestureEvent.Triggered);

        detector.Enabled = false;
        Show(detector, time, HandPoses.Create(HandPose.Open), 5);
        Assert.DoesNotContain(Show(detector, time, CustomPose(), 20), e => e is CustomGestureEvent.Triggered);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void TheActions_DoWhatTheySay(CustomAction action, string expected)
    {
        _simulator.CustomGestures.Gestures = [new CustomGesture("Test", HandTemplate.FromHands([CustomPose()]), action)];
        _controller.Reload();

        _simulator.ShowFor(1, CustomPose());

        string done = string.Join(",", _simulator.Input.SentKeys.Select(keys => keys.ToString())) + "|" +
                      string.Join(",", _simulator.Launcher.Started) + "|" + _simulator.Input.MediaPlayPauseCount + "|" +
                      string.Join(",", _simulator.Input.TrackSkips);
        Assert.Equal(expected, done);
    }

    // A changed action in the file works as soon as the own gestures are switched on again, without a restart
    [Fact]
    public void SwitchingOn_ReadsChangedActions()
    {
        _controller.Enabled = false;
        _simulator.CustomGestures.Gestures = [new CustomGesture("Test", HandTemplate.FromHands([CustomPose()]), new KeyAction("Ctrl+S"))];
        _simulator.ShowFor(1, CustomPose());
        Assert.Empty(_simulator.Input.SentKeys);

        _controller.Enabled = true;
        _simulator.ShowFor(1, CustomPose());

        Assert.Equal([KeyCombination.Parse("Ctrl+S")], _simulator.Input.SentKeys);
    }

    public static TheoryData<CustomAction, string> Actions() => new()
    {
        { new KeyAction("Ctrl+S"), $"{KeyCombination.Parse("Ctrl+S")}||0|" },
        { new ProgramAction("calc.exe"), "|calc.exe|0|" },
        { new MediaAction(MediaKey.PlayPause), "||1|" },
        { new MediaAction(MediaKey.Next), "||0|True" }
    };

    // .NET 11 writes the union as JSON and reads it back by the shape of the object
    [Fact]
    public void TheFile_KeepsEveryKindOfAction()
    {
        string folder = Directory.CreateTempSubdirectory("nexa-gestures-").FullName;
        try
        {
            JsonCustomGestureStore store = new(Path.Combine(folder, "gestures.json"));
            HandTemplate template = HandTemplate.FromHands([CustomPose()]);
            CustomGesture[] gestures =
            [
                new("Save", template, new KeyAction("Ctrl+S")),
                new("Calculator", template, new ProgramAction("calc.exe")),
                new("Music", template, new MediaAction(MediaKey.Next))
            ];

            store.Save(gestures);
            IReadOnlyList<CustomGesture> loaded = store.Load();

            Assert.Equal(gestures.Select(gesture => gesture.Action), loaded.Select(gesture => gesture.Action));
            Assert.Equal(template.Points, loaded[0].Template.Points);
            string json = File.ReadAllText(store.FilePath);
            Assert.Contains("\"keys\": \"Ctrl+S\"", json);
            Assert.Contains("\"path\": \"calc.exe\"", json);
            Assert.Contains("\"media\": \"Next\"", json);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ADamagedFile_IsIgnored()
    {
        string folder = Directory.CreateTempSubdirectory("nexa-gestures-").FullName;
        try
        {
            string path = Path.Combine(folder, "gestures.json");
            File.WriteAllText(path, "[ { \"name\": \"x\", \"action\": { \"unknown\": 1 } } ]");

            Assert.Empty(new JsonCustomGestureStore(path).Load());
            Assert.Empty(new JsonCustomGestureStore(Path.Combine(folder, "missing.json")).Load());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static List<CustomGestureEvent> Show(CustomGestureDetector detector, FakeTimeProvider time, TrackedHand hand, int frames)
    {
        List<CustomGestureEvent> events = [];
        for (int i = 0; i < frames; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(33));
            events.Add(detector.Update(hand));
        }

        return events;
    }
}
