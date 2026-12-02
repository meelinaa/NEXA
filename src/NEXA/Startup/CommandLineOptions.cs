using System;

namespace NEXA.Startup;

/// <summary>
/// The options that can be passed when starting NEXA.
/// </summary>
public sealed record CommandLineOptions
{
    /// <summary>
    /// Where the camera images come from (<c>--cam</c>, <c>--url</c> or <c>--phone</c>). The default is the webcam
    /// from appsettings.json.
    /// </summary>
    public VideoSource Source { get; private init; } = new Webcam();

    /// <summary>
    /// Whether to show the virtual test object for demonstrations (<c>--demo</c>).
    /// </summary>
    public bool ShowDemoObject { get; private init; }

    /// <summary>
    /// Gets the file in which the movements are recorded, or <c>null</c> if nothing is recorded.
    /// </summary>
    public string? RecordPath { get; private init; }

    /// <summary>
    /// Parses the arguments. Unknown arguments are ignored.
    /// </summary>
    /// <param name="args">The arguments passed to the program.</param>
    /// <returns>The parsed options.</returns>
    /// <exception cref="ArgumentException">
    /// An option has a missing or invalid value, or there is more than one video source.
    /// </exception>
    public static CommandLineOptions Parse(string[] args)
    {
        VideoSource? source = null;
        bool showDemoObject = false;
        string? recordPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--phone" or "--smartphone" or "--remote":
                    SetSource(new PhoneCamera());
                    break;

                case "--demo":
                    showDemoObject = true;
                    break;

                case "--url":
                    SetSource(new NetworkCamera(GetValue(args, ref i)));
                    break;

                case "--replay":
                    SetSource(new RecordedMovements(GetValue(args, ref i)));
                    break;

                case "--record":
                    string path = GetValue(args, ref i);
                    recordPath = recordPath == null ? path : throw new ArgumentException("Use --record only once.");
                    break;

                case "--cam" or "--camera":
                    string value = GetValue(args, ref i);
                    if (!int.TryParse(value, out int index) || index < 0)
                    {
                        throw new ArgumentException($"'{value}' is not a valid camera index. Use a number such as 0 or 1.");
                    }

                    SetSource(new Webcam(index));
                    break;
            }
        }

        if (recordPath != null && source is { } chosen && chosen is RecordedMovements)
        {
            throw new ArgumentException("A replay cannot be recorded. Use either --record or --replay.");
        }

        return new CommandLineOptions { Source = source ?? new Webcam(), ShowDemoObject = showDemoObject, RecordPath = recordPath };

        // Otherwise, it would be unclear which source is used
        void SetSource(VideoSource newSource)
        {
            source = source.HasValue
                ? throw new ArgumentException("Choose only one video source: --cam, --url, --phone or --replay.")
                : newSource;
        }
    }

    private static string GetValue(string[] args, ref int i)
    {
        if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"The option {args[i]} needs a value.");
        }

        return args[++i];
    }
}
