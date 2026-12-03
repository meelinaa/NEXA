using System;
using System.Collections.Generic;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// One line of the overview: a function with its key, how its gesture works and whether it is on.
/// </summary>
/// <param name="Key">The key that switches the function on and off.</param>
/// <param name="Title">The name of the function.</param>
/// <param name="How">How the gesture works, in a few words.</param>
/// <param name="IsOn">Whether the function is on.</param>
/// <param name="IsAvailable">Whether the function can be switched on. Some need a setup first.</param>
public sealed record FunctionOverviewEntry(char Key, string Title, string How, bool IsOn, bool IsAvailable);

/// <summary>
/// Draws the overview of all functions on top of the camera image, in two columns. Gestures cannot be seen like
/// buttons, so this overview shows which ones exist, how they work and how to switch them on.
/// </summary>
public static class FunctionOverviewRenderer
{
    private const double TitleScale = 0.52;
    private const double HowScale = 0.42;
    private const double FooterScale = 0.45;

    private static readonly Scalar Background = new(12, 12, 16);
    private static readonly Scalar Heading = new(0, 220, 255);
    private static readonly Scalar Text = new(235, 235, 235);
    private static readonly Scalar Dim = new(165, 165, 165);
    private static readonly Scalar On = new(90, 215, 90);
    private static readonly Scalar NotSetUp = new(0, 165, 255);

    /// <summary>
    /// Draws the overview.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <param name="entries">The functions in the order in which they are shown.</param>
    /// <param name="footer">A last line, for example with the keys that start an action.</param>
    public static void Render(Mat frame, IReadOnlyList<FunctionOverviewEntry> entries, string footer)
    {
        double s = GetScale(frame.Size());
        Layout layout = GetLayout(frame.Size(), entries.Count);
        TranslucentBox.Fill(frame, layout.Area, Background, 0.88);
        Cv2.Rectangle(frame, layout.Area, Heading, 1);

        int x = layout.Area.X + layout.Padding;
        OverlayText.Draw(frame, "ALL GESTURES", new Point(x, layout.Area.Y + (int)(38 * s)), 0.75 * s, Heading, 2);
        int headingWidth = OverlayText.GetSize("ALL GESTURES", 0.75 * s, 2).Width;
        OverlayText.Draw(frame, Fit("A key switches its function on or off. 0 closes this overview.", 0.48 * s, layout.ColumnWidth),
            new Point(x + headingWidth + (int)(24 * s), layout.Area.Y + (int)(37 * s)), 0.48 * s, Dim);

        for (int i = 0; i < entries.Count; i++)
        {
            FunctionOverviewEntry entry = entries[i];
            int left = x + i / layout.Rows * (layout.ColumnWidth + layout.Padding);
            int y = layout.ListTop + i % layout.Rows * layout.RowHeight + (int)(16 * s);

            (string state, Scalar color) = !entry.IsAvailable && !entry.IsOn ? ("NOT SET UP", NotSetUp)
                : entry.IsOn ? ("ON", On) : ("OFF", Dim);
            int stateWidth = OverlayText.GetSize(state, TitleScale * s, 1).Width;
            OverlayText.Draw(frame, state, new Point(left + layout.ColumnWidth - stateWidth, y), TitleScale * s, color);

            string title = Fit($"{entry.Key}   {entry.Title}", TitleScale * s, layout.ColumnWidth - stateWidth - (int)(12 * s));
            OverlayText.Draw(frame, title, new Point(left, y), TitleScale * s, entry.IsOn ? Text : Dim);

            int indent = GetHowIndent(s);
            OverlayText.Draw(frame, Fit(entry.How, HowScale * s, layout.ColumnWidth - indent), new Point(left + indent, y + (int)(19 * s)),
                HowScale * s, Dim);
        }

        if (footer.Length > 0)
        {
            OverlayText.Draw(frame, Fit(footer, FooterScale * s, layout.Area.Width - 2 * layout.Padding),
                new Point(x, layout.Area.Bottom - (int)(16 * s)), FooterScale * s, Heading);
        }
    }

    /// <summary>
    /// Returns whether the explanation of a function fits into its column without being shortened.
    /// </summary>
    /// <param name="frameSize">The size of the camera image.</param>
    /// <param name="count">The number of functions.</param>
    /// <param name="entry">The function.</param>
    /// <returns><c>true</c> if the title and the explanation fit.</returns>
    public static bool Fits(Size frameSize, int count, FunctionOverviewEntry entry)
    {
        double s = GetScale(frameSize);
        Layout layout = GetLayout(frameSize, count);
        int stateWidth = OverlayText.GetSize("NOT SET UP", TitleScale * s, 1).Width;
        string title = $"{entry.Key}   {entry.Title}";
        return Fit(title, TitleScale * s, layout.ColumnWidth - stateWidth - (int)(12 * s)) == title &&
               Fit(entry.How, HowScale * s, layout.ColumnWidth - GetHowIndent(s)) == entry.How;
    }

    // The overview was designed for 1280 x 720. Smaller images get smaller text, larger ones larger text.
    private static double GetScale(Size frameSize)
    {
        return Math.Min(frameSize.Width / 1280.0, frameSize.Height / 720.0);
    }

    private static int GetHowIndent(double s)
    {
        return (int)(30 * s);
    }

    private static Layout GetLayout(Size frameSize, int count)
    {
        double s = GetScale(frameSize);
        int margin = (int)(24 * s);
        int padding = (int)(20 * s);
        Rect area = new(margin, margin, frameSize.Width - 2 * margin, frameSize.Height - 2 * margin);
        int listTop = area.Y + (int)(62 * s);
        int rows = Math.Max(1, (count + 1) / 2);
        int rowHeight = Math.Min((int)(48 * s), (area.Bottom - (int)(44 * s) - listTop) / rows);
        int columnWidth = (area.Width - 3 * padding) / 2;
        return new Layout(area, padding, listTop, rows, rowHeight, columnWidth);
    }

    // Shortens a text until it fits, so that nothing reaches into the other column
    private static string Fit(string text, double scale, int width)
    {
        string result = text;
        for (int length = text.Length; length > 0 && OverlayText.GetSize(result, scale, 1).Width > width; length--)
        {
            result = text[..length] + "...";
        }

        return result;
    }

    private sealed record Layout(Rect Area, int Padding, int ListTop, int Rows, int RowHeight, int ColumnWidth);
}
