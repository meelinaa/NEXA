using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Plugins;
using NEXA.Presentation.Gestures.Plugins;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the gestures from plugins: loading, running, and shielding the other gestures from mistakes.
/// </summary>
public sealed class PluginTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _input = new();
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Fact]
    public void APlugin_SeesTheHands_AndCanPressKeys()
    {
        RecordingPlugin plugin = new() { Keys = "Ctrl+Alt+P" };
        PluginController controller = new([plugin], _input, _time);
        NEXA.Domain.Tracking.Hand.TrackedHand hand = HandPoses.Create(HandPose.Pointing, isLeft: true);
        hand.IsPrimary = true;

        Run(controller, hand);

        PluginFrame frame = Assert.Single(plugin.Frames);
        PluginHand seen = Assert.Single(frame.Hands);
        Assert.Equal((1280, 720), (frame.Width, frame.Height));
        Assert.Equal((true, true, "Pointing", 21), (seen.IsPrimary, seen.IsLeft, seen.Pose, seen.Points.Count));
        Assert.Equal(hand.SmoothedLandmarks2D[8], seen.Points[8]);
        Assert.Equal([KeyCombination.Parse("Ctrl+Alt+P")], _input.SentKeys);
    }

    // A plugin that fails is switched off after three frames. The other plugins go on.
    [Fact]
    public void AFailingPlugin_DisturbsNoOtherGesture()
    {
        RecordingPlugin good = new();
        FailingPlugin bad = new();
        PluginController controller = new([bad, good], _input, _time);

        for (int i = 0; i < 10; i++)
        {
            Run(controller);
        }

        Assert.Equal(10, good.Frames.Count);
        Assert.Equal(3, bad.Calls);
        Assert.Equal(["Recording"], controller.RunningPlugins);
        Assert.Equal(["Failing"], controller.FailedPlugins);
        Assert.Equal("Plugins (9): Recording, Failing (off after errors)", controller.GetStatusText());
    }

    // One good frame in between starts the count again, like for the gestures of NEXA
    [Fact]
    public void AnOccasionalError_DoesNotSwitchAPluginOff()
    {
        FailingPlugin sometimes = new() { FailEvery = 2 };
        PluginController controller = new([sometimes], _input, _time);

        for (int i = 0; i < 20; i++)
        {
            Run(controller);
        }

        Assert.Equal(["Failing"], controller.RunningPlugins);
    }

    // The coordinator never sees the error, so the gestures of NEXA run on
    [Fact]
    public void TheGesturesOfNexa_RunOn()
    {
        using GestureSimulator simulator = new();
        PluginController plugins = new([new FailingPlugin()], simulator.Input, simulator.Time);
        using LogEntries log = LogEntries.Collect(); // The simulator only accepts frames without errors in its own log

        for (int i = 0; i < 60; i++)
        {
            simulator.ShowFrame(HandPoses.Create(HandPose.Pointing, 600));
            plugins.Process(new FrameContext(_frame, [HandPoses.Create(HandPose.Pointing, 600)], null));
        }

        Assert.Equal(1, simulator.Input.ClickCount);
        Assert.True(simulator.Controllers.Mouse.Enabled);
        Assert.Equal(4, log.Errors.Count); // Three failures and the message that the plugin was switched off
    }

    [Fact]
    public void Suspend_ResetsThePlugins_AndInvalidKeysAreIgnored()
    {
        RecordingPlugin plugin = new() { Keys = "Ctrl+Nothing" };
        PluginController controller = new([plugin], _input, _time);

        Run(controller);
        controller.Suspend();

        Assert.Equal(1, plugin.Resets);
        Assert.Empty(_input.SentKeys);
    }

    [Fact]
    public void AMessage_IsShownForAMoment()
    {
        RecordingPlugin plugin = new() { Message = "Hello" };
        PluginController controller = new([plugin], _input, _time);
        Run(controller);

        controller.Render(new FrameContext(_frame, [], null));
        Assert.True(Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)) > 100);

        _frame.SetTo(Scalar.All(0));
        _time.Advance(TimeSpan.FromSeconds(4));
        controller.Render(new FrameContext(_frame, [], null));
        Assert.Equal(0, Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)));
    }

    [Fact]
    public void WithoutPlugins_NothingHappens()
    {
        PluginController controller = new([], _input, _time);

        Run(controller);

        Assert.Equal("Plugins (9): No plugins", controller.GetStatusText());
        Assert.False(controller.IsEngaged);
        Assert.Equal('9', controller.Key);
    }

    // The sample plugin is loaded from a folder, as NEXA does it with the folder plugins
    [Fact]
    public void TheSamplePlugin_IsLoadedAndWaves()
    {
        string folder = Directory.CreateTempSubdirectory("nexa-plugins-").FullName;
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "NEXA.Plugins.Sample.dll"), Path.Combine(folder, "NEXA.Plugins.Sample.dll"));

            // Many plugins bring their own copy of the contract. NEXA must still use its own, or it would not know the plugin.
            File.Copy(Path.Combine(AppContext.BaseDirectory, "NEXA.Plugins.dll"), Path.Combine(folder, "NEXA.Plugins.dll"));
            File.WriteAllText(Path.Combine(folder, "broken.dll"), "not a program");

            IGesturePlugin plugin = Assert.Single(PluginLoader.Load(folder));
            Assert.Equal("Wave", plugin.Name);

            PluginController controller = new([plugin], _input, _time);
            for (int i = 0; i < 40; i++)
            {
                float x = 640 + (i / 5 % 2 == 0 ? 1 : -1) * (i % 5) * 20;
                NEXA.Domain.Tracking.Hand.TrackedHand hand = HandPoses.Create(HandPose.Open, x);
                hand.IsPrimary = true;
                Run(controller, hand);
            }

            controller.Render(new FrameContext(_frame, [], null));
            Assert.True(Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)) > 100, "The wave was not recognized");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void OnlyClassesThatNexaCanCreate_ArePlugins()
    {
        Assert.True(PluginLoader.IsPlugin(typeof(RecordingPlugin)));
        Assert.False(PluginLoader.IsPlugin(typeof(AbstractPlugin)));
        Assert.False(PluginLoader.IsPlugin(typeof(PluginWithSettings)));
        Assert.False(PluginLoader.IsPlugin(typeof(IGesturePlugin)));
        Assert.False(PluginLoader.IsPlugin(typeof(string)));
    }

    [Fact]
    public void WithoutAFolder_NoPluginIsLoaded()
    {
        Assert.Empty(PluginLoader.Load(Path.Combine(Path.GetTempPath(), $"nexa-missing-{Guid.NewGuid()}")));
    }

    private void Run(PluginController controller, params NEXA.Domain.Tracking.Hand.TrackedHand[] hands)
    {
        _time.Advance(TimeSpan.FromMilliseconds(33));
        controller.Process(new FrameContext(_frame, [.. hands], null));
    }

    private sealed class RecordingPlugin : IGesturePlugin
    {
        public List<PluginFrame> Frames { get; } = [];

        public string? Keys { get; set; }

        public string? Message { get; set; }

        public int Resets { get; private set; }

        public string Name => "Recording";

        public void OnFrame(PluginFrame frame, IPluginActions actions)
        {
            Frames.Add(frame);
            if (Keys != null)
            {
                actions.PressKeys(Keys);
            }

            if (Message != null)
            {
                actions.ShowMessage(Message);
            }
        }

        public void Reset() => Resets++;
    }

    // An abstract class can have a public constructor, but it can never be created
    private abstract class AbstractPlugin : IGesturePlugin
    {
        public AbstractPlugin()
        {
        }

        public string Name => "Abstract";

        public abstract void OnFrame(PluginFrame frame, IPluginActions actions);

        public void Reset()
        {
        }
    }

    private sealed class PluginWithSettings(string name) : IGesturePlugin
    {
        public string Name => name;

        public void OnFrame(PluginFrame frame, IPluginActions actions)
        {
        }

        public void Reset()
        {
        }
    }

    private sealed class FailingPlugin : IGesturePlugin
    {
        public int Calls { get; private set; }

        public int FailEvery { get; set; } = 1;

        public string Name => "Failing";

        public void OnFrame(PluginFrame frame, IPluginActions actions)
        {
            Calls++;
            if (Calls % FailEvery == 0)
            {
                throw new InvalidOperationException("A mistake in the plugin");
            }
        }

        public void Reset()
        {
        }
    }
}
