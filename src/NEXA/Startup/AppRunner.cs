using System;
using Serilog;

namespace NEXA.Startup;

/// <summary>
/// Runs NEXA, reports errors and returns the exit code.
/// </summary>
internal static class AppRunner
{
    /// <summary>
    /// Runs NEXA.
    /// </summary>
    /// <param name="run">Runs NEXA and returns whether it ended normally.</param>
    /// <returns>0 if NEXA ended normally, otherwise 1.</returns>
    public static int Run(Func<bool> run)
    {
        try
        {
            return run() ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[FATAL ERROR] {ex.Message}");
            Console.ResetColor();
            Log.Fatal(ex, "NEXA terminated unexpectedly.");

            return 1;
        }
    }
}
