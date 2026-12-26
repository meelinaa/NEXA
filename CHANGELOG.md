# Changelog

This file lists all important changes to NEXA. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

There are no releases yet. The list starts after the first prototype (28 August 2026).

## Unreleased

### Added
- **Emergency stop:** `Ctrl + Alt + P` stops all gestures in every program.
- **Error isolation:** An error in one gesture no longer affects the others. Errors in the recognition no longer end NEXA.
- **Settings check:** NEXA reports invalid values, misspelled settings and invalid start options at startup.
- **Multiple monitors:** With `UseAllMonitors` in `appsettings.json`, the pointer and held windows can use all monitors. Without it, they only use the primary one, as before.
- **Tests:** About 1,400 new tests. They include complete gesture sequences with real hand landmarks, drawn hands that the real models recognize, and architecture tests.
- **CI and code analysis:** GitHub Actions builds without warnings, checks the formatting and runs the tests on Windows and Linux. A time limit stops tests that hang. Every build checks the recommended .NET rules, the code style and the documentation comments.
- **Project files:** Shared build settings, central package versions and code style rules.
- **Mouse and windows:** Pinch clicks with double click, drag and drop and a right click. Zoom with two pinching hands, switching virtual desktops with three fingers, and the brightness with an "L" of the left hand.
- **Presenting and media:** A presentation mode with swipes, a light dot and a black screen. Drawing on the screen, the next or previous title with the thumb, and OBS scenes with one, two or three fingers.
- **Personal:** Own gestures with keys, programs or media keys as actions, profiles for single programs, head control with a click by a long blink, and a calibration for the reach and the trembling of the hand.
- **Easier to use:** Feedback directly on the desktop, a settings window whose changes NEXA takes over while it runs, a practice mode with hints, a wake gesture and an icon next to the clock.
- **Connected and protected:** A smart home lamp over MQTT, gesture plugins, and locking the PC when nobody is there.
- **Record and replay:** `--record` saves the recognized movements, and `--replay` plays them back instead of the camera.
- **Pointer prediction:** `Filtering:PredictionMilliseconds` moves the pointer ahead of fast hands. It is off by default.
- **README:** Animations of all gestures and functions.
- **Overview of all gestures:** The key `0` shows every function with its key, its gesture and whether it is on.
- **Basic functions first:** At the first start, only the pointer with its clicks, scrolling, windows and the volume are on, plus own gestures and plugins. NEXA remembers every switch in `%LOCALAPPDATA%\NEXA\functions.json`.

### Changed
- **.NET 11:** NEXA now uses .NET 11 and C# 15. It needs the .NET 11 SDK and an x64 processor with SSE4.2 and POPCNT. With .NET 10 and .NET 11, all models return exactly the same values. The tests now use xUnit v3.
- **Start options:** If you choose more than one video source, NEXA explains the error. Before, it silently used one of them.
- **Structure:** The projects are now in `src`, `tests` and `benchmarks`. Controllers and renderers are in the new `NEXA.Presentation` project. The gesture logic in `NEXA.Domain` only uses .NET, without OpenCV or Windows types.
- **Gesture coordination:** A central coordinator decides which gesture may act. Before, gestures blocked each other, so scrolling, undo/redo and maximizing never worked in the app.
- **Hand poses:** All gestures use the same rules for extended and folded fingers. Their limits are based on the public dataset HaGRIDv2 and cause far fewer accidental actions, but some real poses are recognized a little less often. If the wrong pose is recognized for up to 0.15 s, the volume, screenshot, undo/redo and microphone gestures continue.
- **Distance to the camera:** Distances and speeds in the camera image are now relative to the size of the hand or the face.
- **Hand tracking:** NEXA follows known hands and only searches the whole image when it has to. Calm hands jitter less and are recognized faster. Fast hands take as long as before.
- **Speed:** A separate thread reads the camera, and NEXA only processes the newest frame. Hands and face are recognized in parallel with fewer threads per model. Semi-transparent overlays only change their own area instead of copying the whole image.
- **Memory:** NEXA releases the examined parts of the image immediately. Before, they could use several gigabytes for a while.
- **Language:** All texts are now in English.
- **Programs that hang:** They no longer block NEXA.
- **Closing NEXA:** Closing its window or the console now ends NEXA cleanly.
- **Own gestures:** Switching them on with `5` reads `gestures.json` again, so a changed action works without a restart.
- **HUD:** It only lists the functions that are on, and its last line points to the overview.
- **Practice:** Each exercise switches its gesture on while it runs, so it also works for a gesture that is off.
- **Lamp and OBS:** Their modes can only be switched on once they are set up. Before, they blocked the other gestures without doing anything.

### Removed
- **Phone camera:** `--phone` and the website for the phone are removed. In the prototype, any website that was open in a browser could send images to NEXA and so control the mouse. NEXA no longer needs ASP.NET Core.

### Fixed
- Each hand has its own ID and its own filters, so control no longer jumps between hands.
- If no frames arrive for more than half a second, all gestures start over.
- A webcam or a stream is opened again after 3 seconds without frames.
- Screenshots show the whole primary screen at full resolution, and errors are reported. Two peace signs no longer take a screenshot.
- NEXA no longer depends on the regional format of Windows. With some formats, such as Persian, Saudi Arabian or Swedish, drawing texts caused errors that could even end NEXA.
- A half-closed hand no longer starts to scroll.
- Maximized windows are restored before they are moved. After a monitor throw, they are maximized again.
- Minimized windows can no longer be thrown to another monitor, because only their placeholder moved. The arrow only appears if a window was really moved.
- Docked windows no longer undock while the hand is still.
- After undocking, a window immediately follows the hand. Before, it was in the wrong place for a moment.
- NEXA uses the new device when Windows changes the default speakers or microphone, including devices that are connected later. If a device stops responding, NEXA opens it again and repeats the action, unless this would change the volume. The other device is not affected.
- If something else changes the volume during the volume gesture, the gesture starts over with the new value. Otherwise, headphones could suddenly play at the volume of the speakers.
- Long window titles no longer extend beyond the HUD.
- Loading a model no longer crashes the process. The session options could be freed while native code still used them.

### Security
- Passwords for MQTT and OBS are read from the Windows Credential Manager, never from `appsettings.json`.
- Plugins are only loaded from the folder `plugins` next to NEXA, and each loaded plugin is logged with a warning.
