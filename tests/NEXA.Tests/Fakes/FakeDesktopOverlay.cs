using System.Collections.Generic;
using NEXA.Application.Abstractions;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Remembers what would be shown on the desktop, without creating a window.
/// </summary>
public sealed class FakeDesktopOverlay : IDesktopOverlay
{
    /// <summary>Gets every call: the size and position of the image, or <c>null</c> for hiding.</summary>
    public List<Rect?> Shown { get; } = [];

    /// <summary>Gets a copy of the last image that was shown.</summary>
    public Mat? LastImage { get; private set; }

    /// <inheritdoc />
    public void Show(Mat? image, int left, int top)
    {
        Shown.Add(image == null ? null : new Rect(left, top, image.Width, image.Height));
        if (image != null)
        {
            LastImage?.Dispose();
            LastImage = image.Clone();
        }
    }
}
