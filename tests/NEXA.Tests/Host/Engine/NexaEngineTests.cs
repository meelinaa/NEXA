using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Tracking.Hand;
using NEXA.Engine;
using NEXA.Presentation.Overlays;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Host.Engine;

/// <summary>
/// Tests the real main loop together with all gestures. Only the hardware, the recognition and the clock are simulated.
/// </summary>
[UnusualNumbers]
public sealed class NexaEngineTests : IDisposable
{
    private readonly EngineHarness _app = new();

    public void Dispose()
    {
        _app.Dispose();
    }

    [Fact]
    public void Run_WithAPointingHand_MovesTheCursorAndClicksOnce()
    {
        bool finishedNormally = _app.RunFrames(180, HandPoses.Create(HandPose.Pointing));

        Assert.True(finishedNormally);
        Assert.True(_app.Vision.IsWarmedUp);
        Assert.True(_app.Input.CursorMoveCount > 100, $"The cursor only moved {_app.Input.CursorMoveCount} times.");
        Assert.Equal(1, _app.Input.ClickCount);
    }

    [Fact]
    public void Run_WithTwoHands_LocksThePc()
    {
        HandPose[] sequence = [HandPose.Open, HandPose.Fist, HandPose.Open, HandPose.Fist];
        _app.Vision.GetHands = frame => ShowBothHands(sequence[Math.Min((frame - 1) / 6, 3)]);
        _app.Keyboard.GetKey = () => _app.Vision.ProcessedFrames >= 30 ? 'q' : -1;

        _app.Run();

        Assert.True(_app.Input.IsWorkstationLocked);
    }

    // The program in front switches the pointer off, and the HUD names the profile
    [Fact]
    public void AProfile_SwitchesGesturesOff_AndIsShownInTheHud()
    {
        NexaConfiguration configuration = new();
        configuration.Profiles.Add(new ProfileOptions { App = "slides", Off = ["Mouse"] });
        using EngineHarness withProfile = new(
            configure: (services, _) => services.AddSingleton<IForegroundApp>(new FixedForegroundApp("slides")),
            configuration: configuration);

        withProfile.RunFrames(10, HandPoses.Create(HandPose.Pointing));
        _app.RunFrames(10, HandPoses.Create(HandPose.Pointing));

        Assert.Equal(0, withProfile.Input.CursorMoveCount);
        using Mat lineWith = new(withProfile.Display.LastImage!, new Rect(250, 36, 140, 16));
        using Mat lineWithout = new(_app.Display.LastImage!, new Rect(250, 36, 140, 16));
        Assert.True(Cv2.Norm(lineWith) > Cv2.Norm(lineWithout) + 100);
    }

    private sealed class FixedForegroundApp(string name) : IForegroundApp
    {
        public string? ProcessName => name;
    }

    [Fact]
    public void WithFeedbackOnTheDesktop_TheRingAppearsThere()
    {
        NexaConfiguration configuration = new();
        configuration.Gestures.ShowFeedbackOnDesktop = true;
        using EngineHarness app = new(configuration: configuration);

        app.RunFrames(20, HandPoses.Create(HandPose.Pointing));

        Assert.NotEmpty(app.Overlay.Shown);
        Assert.NotNull(app.Overlay.Shown[0]);
    }

    [Fact]
    public void TheKey4_StartsThePractice_AtTheBottomOfTheImage()
    {
        _app.Keyboard.GetKey = () => _app.Vision.ProcessedFrames switch
        {
            3 => '4',
            >= 10 => 'q',
            _ => -1
        };

        _app.Run();

        using Mat bottom = new(_app.Display.LastImage!, new Rect(0, 610, 1280, 110));
        using Mat text = new();
        Cv2.InRange(bottom, new Scalar(100, 235, 160), new Scalar(140, 255, 200), text);
        Assert.True(Cv2.CountNonZero(text) > 100);
    }

    // A button that NEXA pressed must not stay pressed after NEXA has ended
    [Fact]
    public void Ending_ReleasesAPressedMouseButton()
    {
        bool wasDown = false;
        _app.Vision.GetHands = frame => [HandPoses.Create(frame <= 10 ? HandPose.Pointing : HandPose.PointingPinch)];
        _app.Keyboard.GetKey = () =>
        {
            wasDown |= _app.Input.IsLeftButtonDown;
            return _app.Vision.ProcessedFrames >= 40 ? 'q' : -1;
        };

        _app.Run();

        Assert.True(wasDown);
        Assert.False(_app.Input.IsLeftButtonDown);
    }

