using System;

namespace NEXA.Startup;

/// <summary>
/// The options that can be passed when starting NEXA.
/// </summary>
public sealed record CommandLineOptions
{
    /// <summary>
    /// Index of the webcam (<c>--cam</c>). If it is not set, the value from appsettings.json is used.
    /// </summary>
    public int? CameraIndex { get; private init; }

    /// <summary>
    /// Address of a network video stream (<c>--url</c>).
    /// </summary>
    public string? StreamUrl { get; private init; }

    /// <summary>
    /// Whether to start the receiver for the smartphone camera (<c>--phone</c>).
    /// </summary>
    public bool UseSmartphone { get; private init; }

    /// <summary>
    /// Whether to show the virtual test object for demonstrations (<c>--demo</c>).
    /// </summary>
    public bool ShowDemoObject { get; private init; }

    /// <summary>
    /// Parses the arguments. Unknown arguments are ignored.
    /// </summary>
    /// <param name="args">The arguments passed to the program.</param>
    /// <returns>The parsed options.</returns>
    /// <exception cref="ArgumentException">An option has a missing or invalid value.</exception>
    public static CommandLineOptions Parse(string[] args)
    {
        CommandLineOptions options = new();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--phone" or "--smartphone" or "--remote":
                    options = options with { UseSmartphone = true };
                    break;

                case "--demo":
                    options = options with { ShowDemoObject = true };
                    break;

                case "--url":
                    options = options with { StreamUrl = GetValue(args, ref i) };
                    break;

                case "--cam" or "--camera":
                    string value = GetValue(args, ref i);
                    if (!int.TryParse(value, out int index) || index < 0)
                    {
                        throw new ArgumentException($"'{value}' is not a valid camera index. Use a number such as 0 or 1.");
                    }

                    options = options with { CameraIndex = index };
                    break;
            }
        }

        return options;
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
