# Changelog

This file lists all important changes to NEXA. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

There are no releases yet. The list starts after the first prototype (28 August 2026).

## Unreleased

### Added
- **Emergency stop:** `Ctrl + Alt + P` stops all gestures in every program.
- **Error isolation:** An error in one gesture no longer affects the others. Errors in the recognition no longer end NEXA.
- **Settings check:** NEXA reports invalid values, misspelled settings and invalid start options at startup.
- **Tests and CI:** More than 400 new tests, including complete gesture sequences with real hand landmarks. GitHub Actions builds without warnings, checks the formatting and runs the tests on Windows and Linux.
- **Project files:** Shared build settings, central package versions, code style rules and the MIT license.

### Changed
- **Structure:** The projects are now in `src`, `tests` and `benchmarks`. Controllers and renderers are in the new `NEXA.Presentation` project.
- **Gesture coordination:** A central coordinator decides which gesture may act. Before, gestures blocked each other, so scrolling, undo/redo and maximizing never worked in the app.
- **Speed:** A separate thread reads the camera, and NEXA only processes the newest frame. Hands and face are recognized in parallel with fewer threads per model.
- **Programs that hang:** They no longer block NEXA.
- **Closing NEXA:** Closing its window or the console now ends NEXA cleanly.

### Fixed
- Each hand has its own ID and its own filters, so control no longer jumps between hands.
- If no frames arrive for more than half a second, all gestures start over.
- A webcam or a stream is opened again after 3 seconds without frames.
- Screenshots show the whole primary screen at full resolution, and errors are reported. Two peace signs no longer take a screenshot.
- If the speakers or the microphone stop responding, NEXA opens the device again and repeats the action. The other device is not affected.
- Loading a model no longer crashes the process. The session options could be freed while native code still used them.

### Security
- The phone camera now uses HTTPS, a random access code and a certificate with a visible fingerprint. It only accepts images from one phone per start. Before, any website that was open in a browser could send images to NEXA.
