using System;
using System.Collections.Generic;
using NEXA.Application.Abstractions;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces the NEXA window.
/// </summary>
public sealed class FakeDisplaySink : IDisplaySink
{
    /// <summary>Gets the number of shown images, including the waiting screen.</summary>
    public int ShownImages { get; private set; }

    /// <summary>Gets a copy of the last image, if <see cref="CaptureLastFrame"/> is on.</summary>
    public Mat? LastImage { get; private set; }

    /// <summary>Gets or sets a value indicating whether to keep a copy of the last image.</summary>
    public bool CaptureLastFrame { get; set; }

    /// <summary>Gets or sets an action that runs after every image.</summary>
    public Action? ImageShown { get; set; }

    /// <inheritdoc/>
    public bool IsClosed { get; set; }

    /// <summary>Gets the IDs of all threads that showed images.</summary>
    public HashSet<int> ThreadIds { get; } = [];

    /// <inheritdoc/>
    public void ShowImage(Mat image)
    {
        ThreadIds.Add(Environment.CurrentManagedThreadId);
        ShownImages++;

        if (CaptureLastFrame)
        {
            LastImage?.Dispose();
            LastImage = image.Clone();
        }

        ImageShown?.Invoke();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        LastImage?.Dispose();
        LastImage = null;
    }
}
