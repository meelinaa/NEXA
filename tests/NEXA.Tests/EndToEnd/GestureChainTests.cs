using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.EndToEnd;

/// <summary>
/// Tests how all gestures work together. Each test shows realistic hands to the complete gesture chain and checks
/// the resulting Windows actions. Testing a single detector does not reveal when gestures block each other.
/// </summary>
[UnusualNumbers]
public sealed class GestureChainTests : IDisposable
{
    private static readonly WindowId Window = new(0x1000);

    private readonly GestureSimulator _simulator = new();

    public void Dispose()
    {
        _simulator.Dispose();
    }

    // ---------------------------------------------------------------- Mouse

    [Fact]
    public void Pointing_MovesTheCursorAndClicksOnce()
    {
        _simulator.ShowFor(6, HandPoses.Create(HandPose.Pointing));

        Assert.True(_simulator.Input.CursorMoveCount > 100);
        Assert.Equal(1, _simulator.Input.ClickCount);
        Assert.Equal("Mouse", _simulator.ActiveGesture);
    }

    [Fact]
    public void MovingPointer_DoesNotClick()
    {
        for (int i = 0; i < 90; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Pointing, 400 + 5 * i));
        }

        Assert.Equal(0, _simulator.Input.ClickCount);
    }

    // An old, less strict rule treated this hand as pointing.
    [Theory]
    [InlineData(HandPose.OpenSideways)]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.HalfClosed)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.L)]
    public void OtherPoses_NeverMoveTheCursor(HandPose pose)
    {
        _simulator.ShowFor(1, HandPoses.Create(pose));

        Assert.Equal(0, _simulator.Input.CursorMoveCount);
        Assert.NotEqual("Mouse", _simulator.ActiveGesture);
    }

    [Fact]
    public void DisabledMouse_DoesNotBlockOtherGestures()
    {
        _simulator.Controllers.Mouse.Enabled = false;

        _simulator.ShowFor(1, HandPoses.Create(HandPose.Pointing));

        Assert.Null(_simulator.ActiveGesture);
        Assert.Equal(0, _simulator.Input.CursorMoveCount);
    }

    // -------------------------------------------------------- Pinch clicks

    // After the pinch, the resting pointer must not click a second time by dwelling
    [Fact]
    public void AShortPinch_ClicksOnce_WhereThePointerStood()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        (int X, int Y) before = (_simulator.Input.CursorX, _simulator.Input.CursorY);

        _simulator.ShowFor(0.15, HandPoses.Create(HandPose.PointingPinch, 600));
        _simulator.ShowFor(3, HandPoses.Create(HandPose.Pointing, 600));

        Assert.Equal([before], _simulator.Input.ClickPositions);
        Assert.Equal(0, _simulator.Input.PressCount);
    }

    [Fact]
    public void TwoShortPinches_ClickTwiceAtTheSamePlace()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.12, HandPoses.Create(HandPose.PointingPinch, 600));
        _simulator.ShowFor(0.12, HandPoses.Create(HandPose.Pointing, 610));
        _simulator.ShowFor(0.12, HandPoses.Create(HandPose.PointingPinch, 620));
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Pointing, 620));

        Assert.Equal(2, _simulator.Input.ClickPositions.Count);
        Assert.Equal(_simulator.Input.ClickPositions[0], _simulator.Input.ClickPositions[1]);
    }

    [Fact]
    public void AHeldPinch_DragsWithoutAJump_AndDropsWhenItOpens()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.PointingPinch, 600));
        Assert.True(_simulator.Input.IsLeftButtonDown);
        int startX = _simulator.Input.CursorX;

        for (int i = 1; i <= 20; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.PointingPinch, 600 + 10 * i));
        }

        Assert.True(_simulator.Input.CursorX > startX + 100);
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Pointing, 800));

        Assert.False(_simulator.Input.IsLeftButtonDown);
        Assert.Equal((1, 1, 0), (_simulator.Input.PressCount, _simulator.Input.ReleaseCount, _simulator.Input.ClickCount));
    }

    // Pinching moves the fingertip a little. The pointer must stay where it was, also when the button is pressed.
    [Fact]
    public void APinch_DoesNotMoveThePointer_NeitherBeforeNorAfterPressingTheButton()
    {
        _simulator.ShowFor(0.6, HandPoses.Create(HandPose.Pointing, 640));
        int before = _simulator.Input.CursorX;

        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.PointingPinch, 600));
        Assert.Equal(before, _simulator.Input.CursorX);
        Assert.False(_simulator.Input.IsLeftButtonDown);

        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.PointingPinch, 600));
        Assert.True(_simulator.Input.IsLeftButtonDown);
        Assert.InRange(_simulator.Input.CursorX, before - 15, before + 15);
        Assert.Contains("Dragging", _simulator.Controllers.Mouse.GetStatusText());
    }

    // If the dwell time ends exactly when a pinch starts, only the pinch clicks
    [Fact]
    public void ADwellClickAtTheStartOfAPinch_DoesNotClickToo()
    {
        int framesUntilDwellClick;
        using (GestureSimulator probe = new())
        {
            for (framesUntilDwellClick = 1; probe.Input.ClickCount == 0; framesUntilDwellClick++)
            {
                probe.ShowFrame(HandPoses.Create(HandPose.Pointing, 600));
            }
        }

        for (int i = 1; i < framesUntilDwellClick - 1; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Pointing, 600));
        }

        Assert.Equal(0, _simulator.Input.ClickCount);
        _simulator.ShowFor(0.15, HandPoses.Create(HandPose.PointingPinch, 600));
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Pointing, 600));

        Assert.Equal(1, _simulator.Input.ClickCount);
    }

    // A button that stayed pressed would turn every movement of the real mouse into dragging
    [Fact]
    public void TheEmergencyStop_ReleasesAPressedButton()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.PointingPinch, 600));
        Assert.True(_simulator.Input.IsLeftButtonDown);

        _simulator.EmergencyStop.Activate();
        _simulator.ShowFrame(HandPoses.Create(HandPose.PointingPinch, 600));

        Assert.False(_simulator.Input.IsLeftButtonDown);
    }

    [Fact]
    public void AGapInTheVideo_ReleasesAPressedButton()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.PointingPinch, 600));

        _simulator.Time.Advance(TimeSpan.FromSeconds(1));
        _simulator.ShowFrame(HandPoses.Create(HandPose.PointingPinch, 600));

        Assert.False(_simulator.Input.IsLeftButtonDown);
    }

    [Fact]
    public void TheThumbOnTheMiddleFinger_ClicksRight()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.ThumbOnMiddle, 600));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing, 600));

        Assert.Equal(1, _simulator.Input.RightClickCount);
        Assert.Equal(0, _simulator.Input.ClickCount);
    }

    [Fact]
    public void WithoutPinchClicks_APinchOnlyMovesThePointer()
    {
        _simulator.Controllers.Mouse.Buttons.Enabled = false;

        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.12, HandPoses.Create(HandPose.PointingPinch, 600));
        _simulator.ShowFor(0.6, HandPoses.Create(HandPose.Pointing, 700));

        Assert.Equal((0, 0), (_simulator.Input.ClickCount, _simulator.Input.PressCount));
    }

    // ------------------------------------------------------------ Scrolling

    [Theory]
    [InlineData(-1, -1)] // Moving the hand up scrolls down
    [InlineData(1, 1)]
    public void SwipeAfterPointing_Scrolls(int movement, int expectedSign)
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing));
        Swipe(movement);
        _simulator.ShowFor(1);

        Assert.Equal(expectedSign, Math.Sign(_simulator.Input.TotalScrollDelta));
    }

    [Fact]
    public void SwipeWithoutPointingFirst_DoesNotScroll()
    {
        Swipe(-1);
        _simulator.ShowFor(1);

        Assert.Equal(0, _simulator.Input.TotalScrollDelta);
    }

    [Fact]
    public void SwipeTooLongAfterPointing_DoesNotScroll()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing));
        _simulator.ShowFor(3.5);
        Swipe(-1);
        _simulator.ShowFor(1);

        Assert.Equal(0, _simulator.Input.TotalScrollDelta);
    }

    [Fact]
    public void AfterAnInterruption_ScrollingDoesNotContinue()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing));
        Swipe(-1);
        _simulator.ShowFor(2, HandPoses.Create(HandPose.Pointing));
        int deltaAfterPointing = _simulator.Input.TotalScrollDelta;

        _simulator.ShowFor(2);

        Assert.NotEqual(0, deltaAfterPointing);
        Assert.Equal(deltaAfterPointing, _simulator.Input.TotalScrollDelta);
    }

    // ------------------------------------------------------------ Undo/Redo

    [Theory]
    [InlineData(-70, 1, 0)]
    [InlineData(70, 0, 1)]
    public void TurnedPeaceHand_TriggersUndoOrRedoOnce(double degrees, int expectedUndo, int expectedRedo)
    {
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Peace));
        for (int i = 1; i <= 10; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Peace, rotation: degrees * i / 10));
        }

        Assert.Equal((expectedUndo, expectedRedo), (_simulator.Input.UndoCount, _simulator.Input.RedoCount));
        Assert.Equal(0, _simulator.Input.CursorMoveCount);
    }

    [Fact]
    public void AfterAnInterruption_AStillPeaceHandDoesNothing()
    {
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Peace));
        _simulator.ShowFor(1, HandPoses.Create(HandPose.Pointing));
        _simulator.ShowFor(1, HandPoses.Create(HandPose.Peace, rotation: 60));

        Assert.Equal((0, 0), (_simulator.Input.UndoCount, _simulator.Input.RedoCount));
    }

    // While both hands are at the ears, the undo gesture does not see the turning hand. It must not continue
    // with the old angle afterwards.
    [Fact]
    public void AfterATwoHandGesture_AStillPeaceHandDoesNothing()
    {
        _simulator.Face = CreateFace(640, 350);
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Peace, 580, 330, 60));
        Assert.Equal("CircleUndo", _simulator.ActiveGesture);

        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Peace, 560, 330, 60, rotation: 60), Open(760, 330, 60));
        Assert.Equal("HearNoEvil", _simulator.ActiveGesture);
        _simulator.ShowFor(1, HandPoses.Create(HandPose.Peace, 560, 330, 60, rotation: 60));

        Assert.Equal((0, 0), (_simulator.Input.UndoCount, _simulator.Input.RedoCount));
    }

    // ------------------------------------------------------------- Monitors

    // The second monitor is to the left of the primary one.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, -1920)]
    public void ThePointer_OnlyReachesTheOtherMonitorsIfTheyAreSwitchedOn(bool useAllMonitors, int expectedX)
    {
        using GestureSimulator simulator = new(useAllMonitors: useAllMonitors);
        simulator.Input.Monitors = [new Rectangle(0, 0, 1920, 1080), new Rectangle(-1920, 0, 1920, 1080)];

        simulator.ShowFor(2, HandPoses.CreateAtFingertip(HandPose.Pointing, 100, 360));

        Assert.Equal(expectedX, simulator.Input.CursorX);
    }

    [Fact]
    public void AHeldWindow_CanBeMovedToAnotherMonitor()
    {
        using GestureSimulator simulator = new(useAllMonitors: true);
        simulator.Input.Monitors = [new Rectangle(0, 0, 1920, 1080), new Rectangle(-1920, 0, 1920, 1080)];
        simulator.Input.WindowAtEveryPosition = Window;

        simulator.ShowFor(2.3, HandPoses.Create(HandPose.Fist, 800));
        Assert.True(simulator.Input.Windows[Window].Area.Left >= 0);

        for (int x = 800; x >= 400; x -= 10)
        {
            simulator.ShowFrame(HandPoses.Create(HandPose.Fist, x));
            Assert.False(simulator.Controllers.WindowGrab.State.IsSnapped); // The edge between both monitors is ignored
        }

        simulator.ShowFor(0.5, HandPoses.Create(HandPose.Fist, 400));
        Assert.True(simulator.Input.Windows[Window].Area.Right <= 0);
    }

    // --------------------------------------------------------------- Volume

    [Theory]
    [InlineData(30)]
    [InlineData(-30)]
    public void TurnedL_ChangesTheVolumeSlowly(double degrees)
    {
        float start = _simulator.Audio.GetMasterVolume();
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.L));

        float previous = start;
        for (int i = 0; i < 60; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.L, rotation: degrees));
            float current = _simulator.Audio.GetMasterVolume();
            Assert.True(Math.Abs(current - previous) <= 0.0201f, $"The volume changed from {previous:P0} to {current:P0} in one frame.");
            previous = current;
        }

        // Turning by 75 degrees covers the whole range.
        Assert.Equal(start + degrees / 75.0, previous, 2);
    }

    [Fact]
    public void AfterAnInterruption_AStillHandDoesNotChangeTheVolume()
    {
        _simulator.Audio.SetMasterVolume(0.3f);
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.L));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing));

        _simulator.ShowFor(2, HandPoses.Create(HandPose.L, rotation: 40));

        Assert.Equal(0.3f, _simulator.Audio.GetMasterVolume(), 3);
    }

    // A two-hand gesture takes over immediately, while the hand still shows an L. The volume control does not
    // see the hand during this time, so it must not continue with the old angle afterwards.
    [Fact]
    public void AfterATwoHandGesture_AStillHandDoesNotChangeTheVolume()
    {
        _simulator.Audio.SetMasterVolume(0.3f);
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.L, 400));
        Assert.Equal("Volume", _simulator.ActiveGesture);

        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.L, 400, rotation: 40), HandPoses.Create(HandPose.L, 900));
        Assert.Equal("TwoHand", _simulator.ActiveGesture);
        _simulator.ShowFor(2, HandPoses.Create(HandPose.L, 400, rotation: 40));

        Assert.Equal(0.3f, _simulator.Audio.GetMasterVolume(), 3);
    }

    [Fact]
    public void WithTwoHands_TheVolumeStaysTheSame()
    {
        float start = _simulator.Audio.GetMasterVolume();
        TrackedHand other = HandPoses.Create(HandPose.HalfClosed, x: 1000);

        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.L, x: 300), other);
        _simulator.ShowFor(1, HandPoses.Create(HandPose.L, x: 300, rotation: 40), other);

        Assert.Equal(start, _simulator.Audio.GetMasterVolume());
    }

    // The test object also reacts to a held fist, and then to the L. If it kept the control, the volume would not work.
    [Fact]
    public void TheDemoObject_DoesNotBlockTheVolume()
    {
        using GestureSimulator simulator = new(showDemoObject: true);
        float start = simulator.Audio.GetMasterVolume();

        simulator.ShowFor(2.5, HandPoses.Create(HandPose.Fist));
        Assert.True(simulator.Controllers.VirtualObject!.GrabState.Active);

        simulator.ShowFor(0.3, HandPoses.Create(HandPose.L));
        simulator.ShowFor(1, HandPoses.Create(HandPose.L, rotation: 30));

        Assert.True(simulator.Audio.GetMasterVolume() > start + 0.2f);
    }

    // ----------------------------------------------------- Two-hand gestures

    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    [InlineData(40)]
    public void Clapping_TogglesPlayPauseOnce(int frames)
    {
        _simulator.Face = CreateFace(640, 80);
        _simulator.ShowFrames(10, Open(420), Open(860));

        _simulator.ShowFrames(frames, Open(630), Open(650));

        Assert.Equal(1, _simulator.Input.MediaPlayPauseCount);
    }

    [Theory]
    [InlineData(HandPose.Pointing, 110)]
    [InlineData(HandPose.Open, 110)]
    public void PullingFingertipsApart_MaximizesTheWindow(HandPose pose, float size)
    {
        FocusWindow();
        (float Left, float Right)[] path = [(600, 680), (620, 660), (635, 645), (636, 644), (636, 644), (600, 680), (560, 720), (520, 760)];

        foreach ((float left, float right) in path)
        {
            _simulator.ShowFrame(
                HandPoses.CreateAtFingertip(pose, left, 300, size, rotation: 25),
                HandPoses.CreateAtFingertip(pose, right, 300, size, rotation: -25));
        }

        _simulator.ShowFor(
            2,
            HandPoses.CreateAtFingertip(pose, 520, 300, size, rotation: 25),
            HandPoses.CreateAtFingertip(pose, 760, 300, size, rotation: -25));

        Assert.Equal(new Rectangle(0, 0, 1920, 1080), _simulator.Input.Windows[Window].Area);
        Assert.Equal(1, _simulator.Input.MaximizeCount);
    }

    // The palm size is about 108 pixels. Within 300 ms (9 frames), both hands must move down by at least 40 % of it,
    // and at least 1.3 times as far down as to the side.
    [Theory]
    [InlineData(HandPose.Open, 18, 18, 0, true)]
    [InlineData(HandPose.Fist, 18, 18, 0, true)]
    [InlineData(HandPose.Open, 5, 5, 0, true)]
    [InlineData(HandPose.Open, 4, 4, 0, false)]
    [InlineData(HandPose.Open, 18, 0, 0, false)]
    [InlineData(HandPose.Open, 0, 18, 0, false)]
    [InlineData(HandPose.Open, 18, 1, 0, false)] // A hand is never completely still
    [InlineData(HandPose.Open, 1, 18, 0, false)]
    [InlineData(HandPose.Open, -18, -18, 0, false)]
    [InlineData(HandPose.Open, 18, 18, 13, true)]
    [InlineData(HandPose.Open, 18, 18, 15, false)]
    public void MovingBothHandsStraightDown_MinimizesTheWindow(
        HandPose pose, float leftPerFrame, float rightPerFrame, float sidewaysPerFrame, bool isMinimized)
    {
        FocusWindow();
        _simulator.Face = CreateFace(640, 60);
        for (int i = 0; i < 18; i++)
        {
            int moved = Math.Max(0, i - 5);
            _simulator.ShowFrame(
                HandPoses.Create(pose, 500 + sidewaysPerFrame * moved, 300 + leftPerFrame * moved),
                HandPoses.Create(pose, 680 + sidewaysPerFrame * moved, 300 + rightPerFrame * moved));
        }

        Assert.Equal(isMinimized, _simulator.Input.Windows[Window].Area.X == -32000);
    }

    [Fact]
    public void MovingOnlyOneVisibleHandDown_DoesNothing()
    {
        FocusWindow();
        _simulator.Face = CreateFace(640, 60);
        for (int i = 0; i < 18; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Open, 560, 300 + 18 * Math.Max(0, i - 5)));
        }

        Assert.Equal(new Rectangle(100, 100, 800, 600), _simulator.Input.Windows[Window].Area);
    }

    [Fact]
    public void DoubleL_TakesOneScreenshot()
    {
        _simulator.ShowFor(2.3, HandPoses.Create(HandPose.L, 560), HandPoses.Create(HandPose.L, 600));

        Assert.Equal(1, _simulator.Screenshots.CaptureCount);
        Assert.Contains("saved", _simulator.Controllers.TwoHand.GetStatusText());
    }

    // A peace sign used to count as an L.
    [Theory]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Open)]
    public void OtherPairsOfHands_TakeNoScreenshot(HandPose pose)
    {
        _simulator.ShowFor(2.5, HandPoses.Create(pose, 560), HandPoses.Create(pose, 600));

        Assert.Equal(0, _simulator.Screenshots.CaptureCount);
    }

    [Fact]
    public void FailedScreenshot_IsShownAsAnError()
    {
        _simulator.Screenshots.ShouldSucceed = false;

        _simulator.ShowFor(2.3, HandPoses.Create(HandPose.L, 560), HandPoses.Create(HandPose.L, 600));

        Assert.Equal(1, _simulator.Screenshots.CaptureCount);
        Assert.Contains("failed", _simulator.Controllers.TwoHand.GetStatusText());
        Assert.DoesNotContain("saved", _simulator.Controllers.TwoHand.GetStatusText());
    }

    // -------------------------------------------------- PC lock and sound mute

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpenFistOpenFist_LocksThePc_WithAndWithoutAFace(bool withFace)
    {
        _simulator.Face = withFace ? CreateFace(640, 80) : null;

        ShowLockSequence();

        Assert.True(_simulator.Input.IsWorkstationLocked);
    }

    [Fact]
    public void LockSequence_WithOneHand_DoesNothing()
    {
        foreach (HandPose pose in new[] { HandPose.Open, HandPose.Fist, HandPose.Open, HandPose.Fist })
        {
            _simulator.ShowFrames(6, HandPoses.Create(pose));
        }

        Assert.False(_simulator.Input.IsWorkstationLocked);
    }

    [Fact]
    public void AfterTheMouse_TheLockSequenceStillWorks()
    {
        _simulator.ShowFor(1, HandPoses.Create(HandPose.Pointing, 400), HandPoses.Create(HandPose.Open, 900));

        ShowLockSequence();

        Assert.True(_simulator.Input.IsWorkstationLocked);
    }

    [Theory]
    [InlineData(300, 980)]
    [InlineData(450, 830)]
    [InlineData(200, 1100)]
    public void WithoutAFace_TwoFistsDoNotChangeTheSound(float leftX, float rightX)
    {
        _simulator.ShowFor(6, HandPoses.Create(HandPose.Fist, leftX), HandPoses.Create(HandPose.Fist, rightX));

        Assert.Equal(0, _simulator.Audio.MuteToggleCount);
    }

    [Fact]
    public void HandsAtTheEars_MuteTheSoundOnce()
    {
        _simulator.Face = new TrackedFace
        {
            MouthCenter = new Vector2(640, 420),
            MouthRadius = 45,
            LeftEar = new Vector2(780, 330),
            RightEar = new Vector2(500, 330),
            EarRadius = 60
        };

        _simulator.ShowFor(3.3, Open(800, 340, 80), Open(480, 340, 80));

        Assert.Equal(1, _simulator.Audio.MuteToggleCount);
        Assert.False(_simulator.Input.IsWorkstationLocked);
    }

    [Fact]
    public void OnlyOneHandAtAnEar_DoesNotChangeTheSound()
    {
        _simulator.Face = CreateFace(640, 350);

        // The left hand is at the ear, the right hand is far below the other ear.
        _simulator.ShowFor(3.3, Open(590, 330, 80), Open(1000, 650, 80));

        Assert.Equal(0, _simulator.Audio.MuteToggleCount);
    }

    [Fact]
    public void FourFingersAwayFromTheMouth_DoNotMuteTheMicrophone()
    {
        _simulator.Face = CreateFace(640, 150);

        _simulator.ShowFor(3.3, HandPoses.Create(HandPose.FourFingers, 640, 600));

        Assert.Equal(0, _simulator.Audio.MicMuteToggleCount);
    }

    [Fact]
    public void FourFingersAtTheMouth_MuteTheMicrophoneOnce()
    {
        TrackedHand hand = HandPoses.Create(HandPose.FourFingers, 640, 470);
        Vector2 fingertip = hand.SmoothedLandmarks2D[12];
        _simulator.Face = CreateFace(fingertip.X, fingertip.Y);

        _simulator.ShowFor(3.3, hand);

        Assert.Equal(1, _simulator.Audio.MicMuteToggleCount);
    }

    [Fact]
    public void MuteStates_AreReadAtTheStartAndKeptUpToDate()
    {
        FakeAudioSink audio = new();
        audio.SetMicrophoneMute(true);
        audio.SetMute(true);
        using GestureSimulator simulator = new(audio: audio);
        Assert.Contains("MUTED", simulator.Controllers.ShhhMute.GetStatusText());
        Assert.Contains("MUTED", simulator.Controllers.HearNoEvil.GetStatusText());

        audio.SetMicrophoneMute(false);
        audio.SetMute(false);
        simulator.ShowFor(1.1);

        Assert.Contains("On (", simulator.Controllers.ShhhMute.GetStatusText());
        Assert.Contains("On (", simulator.Controllers.HearNoEvil.GetStatusText());
    }

    // -------------------------------------------------------------- Windows

    [Fact]
    public void HeldWindow_CanBeDockedToTheLeftEdge()
    {
        GrabWindow();
        for (int i = 1; i <= 14; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Fist, 640 - 33 * i));
        }

        Assert.Equal(WindowSnapType.LeftHalf, _simulator.Controllers.WindowGrab.State.ActiveSnap);
        Assert.Equal(new Rectangle(0, 0, 960, 1080), _simulator.Input.Windows[Window].Area);
    }

    // Most of these windows reach the edge with their center, before the hand does. They used to undock again after
    // 10 frames, even if the hand did not move.
    [Theory]
    [InlineData(640, 0, 4, WindowSnapType.BottomHalf)]
    [InlineData(640, 0, -4, WindowSnapType.TopHalf)]
    [InlineData(1000, -4, 0, WindowSnapType.LeftHalf)]
    [InlineData(280, 4, 0, WindowSnapType.RightHalf)]
    public void ADockedWindow_StaysDockedWhileTheHandIsStill(float x, float moveX, float moveY, WindowSnapType expected)
    {
        WindowGrabState state = _simulator.Controllers.WindowGrab.State;
        float y = 360;
        GrabWindow(x);
        for (int i = 0; i < 180 && !state.IsSnapped; i++)
        {
            x += moveX;
            y += moveY;
            _simulator.ShowFrame(HandPoses.Create(HandPose.Fist, x, y));
        }

        for (int i = 0; i < 60; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Fist, x, y));
            Assert.Equal(expected, state.ActiveSnap);
        }
    }

    // The window used to move with every frame while its size was being changed.
    [Fact]
    public void SecondHandWithoutMovement_DoesNotMoveTheWindow()
    {
        GrabWindow();
        TrackedHand fist = HandPoses.Create(HandPose.Fist, 690);
        _simulator.ShowFor(2, fist);
        Rectangle before = _simulator.Input.Windows[Window].Area;

        _simulator.ShowFor(1, fist, HandPoses.Create(HandPose.L, 300));

        Assert.Equal(before, _simulator.Input.Windows[Window].Area);
    }

    [Fact]
    public void SecondHand_ResizesTheWindowAroundItsCenter_AndTheSizeStays()
    {
        GrabWindow();
        TrackedHand fist = HandPoses.Create(HandPose.Fist, 690);
        _simulator.ShowFor(2, fist);
        Rectangle before = _simulator.Input.Windows[Window].Area;

        _simulator.ShowFor(0.5, fist, WithFingerDistance(HandPoses.Create(HandPose.L, 300), 1.0f));
        _simulator.ShowFor(1.5, fist, WithFingerDistance(HandPoses.Create(HandPose.L, 300), 0.8f));
        Rectangle resized = _simulator.Input.Windows[Window].Area;
        _simulator.ShowFor(1, fist);
        Rectangle after = _simulator.Input.Windows[Window].Area;

        Assert.True(resized.Width < before.Width - 100, $"Expected a smaller window, but got {resized} instead of {before}.");
        Assert.Equal(before.X + before.Width / 2.0, resized.X + resized.Width / 2.0, 2.0);
        Assert.Equal(before.Y + before.Height / 2.0, resized.Y + resized.Height / 2.0, 2.0);
        Assert.Equal(resized, after);
    }

    [Fact]
    public void HeldWindow_CannotBeInterruptedByThePointer()
    {
        GrabWindow();

        _simulator.ShowFor(1, HandPoses.Create(HandPose.Fist), HandPoses.Create(HandPose.Pointing, 1000));

        Assert.Equal("WindowGrab", _simulator.ActiveGesture);
        Assert.Equal(0, _simulator.Input.CursorMoveCount);
    }

    // A fist is not meant to hold a window while the other hand is using the mouse.
    [Fact]
    public void WhilePointing_AFistOfTheOtherHandDoesNotGrabAWindow()
    {
        _simulator.Input.WindowAtEveryPosition = Window;

        _simulator.ShowFor(4, HandPoses.Create(HandPose.Pointing, 400), HandPoses.Create(HandPose.Fist, 900));

        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
    }

    // The time of the first fist must not count after another gesture was active.
    [Fact]
    public void AfterAnInterruption_TheFistMustBeHeldAgain()
    {
        _simulator.Input.WindowAtEveryPosition = Window;
        _simulator.ShowFor(1, HandPoses.Create(HandPose.Fist));
        _simulator.ShowFor(3, HandPoses.Create(HandPose.Pointing));

        _simulator.ShowFor(1, HandPoses.Create(HandPose.Fist));

        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
    }

    // The second monitor is to the right of the primary one. With two monitors, both directions lead to the other one.
    [Theory]
    [InlineData(25)]
    [InlineData(-25)]
    public void SwipeWithTheEdgeOfTheHand_MovesTheWindowToTheNextMonitor(int movement)
    {
        FocusWindow();
        _simulator.ShowFrames(4, HandPoses.Create(HandPose.EdgeOn, 640));
        for (int i = 1; i <= 6; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.EdgeOn, 640 + movement * i));
        }

        Assert.Equal(new Rectangle(2020, 100, 800, 600), _simulator.Input.Windows[Window].Area);
    }

    [Fact]
    public void DiagonalSwipeWithTheEdgeOfTheHand_DoesNotMoveTheWindow()
    {
        FocusWindow();
        _simulator.ShowFrames(4, HandPoses.Create(HandPose.EdgeOn, 500, 250));
        for (int i = 1; i <= 8; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.EdgeOn, 500 + 25 * i, 250 + 25 * i));
        }

        Assert.Equal(new Rectangle(100, 100, 800, 600), _simulator.Input.Windows[Window].Area);
    }

    // After a fist is released, both hands can control the window for three seconds.
    [Fact]
    public void AfterReleasingAWindow_ItCanBeMaximized()
    {
        GrabWindow();
        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.HalfClosed));
        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);

        PullFingertipsApart();

        Assert.Equal(new Rectangle(0, 0, 1920, 1080), _simulator.Input.Windows[Window].Area);
    }

    // Nobody opens the fist during an emergency stop or a gap in the video. An earlier version treated both as a release.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterAForcedStop_TheWindowCannotBeMaximized(bool useEmergencyStop)
    {
        GrabWindow();
        Rectangle before = _simulator.Input.Windows[Window].Area;

        if (useEmergencyStop)
        {
            _simulator.EmergencyStop.Activate();
            _simulator.ShowFrame(HandPoses.Create(HandPose.Fist));
            _simulator.EmergencyStop.Reset();
        }
        else
        {
            _simulator.Time.Advance(TimeSpan.FromSeconds(1));
        }

        PullFingertipsApart();

        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
        Assert.Equal(before, _simulator.Input.Windows[Window].Area);
    }

    // ----------------------------------------------------- Virtual desktops

    [Theory]
    [InlineData(-30f, true)]
    [InlineData(30f, false)]
    public void ThreeFingersSwipingSideways_SwitchTheDesktopOnce(float step, bool toTheRight)
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.ThreeFingers, 700));
        for (int i = 0; i < 12; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.ThreeFingers, 700 + step * i));
        }

        _simulator.ShowFor(1, HandPoses.Create(HandPose.ThreeFingers, 700 + step * 11));

        Assert.Equal([toTheRight], _simulator.Input.DesktopSwitches);
        Assert.Equal(0, _simulator.Input.TotalScrollDelta);
        Assert.Equal(0, _simulator.Input.ClickCount);
    }

    // The open hand and the pointing hand keep their meaning
    [Theory]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.FourFingers)]
    public void OtherHandsSwipingSideways_DoNotSwitchTheDesktop(HandPose pose)
    {
        for (int i = 0; i < 12; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(pose, 700 - 30 * i));
        }

        Assert.Empty(_simulator.Input.DesktopSwitches);
    }

    // ---------------------------------------------------------------- Music

    [Theory]
    [InlineData(90.0, true)]
    [InlineData(-90.0, false)]
    public void AThumbToTheSide_ChangesTheTitleOnce_AndGrabsNoWindow(double rotation, bool next)
    {
        FocusWindow();
        Rectangle before = _simulator.Input.Windows[Window].Area;

        _simulator.ShowFor(3, HandPoses.Create(HandPose.ThumbsUp, 500, rotation: rotation));

        Assert.Equal([next], _simulator.Input.TrackSkips);
        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
        Assert.Equal(before, _simulator.Input.Windows[Window].Area);
        Assert.False(_simulator.Input.IsWorkstationLocked);
    }

    [Fact]
    public void ThumbsUp_ChangesNoTitle()
    {
        _simulator.ShowFor(3, HandPoses.Create(HandPose.ThumbsUp));

        Assert.Empty(_simulator.Input.TrackSkips);
    }

    // ----------------------------------------------------------------- Zoom

    // The pinching hand would also move the pointer. While both hands pinch, the zoom has priority.
    [Fact]
    public void TwoPinchesMovingApart_ZoomIn_WithoutClicking()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pinch, 500), HandPoses.Create(HandPose.Pinch, 800));
        int movesBefore = _simulator.Input.CursorMoveCount;
        for (int i = 1; i <= 15; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Pinch, 500 - 10 * i), HandPoses.Create(HandPose.Pinch, 800 + 10 * i));
        }

        _simulator.ShowFor(2, HandPoses.Create(HandPose.Pinch, 350), HandPoses.Create(HandPose.Pinch, 950));

        Assert.Equal(7, _simulator.Input.ZoomSteps.Sum());
        Assert.All(_simulator.Input.ZoomSteps, step => Assert.True(step > 0));
        Assert.Equal(0, _simulator.Input.ClickCount);
        Assert.InRange(movesBefore, 0, 2);
        Assert.Equal(movesBefore, _simulator.Input.CursorMoveCount);
        Assert.Equal("PinchZoom", _simulator.ActiveGesture);
    }

    [Fact]
    public void OnePinch_DoesNotZoom()
    {
        _simulator.ShowFor(2, HandPoses.Create(HandPose.Pinch, 500), HandPoses.Create(HandPose.Open, 800));

        Assert.Empty(_simulator.Input.ZoomSteps);
    }

    // ----------------------------------------------------------- Brightness

    // The left hand turns the brightness, the right hand keeps turning the volume
    [Fact]
    public void TheLeftL_ChangesTheBrightness_AndTheRightLTheVolume()
    {
        float volume = _simulator.Audio.GetMasterVolume();
        TurnL(isLeft: true);

        Assert.Equal("Brightness", _simulator.ActiveGesture); // No other gesture interrupts the turning
        Assert.NotEmpty(_simulator.Brightness.Values);
        Assert.True(_simulator.Brightness.Brightness > 50);
        Assert.Equal(volume, _simulator.Audio.GetMasterVolume());

        int changes = _simulator.Brightness.Values.Count;
        _simulator.ShowFor(1);
        TurnL(isLeft: false);

        Assert.Equal(changes, _simulator.Brightness.Values.Count);
        Assert.True(_simulator.Audio.GetMasterVolume() > volume);
    }

    // Without the brightness gesture, the left hand changes the volume as before
    [Fact]
    public void WithoutTheBrightness_TheLeftLChangesTheVolume()
    {
        float volume = _simulator.Audio.GetMasterVolume();
        _simulator.Controllers.ExtraGestures.Single(gesture => gesture.Name == "Brightness").Enabled = false;

        TurnL(isLeft: true);

        Assert.Empty(_simulator.Brightness.Values);
        Assert.True(_simulator.Audio.GetMasterVolume() > volume);
    }

    private void TurnL(bool isLeft)
    {
        for (int i = 0; i < 40; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.L, 640, 360, rotation: Math.Min(i, 25), isLeft: isLeft));
        }
    }

    // -------------------------------------------------------- Emergency stop

    [Fact]
    public void EmergencyStop_ReleasesAHeldWindow()
    {
        GrabWindow();
        Rectangle before = _simulator.Input.Windows[Window].Area;

        _simulator.EmergencyStop.Activate();
        _simulator.ShowFor(3, HandPoses.Create(HandPose.Fist, 300));

        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
        Assert.Equal(before, _simulator.Input.Windows[Window].Area);
        Assert.Null(_simulator.ActiveGesture);
    }

    [Fact]
    public void DuringTheEmergencyStop_NoGestureActs()
    {
        FocusWindow();
        _simulator.EmergencyStop.Activate();

        _simulator.ShowFor(2, HandPoses.Create(HandPose.Pointing));
        Swipe(-1);
        _simulator.ShowFor(2.3, HandPoses.Create(HandPose.L, 560), HandPoses.Create(HandPose.L, 600));
        ShowLockSequence();

        Assert.Equal((0, 0), (_simulator.Input.CursorMoveCount, _simulator.Input.ClickCount));
        Assert.Equal(0, _simulator.Input.TotalScrollDelta);
        Assert.Equal(0, _simulator.Screenshots.CaptureCount);
        Assert.False(_simulator.Input.IsWorkstationLocked);
    }

    // ----------------------------------------------------- Gaps in the video

    // Holding a hand still is measured by time. The time without frames must not count.
    [Fact]
    public void AfterAVideoGap_HoldTimesStartOver()
    {
        _simulator.Input.WindowAtEveryPosition = Window;
        TrackedHand[][] poses =
        [
            [HandPoses.Create(HandPose.Pointing)],
            [HandPoses.Create(HandPose.Fist)],
            [HandPoses.Create(HandPose.L, 560), HandPoses.Create(HandPose.L, 600)]
        ];

        foreach (TrackedHand[] hands in poses)
        {
            _simulator.ShowFor(0.5, hands);
            _simulator.Time.Advance(TimeSpan.FromSeconds(10));
            _simulator.ShowFor(0.5, hands);
            _simulator.Time.Advance(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(0, _simulator.Input.ClickCount);
        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
        Assert.Equal(0, _simulator.Screenshots.CaptureCount);
    }

    [Fact]
    public void AfterAVideoGap_ATurnedHandDoesNotChangeTheVolume()
    {
        _simulator.Audio.SetMasterVolume(0.3f);
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.L));
        Assert.Equal("Volume", _simulator.ActiveGesture);

        _simulator.Time.Advance(TimeSpan.FromSeconds(1));
        _simulator.ShowFor(2, HandPoses.Create(HandPose.L, rotation: 40));

        Assert.Equal(0.3f, _simulator.Audio.GetMasterVolume(), 3);
    }

    [Fact]
    public void AfterAVideoGap_AHeldWindowIsReleased()
    {
        GrabWindow();
        Rectangle before = _simulator.Input.Windows[Window].Area;

        _simulator.Time.Advance(TimeSpan.FromSeconds(1));
        _simulator.ShowFrame(HandPoses.Create(HandPose.Fist, 300));

        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
        Assert.Equal(before, _simulator.Input.Windows[Window].Area);
    }

    // --------------------------------------------------------------- Helpers

    private void FocusWindow()
    {
        _simulator.Input.LastFocusedWindow = Window;
        _simulator.Controllers.TwoHand.Detector.NotifyFistReleased();
    }

    private void GrabWindow(float x = 640)
    {
        _simulator.Input.WindowAtEveryPosition = Window;
        _simulator.ShowFor(2.2, HandPoses.Create(HandPose.Fist, x));
        Assert.True(_simulator.Controllers.WindowGrab.State.IsGrabbed);
        Assert.Equal("WindowGrab", _simulator.ActiveGesture);
    }

    private void PullFingertipsApart()
    {
        foreach (float distance in new[] { 8f, 8f, 8f, 80f, 160f, 240f })
        {
            _simulator.ShowFrame(
                HandPoses.CreateAtFingertip(HandPose.Pointing, 640 - distance / 2, 300, rotation: 25),
                HandPoses.CreateAtFingertip(HandPose.Pointing, 640 + distance / 2, 300, rotation: -25));
        }
    }

    private void Swipe(int direction)
    {
        _simulator.ShowFrames(4, HandPoses.Create(HandPose.Open));
        for (int i = 1; i <= 6; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Open, y: 360 + direction * 20 * i));
        }
    }

    private void ShowLockSequence()
    {
        foreach (HandPose pose in new[] { HandPose.Open, HandPose.Fist, HandPose.Open, HandPose.Fist })
        {
            _simulator.ShowFrames(6, HandPoses.Create(pose, 420), HandPoses.Create(pose, 860));
        }
    }

    private static TrackedHand Open(float x, float y = 400, float size = 110)
    {
        return HandPoses.Create(HandPose.Open, x, y, size);
    }

    /// <summary>
    /// Moves the index fingertip closer to the tip of the thumb, as when pinching.
    /// </summary>
    private static TrackedHand WithFingerDistance(TrackedHand hand, float factor)
    {
        Vector2 thumb = hand.SmoothedLandmarks2D[4];
        Vector2 index = hand.SmoothedLandmarks2D[8];
        hand.SmoothedLandmarks2D[8] = new Vector2(thumb.X + (index.X - thumb.X) * factor, thumb.Y + (index.Y - thumb.Y) * factor);
        return hand;
    }

    private static TrackedFace CreateFace(float mouthX, float mouthY)
    {
        return new TrackedFace
        {
            MouthCenter = new Vector2(mouthX, mouthY),
            MouthRadius = 35,
            LeftEar = new Vector2(mouthX + 60, mouthY - 20),
            RightEar = new Vector2(mouthX - 60, mouthY - 20),
            EarRadius = 50
        };
    }
}
