using System;
using System.Collections.Generic;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Media;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="TrackSkipDetector"/>, which changes the title with a tilted thumb.
/// </summary>
public class TrackSkipDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(20);

    private readonly FakeTimeProvider _time = new();
    private readonly TrackSkipDetector _detector;

    public TrackSkipDetectorTests()
    {
        _detector = new TrackSkipDetector(_time);
    }

    // The image is mirrored, so a thumb that points to the right in the image also points to the right for the user.
    // The thumb of the test hand leans 16 degrees to the right, so 52 degrees of rotation are 22 degrees above the horizontal.
    [Theory]
    [InlineData(90.0, TrackDirection.Next)]
    [InlineData(-90.0, TrackDirection.Previous)]
    [InlineData(52.0, TrackDirection.Next)]
    [InlineData(49.0, TrackDirection.Next)] // From the wrist, the thumb would lean less and count as diagonal
    [InlineData(-110.0, TrackDirection.Previous)]
    public void AThumbToTheSide_ChoosesTheTitle(double rotation, TrackDirection expected)
    {
        Assert.Equal(expected, TrackSkipDetector.GetThumbDirection(Thumb(rotation)));
    }

    // Thumbs up, thumbs down and a thumb that points diagonally (30 degrees above the horizontal) do nothing
    [Theory]
    [InlineData(0.0)]
    [InlineData(180.0)]
    [InlineData(44.0)]
    [InlineData(-140.0)]
    public void AThumbThatDoesNotPointToTheSide_DoesNothing(double rotation)
    {
        Assert.Null(TrackSkipDetector.GetThumbDirection(Thumb(rotation)));
        Assert.Empty(Hold(Thumb(rotation), TimeSpan.FromSeconds(1)));
    }

    // Only a fist with an extended thumb counts. The L and the open hand have their own meaning, in any rotation.
    [Theory]
    [InlineData(HandPose.L)]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Peace)]
    public void OtherPoses_DoNothing(HandPose pose)
    {
        for (int rotation = -180; rotation < 180; rotation += 5)
        {
            Assert.Null(TrackSkipDetector.GetThumbDirection(HandPoses.Create(pose, rotation: rotation)));
        }

        Assert.Empty(Hold(HandPoses.Create(pose, rotation: 90), TimeSpan.FromSeconds(1)));
    }

    // In a fist, the folded thumb can also lie horizontally
    [Fact]
    public void AFistWithAFoldedThumb_NeverChangesTheTitle()
    {
        for (int rotation = -180; rotation < 180; rotation += 10)
        {
            Assert.Null(TrackSkipDetector.GetThumbDirection(HandPoses.Create(HandPose.Fist, rotation: rotation)));
        }
    }

    // One tilt changes exactly one title, no matter how long the thumb stays tilted
    [Fact]
    public void AThumbHeldToTheSide_ChangesTheTitleOnce()
    {
        Assert.Empty(Hold(Thumb(90), TimeSpan.FromMilliseconds(280)));
        Assert.InRange(_detector.Progress, 0.85f, 0.95f);

        List<TrackDirection> skips = Hold(Thumb(90), TimeSpan.FromSeconds(3));

        Assert.Equal([TrackDirection.Next], skips);
        Assert.Equal(TrackDirection.Next, _detector.LastSkip);
        Assert.Equal(0f, _detector.Progress);
    }

    [Fact]
    public void AfterTheThumbWasUp_TheNextTiltChangesTheTitleAgain()
    {
        Hold(Thumb(90), TimeSpan.FromSeconds(0.5));
        Hold(Thumb(0), TimeSpan.FromMilliseconds(360));

        Assert.Equal([TrackDirection.Previous], Hold(Thumb(-90), TimeSpan.FromSeconds(0.5)));
    }

    // A thumb that wobbles for a moment does not count as a new tilt
    [Fact]
    public void AShortWobble_DoesNotChangeTheTitleAgain()
    {
        Hold(Thumb(90), TimeSpan.FromSeconds(0.5));
        Hold(Thumb(0), TimeSpan.FromMilliseconds(260));

        Assert.Empty(Hold(Thumb(90), TimeSpan.FromSeconds(1)));
    }

    // The release must last 300 ms without a break, otherwise a trembling thumb could change the title again
    [Fact]
    public void AnInterruptedRelease_StartsAgain()
    {
        Hold(Thumb(90), TimeSpan.FromSeconds(0.5));
        Hold(Thumb(0), TimeSpan.FromMilliseconds(200));
        Hold(Thumb(90), TimeSpan.FromMilliseconds(100));
        Hold(Thumb(0), TimeSpan.FromMilliseconds(160));

        Assert.Empty(Hold(Thumb(90), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void AnInterruptedHold_StartsAgain()
    {
        Hold(Thumb(90), TimeSpan.FromMilliseconds(200));
        Hold(Thumb(0), TimeSpan.FromMilliseconds(100));

        Assert.Empty(Hold(Thumb(90), TimeSpan.FromMilliseconds(200)));
        Assert.Single(Hold(Thumb(90), TimeSpan.FromMilliseconds(150)));
    }

    [Fact]
    public void AnotherDirection_StartsTheHoldAgain()
    {
        Hold(Thumb(90), TimeSpan.FromMilliseconds(200));
        Assert.Empty(Hold(Thumb(-90), TimeSpan.FromMilliseconds(200)));

        Assert.Equal([TrackDirection.Previous], Hold(Thumb(-90), TimeSpan.FromMilliseconds(150)));
    }

    [Fact]
    public void Suspend_StartsTheHoldAgain()
    {
        Hold(Thumb(90), TimeSpan.FromMilliseconds(200));

        _detector.Suspend();
        Assert.Null(_detector.CurrentDirection);
        Assert.Equal(0f, _detector.Progress);

        Assert.Empty(Hold(Thumb(90), TimeSpan.FromMilliseconds(200)));
        Assert.Single(Hold(Thumb(90), TimeSpan.FromMilliseconds(150)));
    }

    // Otherwise, switching the gesture off and on would allow a second change without releasing the thumb
    [Fact]
    public void Suspend_StillWaitsForTheRelease()
    {
        Hold(Thumb(90), TimeSpan.FromSeconds(0.5));

        _detector.Suspend();

        Assert.Empty(Hold(Thumb(90), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void WhenSwitchedOff_NothingHappens()
    {
        _detector.Enabled = false;

        Assert.Empty(Hold(Thumb(90), TimeSpan.FromSeconds(1)));
        Assert.Null(_detector.CurrentDirection);
    }

    [Fact]
    public void WithoutAHand_NothingHappens()
    {
        Assert.Empty(Hold(null, TimeSpan.FromSeconds(1)));
        Assert.Null(_detector.CurrentDirection);
        Assert.Null(_detector.LastSkip);
    }

    [Fact]
    public void TheThumbTip_IsRemembered()
    {
        TrackedHand hand = Thumb(90);

        Hold(hand, FrameTime);

        Assert.Equal(TrackDirection.Next, _detector.CurrentDirection);
        Assert.Equal(hand.SmoothedLandmarks2D[4], _detector.ThumbTip);
    }

    private static TrackedHand Thumb(double rotation)
    {
        return HandPoses.Create(HandPose.ThumbsUp, rotation: rotation);
    }

    private List<TrackDirection> Hold(TrackedHand? hand, TimeSpan duration)
    {
        List<TrackDirection> skips = [];
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            if (_detector.Update(hand) is { } direction)
            {
                skips.Add(direction);
            }
        }

        return skips;
    }
}