    // Without images, nobody sees that a button is pressed. It is released before the waiting screen appears.
    [Fact]
    public void WhenTheVideoStops_APressedMouseButtonIsReleased()
    {
        bool wasDown = false;
        bool releasedWithoutFrames = false;
        _app.Vision.GetHands = frame => [HandPoses.Create(frame <= 10 ? HandPose.Pointing : HandPose.PointingPinch)];
        _app.Keyboard.GetKey = () =>
        {
            wasDown |= _app.Input.IsLeftButtonDown;
            if (_app.Vision.ProcessedFrames < 40)
            {
                return -1;
            }

            _app.Source.HasFrames = false;
            _app.Time.Advance(TimeSpan.FromMilliseconds(100));
            releasedWithoutFrames = !_app.Input.IsLeftButtonDown;
            return releasedWithoutFrames && IsWaitingScreen() ? 'q' : -1;
        };

        _app.Run();

        Assert.True(wasDown);
        Assert.True(releasedWithoutFrames);
        Assert.InRange(_app.Vision.ProcessedFrames, 40, 42); // A frame that was already read may still follow
    }

    [Fact]
    public void EmergencyStop_StopsTheGesturesUntilPIsPressed()
    {
        int movesWhenStopped = -1;
        int movesBeforeContinuing = -1;
        _app.Vision.GetHands = _ => [HandPoses.Create(HandPose.Pointing)];
        _app.Keyboard.GetKey = () =>
        {
            switch (_app.Vision.ProcessedFrames)
            {
                case 20:
                    _app.Hotkey.Press();
                    movesWhenStopped = _app.Input.CursorMoveCount;
                    break;

                case 30:
                    _app.Hotkey.Press(); // Pressing it again must not switch the gestures on
                    break;

                case 90 when movesBeforeContinuing < 0:
                    movesBeforeContinuing = _app.Input.CursorMoveCount;
                    return 'p';
            }

            return _app.Vision.ProcessedFrames >= 110 ? 'q' : -1;
        };

        _app.Run();

        Assert.True(movesWhenStopped > 0);
        Assert.Equal(movesWhenStopped, movesBeforeContinuing);
        Assert.True(_app.Input.CursorMoveCount > movesBeforeContinuing);
        Assert.Equal(0, _app.Input.ClickCount); // The pointing hand was visible long enough, but mostly during the stop
    }

    // It is at the top, because the bottom of a high image can be outside the screen.
    [Fact]
    public void EmergencyStop_ShowsABannerAtTheTop()
    {
        List<bool> banners = [];
        _app.Vision.OnFrame = _ =>
        {
            if (_app.Display.LastImage != null && !IsWaitingScreen())
            {
                Vec3b corner = _app.Display.LastImage.At<Vec3b>(5, 5);
                banners.Add(corner is { Item0: 0, Item1: 0, Item2: 170 });
            }

            if (_app.Vision.ProcessedFrames == 5)
            {
                _app.Hotkey.Press();
            }
        };

        _app.RunFrames(8);

        Assert.Equal([false, false, false, false], banners[..4]);
        Assert.All(banners[4..], Assert.True);
    }

    // For example, when another program already uses the same keys.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hotkey_IsOptional_AndReleasedAtTheEnd(bool isAvailable)
    {
        bool wasRegistered = false;
        _app.Hotkey.IsAvailable = isAvailable;
        _app.Vision.OnFrame = _ => wasRegistered = _app.Hotkey.IsRegistered;

        Assert.True(_app.RunFrames(3));

        Assert.Equal(isAvailable, wasRegistered);
        Assert.False(_app.Hotkey.IsRegistered);
    }

    [Fact]
    public void Run_WhenTheSourceCannotBeOpened_ReturnsFalse()
    {
        _app.Source.CanBeOpened = false;

        Assert.False(_app.Run());

        Assert.Equal(0, _app.Vision.ProcessedFrames);
        Assert.Equal(0, _app.Display.ShownImages);
    }

    // An error used to end NEXA.
    [Fact]
    public void Run_WhenTheRecognitionFails_ContinuesWithoutHands()
    {
        Dictionary<int, int> movesAfterFrame = [];
        _app.Vision.GetHands = frame => frame is > 20 and <= 60
            ? throw new InvalidOperationException("Test")
            : [HandPoses.Create(HandPose.Pointing)];
        _app.Keyboard.GetKey = () =>
        {
            movesAfterFrame[_app.Vision.ProcessedFrames] = _app.Input.CursorMoveCount;
            return _app.Vision.ProcessedFrames >= 90 ? 'q' : -1;
        };

        Assert.True(_app.Run());

        Assert.True(movesAfterFrame[20] > 0);
        Assert.Equal(movesAfterFrame[20], movesAfterFrame[60]);
        Assert.True(movesAfterFrame[90] > movesAfterFrame[60]);
        Assert.True(_app.Display.ShownImages >= 90); // The camera image stays visible during the errors
    }

