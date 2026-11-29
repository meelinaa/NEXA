using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using NEXA.Application.Abstractions;
using NEXA.Application.Pipeline;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Application.Pipeline;

/// <summary>
/// Unit tests for <see cref="FrameGrabber"/>.
/// </summary>
public sealed class FrameGrabberTests : IDisposable
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    private readonly NumberedFrameSource _source = new();
    private Mat _frame = new();

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Fact]
    public void SkippedFrames_OnlyTheNewestOneIsReturned()
    {
        _source.Add(1, 2, 3);
        using FrameGrabber grabber = new(_source);
        _source.WaitUntilAllFramesWereRead();

        Assert.True(grabber.TryGetNewest(ref _frame, Long));
        Assert.Equal(3, GetNumber(_frame));
        Assert.False(grabber.TryGetNewest(ref _frame, Short));
    }

    [Fact]
    public void ANewFrame_EndsTheWaiting()
    {
        using FrameGrabber grabber = new(_source);

        for (int number = 1; number <= 5; number++)
        {
            _source.Add(number);
            Assert.True(grabber.TryGetNewest(ref _frame, Long));
            Assert.Equal(number, GetNumber(_frame));
        }
    }

    [Fact]
    public void WithoutANewFrame_TheCurrentOneStaysTheSame()
    {
        using FrameGrabber grabber = new(_source);
        _source.Add(7);
        Assert.True(grabber.TryGetNewest(ref _frame, Long));
        Mat before = _frame;

        Assert.False(grabber.TryGetNewest(ref _frame, Short));

        Assert.Same(before, _frame);
        Assert.Equal(7, GetNumber(_frame));
    }

    // While a frame is being processed, the camera must not write into the same image.
    [Fact]
    public void TheImageInUse_IsNeverOverwritten()
    {
        _source.Add(1);
        using FrameGrabber grabber = new(_source);
        Assert.True(grabber.TryGetNewest(ref _frame, Long));

        _source.Add(2, 3, 4, 5);
        _source.WaitUntilAllFramesWereRead();

        Assert.Equal(1, GetNumber(_frame));
    }

    [Fact]
    public void ManySkippedFrames_UseOnlyThreeImages()
    {
        HashSet<Mat> images = [_frame];
        using (FrameGrabber grabber = new(_source))
        {
            for (int number = 1; number <= 200; number++)
            {
                _source.Add(number % 256);
                if (number % 5 == 0)
                {
                    _source.WaitUntilAllFramesWereRead();
                    Assert.True(grabber.TryGetNewest(ref _frame, Long));
                }
            }
        }

        images.UnionWith(_source.Images);
        Assert.Equal(3, images.Count);
    }

    [Fact]
    public void AnErrorInTheSource_DoesNotStopTheGrabber()
    {
        _source.Errors = 3;
        using FrameGrabber grabber = new(_source);
        _source.Add(9);

        Assert.True(grabber.TryGetNewest(ref _frame, Long));

        Assert.Equal(9, GetNumber(_frame));
        Assert.Equal(0, _source.Errors);
    }

    [Fact]
    public void Dispose_StopsReading()
    {
        new FrameGrabber(_source).Dispose();
        int calls = _source.Calls;

        Thread.Sleep(100); // Enough for several more calls

        Assert.Equal(calls, _source.Calls);
    }

    // For example, a camera that was unplugged may not respond.
    [Fact]
    public void ASourceThatDoesNotRespond_BlocksNeitherTheMainLoopNorTheExit()
    {
        using ManualResetEventSlim release = new();
        _source.Block = release;
        FrameGrabber grabber = new(_source, stopTimeout: Short);

        Assert.False(grabber.TryGetNewest(ref _frame, Short));
        grabber.Dispose();

        release.Set(); // End the thread
    }

    private static int GetNumber(Mat frame)
    {
        return frame.At<byte>(0, 0);
    }

    /// <summary>
    /// Delivers images that consist of a number, so that the test can tell them apart.
    /// </summary>
    private sealed class NumberedFrameSource : IFrameSource
    {
        private readonly ConcurrentQueue<int> _numbers = new();
        private int _calls;
        private int _emptyCalls;

        public ConcurrentBag<Mat> Images { get; } = [];

        public ManualResetEventSlim? Block { get; set; }

        public int Errors { get; set; }

        public int Calls => Volatile.Read(ref _calls);

        public string Name => "test";

        public void Add(params int[] numbers)
        {
            foreach (int number in numbers)
            {
                _numbers.Enqueue(number);
            }
        }

        /// <summary>
        /// Waits for the first call that finds no more frames. The grabber has stored the last frame by then.
        /// </summary>
        public void WaitUntilAllFramesWereRead()
        {
            Assert.True(SpinWait.SpinUntil(() => _numbers.IsEmpty, Long));
            int emptyCalls = Volatile.Read(ref _emptyCalls);
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref _emptyCalls) > emptyCalls, Long));
        }

        public bool Open() => true;

        public bool Read(Mat image)
        {
            Interlocked.Increment(ref _calls);
            Block?.Wait();

            if (Errors > 0)
            {
                Errors--;
                throw new InvalidOperationException("Simulated camera error");
            }

            if (!_numbers.TryDequeue(out int number))
            {
                Interlocked.Increment(ref _emptyCalls);
                return false;
            }

            Images.Add(image);
            image.Create(2, 2, MatType.CV_8UC1);
            image.SetTo(Scalar.All(number));
            return true;
        }

        public void Dispose()
        {
        }
    }
}
