using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Filter;
using Xunit;

namespace NEXA.Domain.Tests.Filter;

/// <summary>
/// Unit tests for <see cref="MotionPredictor"/>, which makes up for part of the delay of the pointer.
/// </summary>
public class MotionPredictorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void AStillHand_IsNotMoved()
    {
        MotionPredictor predictor = new(_time, TimeSpan.FromMilliseconds(40));

        for (int i = 0; i < 30; i++)
        {
            Assert.Equal(new Vector2(300, 200), Predict(predictor, new Vector2(300, 200)));
        }
    }

    // At an even speed, the prediction is exactly where the hand will be after the lead
    [Fact]
    public void AnEvenMovement_IsPredictedExactly()
    {
        MotionPredictor predictor = new(_time, TimeSpan.FromMilliseconds(33));
        Vector2 predicted = default;

        for (int i = 0; i < 20; i++)
        {
            predicted = Predict(predictor, new Vector2(100 + 10 * i, 200));
        }

        Assert.Equal(100 + 10 * 20, predicted.X, 0.01f);
        Assert.Equal(200, predicted.Y, 0.01f);
    }

    // A fast hand would otherwise be predicted far ahead and shoot past the target
    [Fact]
    public void TheLead_IsLimited()
    {
        MotionPredictor predictor = new(_time, TimeSpan.FromMilliseconds(80));
        Vector2 position = default;
        Vector2 predicted = default;

        for (int i = 0; i < 20; i++)
        {
            position = new Vector2(100 + 40 * i, 200 + 20 * i);
            predicted = Predict(predictor, position);
        }

        Assert.Equal(MotionPredictor.MaxLead, Vector2.Distance(position, predicted), 0.01f);
        Assert.True(predicted.X > position.X && predicted.Y > position.Y);
    }

    // After a sudden stop, the pointer is never further from the hand than allowed, and it is back at once
    [Fact]
    public void AfterASuddenStop_ThePointerIsBackAtOnce()
    {
        MotionPredictor predictor = new(_time, TimeSpan.FromMilliseconds(40));
        for (int i = 0; i < 20; i++)
        {
            Predict(predictor, new Vector2(100 + 15 * i, 200));
        }

        Vector2 stop = new(100 + 15 * 19, 200);
        List<float> errors = [.. Enumerable.Range(0, 5).Select(_ => Vector2.Distance(stop, Predict(predictor, stop)))];

        Assert.All(errors, error => Assert.InRange(error, 0f, MotionPredictor.MaxLead));
        Assert.Equal(0f, errors[0], 0.01f);
    }

    // A hand that slows down uses its current speed at once. A hand that speeds up is smoothed.
    [Fact]
    public void SpeedingUp_IsSmoothed_ButSlowingDownCountsAtOnce()
    {
        MotionPredictor predictor = new(_time, TimeSpan.FromMilliseconds(33));
        Predict(predictor, new Vector2(100, 200));
        Predict(predictor, new Vector2(110, 200));

        // The speed of 10 pixels per frame was halved by the smoothing to 5. Now 20 pixels mean (5 + 20) / 2.
        Vector2 faster = Predict(predictor, new Vector2(130, 200));
        Assert.Equal(130 + 12.5f, faster.X, 0.01f);

        Vector2 slower = Predict(predictor, new Vector2(135, 200)); // 5 pixels
        Assert.Equal(135 + 5, slower.X, 0.01f);
    }

    // The pointer always lags behind, because camera, models and filter take time. The prediction makes up for part of it.
    [Fact]
    public void OnARealisticMovement_TheDelayGetsSmaller()
    {
        TimeSpan delay = TimeSpan.FromMilliseconds(50);
        MotionPredictor predictor = new(_time, delay);
        double withoutPrediction = 0;
        double withPrediction = 0;

        for (int i = 0; i < 300; i++)
        {
            double seconds = i * FrameTime.TotalSeconds;
            Vector2 measured = Hand(seconds - delay.TotalSeconds);
            Vector2 truth = Hand(seconds);
            Vector2 predicted = Predict(predictor, measured);
            if (i > 10)
            {
                withoutPrediction += Vector2.Distance(measured, truth);
                withPrediction += Vector2.Distance(predicted, truth);
            }
        }

        Assert.True(withPrediction < withoutPrediction * 0.6, $"{withPrediction:F0} vs {withoutPrediction:F0}");
    }

    [Fact]
    public void WithoutALead_NothingIsPredicted()
    {
        MotionPredictor predictor = new(_time, TimeSpan.Zero);

        for (int i = 0; i < 10; i++)
        {
            Vector2 position = new(100 + 20 * i, 200);
            Assert.Equal(position, Predict(predictor, position));
        }
    }

    // After a pause, for example when the hand was gone, the old speed no longer applies
    [Fact]
    public void AfterAPauseOrAReset_TheSpeedIsForgotten()
    {
        MotionPredictor predictor = new(_time, TimeSpan.FromMilliseconds(40));
        for (int i = 0; i < 10; i++)
        {
            Predict(predictor, new Vector2(100 + 20 * i, 200));
        }

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(new Vector2(500, 200), Predict(predictor, new Vector2(500, 200)));

        Predict(predictor, new Vector2(520, 200));
        predictor.Reset();
        Assert.Equal(new Vector2(540, 200), Predict(predictor, new Vector2(540, 200)));
    }

    // Waves to the side and up and down, like a hand that moves the pointer over the screen
    private static Vector2 Hand(double seconds)
    {
        return new Vector2((float)(640 + 250 * Math.Sin(seconds * 2.1)), (float)(360 + 150 * Math.Sin(seconds * 1.3)));
    }

    private Vector2 Predict(MotionPredictor predictor, Vector2 position)
    {
        _time.Advance(FrameTime);
        return predictor.Predict(position);
    }
}
