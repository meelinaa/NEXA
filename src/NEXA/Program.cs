using System;
using System.Globalization;
using System.IO;
using global::NEXA.Application.Abstractions;
using global::NEXA.Application.Configuration;
using global::NEXA.DependencyInjection;
using global::NEXA.Engine;
using global::NEXA.Infrastructure.Calibration;
using global::NEXA.Infrastructure.Functions;
using global::NEXA.Startup;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

// ====================================================================================================
// N.E.X.A. - Neural EXtended Augmented-Reality Gesture Controller (MediaPipe ONNX + OpenCV + Win32)
// Main Application Bootstrap & Entry Point (Configured via Dependency Injection)
// ====================================================================================================

// 0. Start logging first. The program folder can be read-only, so the logs go to the user's local app data.
string logDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "logs");

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .WriteTo.Console(
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}",
        formatProvider: CultureInfo.InvariantCulture)
    .WriteTo.File(
        path: Path.Combine(logDirectory, "nexa-.log"),
        rollingInterval: RollingInterval.Day,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}",
        retainedFileCountLimit: 7,
        formatProvider: CultureInfo.InvariantCulture)
    .CreateLogger();

// Ctrl+C and closing the console end NEXA cleanly. This object is disposed last, after the logs have been saved.
using ExitHandler exit = new();

try
{
    return AppRunner.Run(() =>
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("==========================================================");
        Console.WriteLine("  N.E.X.A. - Neural Extended Augmented Reality Platform  ");
        Console.WriteLine("==========================================================");
        Console.ResetColor();

        // 1. Read the settings and the start options
        NexaConfiguration configuration = ConfigurationLoader.Load(AppContext.BaseDirectory);
        ConfigurationLoader.ApplyCalibration(configuration, new JsonCalibrationStore());
        CommandLineOptions commandLine = CommandLineOptions.Parse(args);

        // 2. Build the container. The validation reports services that cannot be created right away.
        ServiceCollection services = new();
        services.AddNexaServices(configuration, commandLine);

        // The switched functions are only saved for the real app, in %LOCALAPPDATA%\NEXA\functions.json
        services.AddSingleton<IFunctionSwitchStore>(new JsonFunctionSwitchStore());

        using ServiceProvider serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        // 3. Switch the functions as at the end of the last start. At the first start, only the basics are on.
        serviceProvider.GetRequiredService<FunctionSwitches>().ApplySaved();

        // 4. Run the engine until the user exits
        NexaEngine engine = serviceProvider.GetRequiredService<NexaEngine>();
        return engine.Run(exit.Token);
    });
}
finally
{
    Log.CloseAndFlush();
}