    [Fact]
    public void Run_MirrorsTheImage()
    {
        using (Mat left = new(_app.Source.Image, new Rect(0, 0, 640, 720)))
        {
            left.SetTo(Scalar.All(255));
        }

        List<(byte Left, byte Right)> pixels = [];
        _app.Vision.OnFrame = frame => pixels.Add((frame.At<Vec3b>(360, 10).Item0, frame.At<Vec3b>(360, 1270).Item0));

        _app.RunFrames(3);

        Assert.Equal([(40, 255), (40, 255), (40, 255)], pixels);
    }

    [Theory]
    [InlineData('q')]
    [InlineData('Q')]
    [InlineData(27)]
    public void Run_EndsWithTheExitKeys_EvenWithoutFrames(int key)
    {
        _app.Source.HasFrames = false;
        _app.Keyboard.GetKey = () => key;

        Assert.True(_app.Run());
        Assert.Equal(0, _app.Vision.ProcessedFrames);
    }

    // The next frame used to open the window again.
    [Fact]
    public void Run_WhenTheWindowIsClosed_Ends()
    {
        _app.Keyboard.GetKey = () =>
        {
            _app.Display.IsClosed = _app.Vision.ProcessedFrames >= 3;
            return -1;
        };

        Assert.True(_app.Run());
        Assert.Equal(3, _app.Vision.ProcessedFrames);
    }

    [Fact]
    public void Run_WhenCancelled_EndsNormally()
    {
        using CancellationTokenSource cancellation = new();
        _app.Vision.OnFrame = _ => cancellation.Cancel();

        Assert.True(_app.RunUntil(cancellation.Token));
        Assert.Equal(1, _app.Vision.ProcessedFrames);
    }

    [Fact]
    public void Run_WithoutFrames_ShowsTheWaitingScreenOnce()
    {
        _app.Source.HasFrames = false;
        int polls = 0;
        _app.Keyboard.GetKey = () =>
        {
            _app.Time.Advance(TimeSpan.FromSeconds(1));
            return ++polls >= 5 ? 'q' : -1;
        };

        _app.Run();

        Assert.Equal(1, _app.Display.ShownImages);
    }

    // The key 0 shows the overview of all gestures on top of the camera image
    [Fact]
    public void TheKey0_ShowsTheOverviewOnTopOfTheCameraImage()
    {
        int polls = 0;
        _app.Keyboard.GetKey = () => ++polls == 1 ? '0' : _app.Vision.ProcessedFrames >= 3 ? 'q' : -1;

        _app.Run();

        // The gray test image (40) is darkened by the panel of the overview
        using Mat center = new(_app.Display.LastImage!, new Rect(400, 250, 480, 220));
        Assert.InRange(center.Mean().Val0, 1, 32);
    }

    // An earlier version mirrored this screen together with the camera image, so nobody could read it.
    [Fact]
    public void Run_WhileWaiting_ShowsTheWaitingScreenUnmirrored()
    {
        _app.Source.HasFrames = false;
        _app.Keyboard.GetKey = () => _app.Display.ShownImages > 0 ? 'q' : -1;

        _app.Run();

        using Mat expected = WaitingScreenRenderer.Create(_app.Source.Name);
        Assert.Equal(0, Cv2.Norm(expected, _app.Display.LastImage!));
    }

    // When the video stops, the last image must not stay visible as if everything was working.
    [Fact]
    public void Run_WhenTheVideoStops_ShowsTheWaitingScreen_AndContinuesAfterwards()
    {
        int? framesBeforeTheGap = null;
        _app.Keyboard.GetKey = () =>
        {
            if (framesBeforeTheGap != null)
            {
                // Show a few more frames after the gap
                return _app.Vision.ProcessedFrames >= framesBeforeTheGap + 3 ? 'q' : -1;
            }

            if (_app.Vision.ProcessedFrames >= 5)
            {
                _app.Source.HasFrames = false;
                _app.Time.Advance(TimeSpan.FromMilliseconds(100));

                if (IsWaitingScreen())
                {
                    framesBeforeTheGap = _app.Vision.ProcessedFrames;
                    _app.Source.HasFrames = true;
                }
            }

            return -1;
        };

        _app.Run();

        Assert.NotNull(framesBeforeTheGap);
        Assert.False(IsWaitingScreen());
    }

    [Fact]
    public void Run_DuringAShortPause_KeepsTheLastFrame()
    {
        TimeSpan pause = TimeSpan.Zero;
        _app.Keyboard.GetKey = () =>
        {
            if (_app.Vision.ProcessedFrames < 5)
            {
                return -1;
            }

            // Less than the time after which the waiting screen is shown
            _app.Source.HasFrames = false;
            pause += TimeSpan.FromMilliseconds(40);
            _app.Time.Advance(TimeSpan.FromMilliseconds(40));
            return pause >= NexaEngine.SignalTimeout - TimeSpan.FromMilliseconds(40) ? 'q' : -1;
        };

        _app.Run();

        Assert.False(IsWaitingScreen());
    }

