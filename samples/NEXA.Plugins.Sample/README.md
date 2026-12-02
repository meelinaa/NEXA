# Writing a Gesture Plugin

This example adds one gesture to NEXA: an open hand that waves (three changes of direction within 1.5 seconds) shows the message "Hello!" in the camera window. Use it as a starting point for your own gestures.

<img src="../../assets/readme/plugins.webp" width="480" alt="A waving hand is recognized by a plugin, which appears in the list of gestures.">

## How It Works

A plugin is a .NET 11 class library with one or more classes that implement `IGesturePlugin` from [`NEXA.Plugins`](../../src/NEXA.Plugins/IGesturePlugin.cs):

```csharp
public sealed class WaveGesture : IGesturePlugin
{
    public string Name => "Wave";

    public void OnFrame(PluginFrame frame, IPluginActions actions)
    {
        // frame.Hands: every visible hand with its 21 points in pixels, its pose and whether it is the left hand
        // actions.PressKeys("Ctrl+Shift+S") or actions.ShowMessage("Hello!")
    }

    public void Reset()
    {
        // Forget everything in progress, for example at the emergency stop
    }
}
```

NEXA calls `OnFrame` once for every camera image, and `Reset` when the gestures are stopped or another gesture has priority. A plugin class needs a public constructor without parameters.

The points follow the order of MediaPipe: 0 is the wrist, 4 the thumb tip, 8 the index fingertip, and 12, 16 and 20 the other fingertips. `Pose` is the shape that NEXA recognized, for example `Pointing`, `Fist` or `OpenPalm`.

## Build and Install

```bash
dotnet build samples/NEXA.Plugins.Sample -c Release
```

Copy `NEXA.Plugins.Sample.dll` from `samples/NEXA.Plugins.Sample/bin/Release/net11.0/` into a folder named `plugins` next to `NEXA.exe`, and start NEXA. The HUD then lists the plugin, and `9` switches all plugins on and off.

The project references `NEXA.Plugins` with `Private="false"`, so the contract is not copied next to the plugin. NEXA always uses its own copy of the contract, even if a plugin brings one.

## Rules

- **Trust:** A plugin runs inside NEXA with all its rights. Only use plugins from sources you trust. NEXA logs a warning for every plugin it loads.
- **Errors:** If a plugin throws an exception in three frames in a row, NEXA switches only this plugin off. All other gestures go on.
- **Separate:** Each DLL is loaded in its own load context, so plugins can use different versions of the same library. NEXA reads the DLL into memory, so the file can be replaced while NEXA runs. The new version is loaded at the next start.
- **Short:** `OnFrame` runs in the main loop. A slow plugin makes every gesture slower, so keep the work per frame small.
