using System;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using global::NEXA.Application.Configuration;
using global::NEXA.DependencyInjection;
using global::NEXA.Engine;
using global::NEXA.Infrastructure.Adapters.Capture;
using global::NEXA.Startup;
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
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.File(
        path: Path.Combine(logDirectory, "nexa-.log"),
        rollingInterval: RollingInterval.Day,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}",
        retainedFileCountLimit: 7)
    .CreateLogger();

try
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("==========================================================");
    Console.WriteLine("  N.E.X.A. - Neural Extended Augmented Reality Platform  ");
    Console.WriteLine("==========================================================");
    Console.ResetColor();

    // 1. Read the settings and the start options
    NexaConfiguration configuration = ConfigurationLoader.Load(AppContext.BaseDirectory);
    CommandLineOptions commandLine = CommandLineOptions.Parse(args);

    // 2. Build the container. The validation reports services that cannot be created right away.
    ServiceCollection services = new();
    services.AddNexaServices(configuration, commandLine.ShowDemoObject);

    using ServiceProvider serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions
    {
        ValidateOnBuild = true,
        ValidateScopes = true
    });

    // 3. Select the video source. The smartphone receiver only starts when the user asks for it.
    SwitchableFrameSource frameSource = serviceProvider.GetRequiredService<SwitchableFrameSource>();

    if (commandLine.StreamUrl != null)
    {
        Console.WriteLine($"[INFO] Connecting directly to stream URL: {commandLine.StreamUrl}");
        frameSource.ConnectToRemoteStream(commandLine.StreamUrl);
    }
    else if (commandLine.UseSmartphone)
    {
        Console.WriteLine("[INFO] Activating Wireless Smartphone Camera Stream mode...");
        frameSource.SwitchMode(CameraSourceMode.SmartphoneStream);
    }

    // 4. Run the engine until the user exits
    NexaEngine engine = serviceProvider.GetRequiredService<NexaEngine>();
    bool finishedNormally = engine.Run(commandLine.CameraIndex ?? configuration.Camera.DeviceIndex);

    return finishedNormally ? 0 : 1;
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"[FATAL ERROR] {ex.Message}");
    Console.ResetColor();
    Log.Fatal(ex, "NEXA terminated unexpectedly.");

    return 1;
}
finally
{
    Log.CloseAndFlush();
}