    // OpenCV windows may only be used from one thread. An earlier version used three.
    [Fact]
    public void Run_UsesTheWindowAndTheKeysOnTheCallingThread()
    {
        _app.RunFrames(20);

        Assert.Equal([Environment.CurrentManagedThreadId], _app.Display.ThreadIds);
        Assert.Equal([Environment.CurrentManagedThreadId], _app.Keyboard.ThreadIds);
    }

    // An earlier version used 188 different images for 202 frames, because skipped images were not reused.
    [Fact]
    public void Run_ReusesTheSameThreeImages()
    {
        HashSet<IntPtr> images = [];
        _app.Vision.OnFrame = frame => images.Add(frame.Data);

        _app.RunFrames(100);

        Assert.Equal(3, images.Count);
    }

    [Fact]
    public void Run_StopsReadingTheCameraBeforeItReturns()
    {
        _app.RunFrames(3);
        int readCalls = _app.Source.ReadCalls;

        Thread.Sleep(100); // Enough for several more calls

        Assert.Equal(readCalls, _app.Source.ReadCalls);
    }

    [Fact]
    public void Run_WithTheRealModels_FindsNoHandsInAnEmptyImage()
    {
        using EngineHarness app = new(useRealVision: true);
        app.Keyboard.GetKey = () => app.Display.ShownImages >= 5 ? 'q' : -1;

        Assert.True(app.Run());

        Assert.Equal(0, app.Input.CursorMoveCount);
        Assert.Equal(new Size(1280, 720), app.Display.LastImage!.Size());
    }

    // From the camera image to the Windows action. Only the hardware and Windows are replaced. NEXA shows the image
    // like a mirror, so a hand that moves to the right in the camera image moves the cursor to the left.
    [Fact]
    public void Run_WithTheRealModels_ADrawnHandMovesTheCursor()
    {
        using EngineHarness app = new(useRealVision: true);
        int middleX = 0;

        RunWithImages(app, frames: 60, (image, frame) =>
        {
            middleX = frame == 30 ? app.Input.CursorX : middleX;
            DrawnHand.Draw(image, HandPose.Pointing, frame < 30 ? 500 : 800, 450, size: 150);
        });

        Assert.True(app.Input.CursorMoveCount > 40, $"The cursor only moved {app.Input.CursorMoveCount} times.");
        Assert.True(app.Input.CursorX < middleX - 300, $"The cursor moved from {middleX} to {app.Input.CursorX}.");
    }

    [Fact]
    public void Run_WithTheRealModels_DrawnHandsLockThePc()
    {
        using EngineHarness app = new(useRealVision: true);
        HandPose[] sequence = [HandPose.Open, HandPose.Fist, HandPose.Open, HandPose.Fist];

        RunWithImages(app, frames: 60, (image, frame) =>
        {
            HandPose pose = sequence[Math.Min(frame / 10, 3)];
            DrawnHand.Draw(image, pose, 380, 400, size: 90);
            DrawnHand.Draw(image, pose, 900, 400, size: 90, isMirrored: true);
        });

        Assert.True(app.Input.IsWorkstationLocked);
        Assert.Equal(0, app.Input.CursorMoveCount);
    }

    // The background of the waiting screen is darker than the test image. Nothing else is drawn in this corner.
    private bool IsWaitingScreen()
    {
        return _app.Display.LastImage == null || _app.Display.LastImage.At<Vec3b>(719, 1279).Item0 == 25;
    }

    /// <summary>
    /// Shows a new image in every frame. The camera runs at 30 FPS.
    /// </summary>
    private static void RunWithImages(EngineHarness app, int frames, Action<Mat, int> draw)
    {
        int frame = 0;
        app.Display.ImageShown = () =>
        {
            frame++;
            app.Time.Advance(GestureSimulator.FrameTime);
            app.Source.Draw(image => draw(image, frame));
            app.Source.AllowFrame();
        };
        app.Keyboard.GetKey = () => frame >= frames ? 'q' : -1;

        Assert.True(app.Run());
    }

    private static TrackedHand[] ShowBothHands(HandPose pose)
    {
        return [HandPoses.Create(pose, 420), HandPoses.Create(pose, 860)];
    }

    // The settings window changes the file. The main loop takes it over between two frames.
    [Fact]
    public void TheMainLoop_TakesChangedSettingsOver()
    {
        using EngineHarness harness = new();
        DwellClickState dwell = harness.Get<DwellClickDetector>().DwellState;
        dwell.RequiredDwellSeconds = 5;
        harness.Get<LiveSettings>().NotifyChanged();

        harness.RunFrames(2);

        Assert.Equal(new GestureOptions().DwellClickMilliseconds / 1000.0, dwell.RequiredDwellSeconds);
    }

}
