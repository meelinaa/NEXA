# N.E.X.A. — Neural EXtended Augmented-Reality Platform

[![CI](https://github.com/meelinaa/NEXA/actions/workflows/ci.yml/badge.svg)](https://github.com/meelinaa/NEXA/actions/workflows/ci.yml)

> **Real-Time Touchless Control for Windows 10/11**  
> Translates hand and face landmarks into Windows actions, using local ONNX neural networks and a webcam or a phone camera.

<!-- 
  =======================================================================
  DEMO PLACEHOLDER: Insert your high-resolution animated demo GIF/MP4 here
  Example: ![NEXA Spatial Control Demo](assets/demo.gif)
  =======================================================================
-->
```
                                 +------------------------+
                                 | Webcam, Stream, Phone  |
                                 +-----------+------------+
                                             |
                                        (Mat Frames)
                                             v
                      +----------------------------------------------+
                      |       NEXA Vision Pipeline (ONNX, CPU)       |
                      |   - Palm Detection (SSD Anchor Regressor)    |
                      |   - Hand Pose Estimation (21 3D Landmarks)   |
                      |   - BlazeFace & FaceMesh (468 Landmarks)     |
                      +----------------------+-----------------------+
                                             |
                              (Tracked Hands, 1€ Filters per Hand)
                                             v
                      +----------------------------------------------+
                      |       Gesture Coordinator & Arbitrator       |
                      |  - Fixed Order, Priorities, Error Isolation  |
                      |  - Finite State Machines & Trend Regression  |
                      +----------------------+-----------------------+
                                             |
                                     (Windows Commands)
                                             v
                      +----------------------------------------------+
                      |  Native Windows Interop & Core Audio Sinks   |
                      |  - SetWindowPos / Win32 Mouse & Keyboard     |
                      |  - MMDeviceEnumerator & IAudioEndpointVolume |
                      +----------------------------------------------+
```

---

## 1. Overview & Capabilities

N.E.X.A. is a local desktop application built with **C# 15 and .NET 11**. It turns a webcam or a phone camera into a touchless controller for Windows: you can move the mouse, scroll, manage windows, change the volume, take screenshots and lock the PC with hand gestures. A **Hexagonal Architecture (Ports & Adapters)** separates the gesture logic from the Windows APIs.

### Key Highlights
- **Fully Local:** NEXA needs no cloud service and collects no telemetry. ONNX Runtime runs all four models on the CPU, so no GPU is required.
- **Measured Performance:** On the test PC, the recognition of a still image with two hands and one face takes about 8 ms. With the ONNX Runtime defaults, it took 44 ms and used far more CPU cores ([details](#8-performance)).
- **Emergency Stop:** `Ctrl + Alt + P` stops all gestures, no matter which program is active. They stay off until you press `P` in the NEXA window.
- **Phone as a Camera:** Scan a QR code, and the phone sends its camera images over HTTPS. A random access code protects the connection, and only one phone can connect per start ([setup](#phone-camera)).
- **Gesture Coordination:** Only one gesture can act at a time. Two-hand gestures can interrupt one-hand gestures, and nothing can interrupt a window that is being held. Interrupted gestures start over, so they never continue with outdated values.
- **Stable Hand Tracking:** NEXA follows calm hands instead of searching the whole image in every frame. This makes them steadier. Every hand keeps its own ID and its own **$1\text{€}$ filters**. A hand that is detected twice only counts once, and control does not jump between hands.
- **Error Isolation:** An error in one gesture does not affect the others. After repeated errors, only that gesture is switched off. Errors in the recognition do not end NEXA either.
- **Validated Settings:** `appsettings.json` is checked at startup. Invalid values and misspelled settings are reported instead of being ignored.

---

## 2. Gestures

All gestures use landmarks from the camera image. Distances and speeds in this image are relative to the size of the hand or the face, so they do not depend on the distance to the camera. The values below are the defaults.

| Category | Gesture | Conditions | Windows Action | Visual Feedback |
| :--- | :--- | :--- | :--- | :--- |
| **Mouse Navigation** | **Pointing index finger** or pinch | Visible for 2 frames in a row. Can interrupt other one-hand gestures. | Moves the cursor with a $2.5\text{px}$ deadzone and speed-dependent smoothing. | — |
| **Dwell Click** | **Hold the pointer still** | Stay within $28\text{px}$ for $0.85\text{s}$. For another click, move the pointer away or point again. | Left click (`SendInput`). | Progress ring at the fingertip and a ripple after the click. |
| **Window Drag** | **Fist** | Hold a fist over a window for $2.0\text{s}$. | Resizes the window to half the width and height of the monitor and moves it with the hand (`SetWindowPos`). Maximized windows are restored first. | Countdown ring, then a frame with the window title. |
| **Window Docking** | **Drag to a screen edge** | Move the held window to an edge or a corner. | Docks the window to one of four screen halves or four corners. | Frame with the docking position. |
| **Window Resize** | **Second hand** | While holding a window, change the distance between thumb and index finger of the other hand. | Resizes the window around its center. | Line between the fingers and the current scale. |
| **Scrolling** | **Open hand, swipe up or down** | Up to $3\text{s}$ after pointing or the previous swipe. Faster than $1.6$ palm sizes per second. | Scrolls with momentum (`WHEEL_DELTA` 120). Moving the hand up scrolls down. | Animated arrow. |
| **Volume** | **"L" with one hand** | Only one hand may be visible. Turn the hand. | $75^\circ$ cover the whole volume range. The volume changes by at most 2 percentage points per frame. | Circular gauge with volume and angle. |
| **Screenshot** | **"L" with both hands** | Let the fingertips touch for $2.0\text{s}$. | Saves the primary screen at full resolution as a PNG in `Pictures\NEXA-Screenshots` and copies it to the clipboard. | Frame between both hands, flash and result. |
| **Media Control** | **Clap** | Bring both open palms together. | Play/Pause (`VK_MEDIA_PLAY_PAUSE`). | Animated circle. |
| **Maximize** | **Touch fingertips, then pull them apart** | Touch with both index fingers and pull them apart within $0.6\text{s}$. Up to $3\text{s}$ after releasing a held window. | Maximizes the window (`ShowWindowAsync`). | Line between the fingertips, then an animated circle. |
| **Minimize** | **Move both hands down** | Both hands move at the same time. Up to $3\text{s}$ after releasing a held window. | Minimizes the window (`ShowWindowAsync`). | Animated circle. |
| **Monitor Throw** | **Swipe sideways with the edge of the hand** | Needs a window that was held before. | Moves this window to the next monitor. A maximized window stays maximized, and a minimized one is ignored. | Highlighted hand edge and an arrow. |
| **Lock PC** | **Open → Fist → Open → Fist with both hands** | Each step must be visible for 2 frames in a row and follow within $0.8\text{s}$. | `LockWorkStation`. | Steps with a countdown bar. |
| **Undo / Redo** | **Turn a peace sign** | Turn the hand by at least $42^\circ$. | Left: `Ctrl + Z`, right: `Ctrl + Y`. | Dial with the angle. |
| **Microphone Mute** | **Four fingers in front of the mouth** | $2.0\text{s}$ with a visible face. $5.0\text{s}$ cooldown. | Toggles the default microphone. | Progress ring at the mouth and a status message. |
| **Speaker Mute** | **Both hands at the ears** | $2.0\text{s}$. The face must have been visible within the last second when the hold starts. $5.0\text{s}$ cooldown. | Toggles the default speakers. | Progress rings at the ears and a status message. |

If no frames arrive for more than half a second, all gestures start over. The missing time therefore never counts as holding a gesture.

Ten controllers implement these gestures. With `--demo`, an eleventh one shows a virtual object that can be grabbed and scaled. It never blocks the real gestures.

---

## 3. Architecture & Design Patterns

NEXA is a **multi-project hexagonal solution (.NET 11)** that separates the gesture logic from the hardware and Windows adapters:

```mermaid
graph TD
    A["Frame source (webcam, network stream or phone)"] --> X["FrameGrabber (own thread, newest frame only)"]
    X --> B["NexaEngine (main loop)"]
    B --> V["ParallelVisionPipeline (hands and face in parallel)"]
    V --> C["HandTracker (palm detection and hand landmarks)"]
    V --> D["FaceTracker (BlazeFace and Face Mesh)"]
    C --> E["HandTrackManager (IDs, duplicates, 1€ filters per hand)"]
    E --> F["HandGestureClassifier"]
    F --> G["FrameContext"]
    D --> G
    G --> H["GestureCoordinator (order, priorities, error isolation)"]
    S["Emergency stop (Ctrl+Alt+P)"] --> H
    H --> I["Gesture controllers (one vertical slice per gesture)"]
    I --> J["Ports (IInputSink, IAudioSink, IScreenshotSink)"]
    J --> K["Windows adapters (Win32 API, Core Audio COM, GDI)"]
```

### Solution Layout

```text
NEXA/
├── NEXA.slnx
├── src/
│   ├── NEXA.Domain/             # Core: only uses .NET, no packages and no other NEXA projects
│   │   ├── Abstractions/        # Ports that gestures need (IInputSink, IAudioSink, IScreenshotSink, ...)
│   │   ├── Filter/              # 1€-filter signal smoothing
│   │   ├── Gestures/            # Arbitration/ + one folder per feature (detector, state)
│   │   ├── Timing/              # Timers based on TimeProvider
│   │   └── Tracking/            # Face and hand models, hand shapes and poses
│   ├── NEXA.Application/        # Configuration, gesture coordinator, emergency stop, frame grabber
│   │   └── Abstractions/        # Ports for the main loop (IFrameSource, IVisionPipeline, IDisplaySink, ...)
│   ├── NEXA.Infrastructure/     # Adapters (Capture with Phone/, Display, Input, Win32 Output) and ONNX Vision
│   ├── NEXA.Presentation/       # Gestures/ (controller, renderer per feature) and Overlays/
│   └── NEXA/                    # Host: Program, Startup, DependencyInjection, Engine, models
├── tests/
│   ├── NEXA.Domain.Tests/       # Logic tests that also run on Linux
│   ├── NEXA.Tests/              # Tests of all other layers, plus EndToEnd/ and Fakes/
│   ├── NEXA.BrowserTests/       # Tests of the phone website in Chrome
│   └── NEXA.TestSupport/        # Fakes and hand poses that several projects use
└── benchmarks/
    └── NEXA.Benchmarks/         # BenchmarkDotNet suite
```

`NEXA.Presentation` and `NEXA.Infrastructure` do not reference each other. Both depend only on `NEXA.Application` and `NEXA.Domain`, and `NEXA.Application` depends only on `NEXA.Domain`. The host `NEXA` connects all layers. Namespaces match the folder structure, and the feature folders use the same names in `NEXA.Domain/Gestures` and `NEXA.Presentation/Gestures`.

### Architectural Principles
1. **Hexagonal Domain (`NEXA.Domain`):** Contains filters, regression, hand tracking, gesture state machines and the ports for Windows actions. It only uses .NET, for example `Vector2` and `Rectangle`. Windows handles are hidden behind `WindowId`. `NEXA.Application` only uses OpenCV's image type, without processing the images. Architecture tests check these rules, the dependencies between the layers, and which projects can use internal members.
2. **Vertical Slices:** Most features (e.g. `Volume`, `Scroll`, `WindowGrab`, `HearNoEvil`) have a detector and a state class in `NEXA.Domain/Gestures/<Feature>`, and a controller and a renderer in `NEXA.Presentation/Gestures/<Feature>`.
3. **Central Gesture Coordination (`GestureCoordinator`):** Controllers only contain their own logic. The coordinator decides which gesture may run, based on a fixed order and four priorities: one hand, pointer, two hands and exclusive. It calls `Suspend()` on blocked gestures, which discards everything in progress. Cooldowns keep running. It also checks the emergency stop before every gesture.
4. **Controllable Time:** Gestures measure time with `TimeProvider`. Tests can therefore simulate several seconds in a fraction of a second, without waiting.
5. **Explicit Dependencies:** The Windows adapters are passed to the controllers through their constructors, so tests cannot use the real mouse, sound or screen by accident.
6. **One Testable Main Loop:** The window and its keys always use the same thread. Reading the camera has its own thread, and the recognition uses additional ones. The loop only knows interfaces, so tests run the real loop with simulated hands.

---

## 4. Technology Stack & Technical Justifications

| Component | Selected Technology | Technical Justification |
| :--- | :--- | :--- |
| **Runtime & Language** | **C# 15 / .NET 11** | Union types and closed class hierarchies, so that the compiler reports missing cases. `Span<T>` for memory access without copies, and the built-in `TimeProvider`. Preview features are not used. |
| **Computer Vision** | **OpenCvSharp4** | OpenCV bindings for capturing, transforming and displaying images, with direct access to the image data. |
| **Deep Learning Inference** | **Microsoft.ML.OnnxRuntime (CPU)** | Runs the models locally and needs no GPU. All sessions use the same settings. `EnableGpuAcceleration` requires the separate DirectML package. Without it, NEXA logs a warning and uses the CPU. |
| **Vision Models** | **MediaPipe Palm + HandPose + BlazeFace + Face Mesh** | Compact models for real-time recognition on standard PCs. |
| **Signal Processing** | **Custom 1€ Filter** | A low-pass filter that adapts to speed: it reduces jitter during slow movements and adds little delay during fast ones. |
| **OS Automation** | **Native Win32 Interop (`P/Invoke`)** | Direct use of `SetWindowPos`, `ShowWindowAsync`, `SendInput`, `keybd_event`, `RegisterHotKey` and `LockWorkStation`. |
| **Audio Subsystem** | **Windows Core Audio COM Interop** | Controls volume and mute without additional packages. Speakers and microphone are independent, so one still works if the other is missing. |
| **Phone Receiver** | **ASP.NET Core Kestrel** | An HTTPS server that needs no admin rights. Browsers only allow websites to use the camera over HTTPS. |
| **QR Code** | **Net.Codecrete.QrCodeGenerator** | A small library without further dependencies. A test reads the QR code back with OpenCV. |
| **Dependency Injection** | **Microsoft.Extensions.DependencyInjection** | Connects the ports to the adapters. The registrations are validated at startup. |
| **Unit Testing** | **xUnit v3, FakeTimeProvider and fake adapters** | More than 1,000 tests, including those in Chrome. None of them needs a camera or sound devices. Complete gesture sequences run with realistic hand landmarks and a simulated clock. |
| **Browser Testing** | **PuppeteerSharp and Chrome** | Checks the phone website in a browser without a window and with a simulated camera. PuppeteerSharp uses the installed Chrome, so the tests do not need to download a browser. Without Chrome, these tests are skipped. On GitHub, they would fail. |
| **Benchmarking** | **BenchmarkDotNet** | Measures the recognition, filters, coordinate mapping and regression. |
| **Code Analysis** | **.NET analyzers and `.editorconfig`** | The recommended rules of .NET 11 and the style rules apply to all projects. Four rules do not apply to tests or benchmarks, and one name is an exception. The reasons are in the code. |
| **Continuous Integration** | **GitHub Actions** | Builds without warnings, including those from the code analysis, and checks the formatting. All tests run on Windows, and the logic tests also run on Linux. A time limit stops tests that hang. |

---

## 5. Setup & Installation

### Prerequisites
- **Operating System:** Windows 10 (Build 19041+) or Windows 11 (64-bit).
- **Processor:** An x64 processor with SSE4.2 and POPCNT (x86-64-v2), which .NET 11 requires.
- **SDK and Runtimes:** [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). It includes the .NET 11 and ASP.NET Core 11 runtimes. A newer SDK can also build NEXA, but these two runtimes must be installed as well.
- **Camera:** A USB webcam, a network video stream or a phone in the same network. A GPU is not required.

### Quick Start
1. **Clone Repository:**
   ```bash
   git clone https://github.com/meelinaa/NEXA.git
   cd NEXA
   ```

2. **Verify Model Assets:**
   Ensure the pre-trained ONNX models are present in the `src/NEXA/models/` folder:
   - `palm_detection.onnx`
   - `handpose_estimation.onnx`
   - `blazeface.onnx`
   - `face_mesh.onnx`

   The hand models are required. Without the face models, NEXA runs without the two mute gestures.

3. **Run Application:**
   ```bash
   # Launch with the webcam from appsettings.json (index 0 by default)
   dotnet run --project src/NEXA

   # Launch with a specific camera index or network stream
   dotnet run --project src/NEXA -- --cam 1
   dotnet run --project src/NEXA -- --url "http://192.168.1.50:8080/video"

   # Use a phone as the camera (see below)
   dotnet run --project src/NEXA -- --phone

   # Show the virtual test object
   dotnet run --project src/NEXA -- --demo
   ```

   The video source is selected at startup. You can only choose one of `--cam`, `--url` and `--phone`. If no frames arrive for 3 seconds, a webcam or a stream is opened again. NEXA ends cleanly when you press `Q` or `ESC` in its window, close the window or the console, or press `Ctrl + C` in the console.

4. **Run Automated Test Suite:**
   ```bash
   dotnet test
   ```

### Phone Camera
1. Connect the PC and the phone to the same network. **Only use a network you trust.**
2. Start NEXA with `--phone`. If Windows Firewall asks, allow access for private networks.
3. Scan the QR code in the NEXA window with the phone.
4. The browser warns about the certificate, because NEXA creates its own one at every start. Open the certificate details and compare the SHA-256 fingerprint with the one in the NEXA window. **Only continue if they are the same.** Otherwise, someone else in the network may be intercepting the connection.
5. Tap **Start camera**, allow access and place the phone so that its front camera can see your hands.

The QR code contains a random 128-bit access code that changes at every start. Do not show it to others. As soon as a phone has sent a valid image, NEXA rejects all other devices and no longer shows the QR code. If the connection is lost, the website on the phone keeps trying to reconnect. To use another phone, restart NEXA.

### Settings
You can change the camera resolution, model paths, CPU threads per model, gesture thresholds, usable monitors and filter values in [`appsettings.json`](src/NEXA/appsettings.json). NEXA does not start with invalid values and names the affected setting. Log files are stored in `%LOCALAPPDATA%\NEXA\logs`.

---

## 6. Interactive Keyboard Controls

**Emergency stop:** `Ctrl + Alt + P` stops all gestures in every program. A red banner is shown until you press `P` in the NEXA window. If another program already uses these keys, NEXA shows a warning at startup. `P` in the NEXA window then still works.

While the camera feed window is focused, use the following hotkeys to toggle features and visual layers:

| Key | Action / Feature Toggle |
| :---: | :--- |
| `ESC` / `Q` | Exit application cleanly |
| `P` | Stop All Gestures or Continue |
| `C` | Toggle Mouse Navigation & Dwell-Click |
| `W` | Toggle Swipe Scrolling |
| `G` | Toggle Window Grabbing & Dual-Hand Resizing |
| `T` | Toggle Two-Hand Gestures (Maximize / Minimize / Screenshot / Play-Pause) |
| `M` | Toggle Multi-Monitor Throw (Blade Swipe) |
| `V` | Toggle Volume Control (L-Gesture Rotary Dial) |
| `L` | Toggle Workstation Lock Gesture (Open-Fist-Open-Fist) |
| `U` | Toggle Undo / Redo Gesture (Peace Sign Wrist-Twist) |
| `X` | Toggle "Shhh" Microphone Mute (4 Fingers to Mouth) |
| `E` | Toggle "Hear No Evil" Speaker Sound Mute (Hands to Ears) |
| `F` | Show or Hide the Face Overlay |
| `S` | Toggle 1€-Filter Landmark Smoothing |
| `J` | Toggle Hand Skeleton Joint Nodes |
| `B` | Toggle Hand Bounding Boxes & HUD Labels |
| `R` | Reset the Virtual Test Object (only with `--demo`) |
| `H` | Toggle Real-Time Telemetry HUD Overlay |

---

## 7. Technical Highlights

- **The Compiler Finds Missing Cases (C# 15):** The video source is a [union type](src/NEXA/Startup/VideoSource.cs), so there can only be one: a webcam, a network stream or a phone. Before, several could be set, and NEXA silently used one of them. The actions with both hands are a [closed class hierarchy](src/NEXA.Domain/Gestures/TwoHand/TwoHandAction.cs), and only actions for windows have a window. Before, maximizing without a window was possible, but did nothing. If a `switch` expression misses a case, the compiler names it, and the CI fails.
- **Checked Matrix Access:** With an [extension indexer](src/NEXA.Infrastructure/Vision/MatrixExtensions.cs) of C# 15, calculations use `matrix[0, 2]`, although the class belongs to OpenCvSharp. OpenCvSharp checks neither the type of the values nor the position. With an image or a wrong position, it would return meaningless numbers, and writing could even crash the process. The indexer rejects both.
- **Always the Newest Frame:** If processing takes longer than the camera needs for a frame, unread frames would pile up and add delay. A separate thread therefore reads the camera and skips outdated frames. Three images are swapped instead of copied (triple buffering), so new frames need no new image memory.
- **Protected Phone Receiver:** The images control the mouse, so nobody else may send any. The receiver checks the access code, the origin of the website and the host name, only accepts images from the first phone, and only listens at one private address. It limits the file size and reads the image size before decoding, because even a small file can need several gigabytes of memory. The tests send allowed and forbidden requests to the real HTTPS server. They also compare its certificate with the fingerprint that NEXA shows. Other tests open the website in Chrome with a simulated camera, for example to restart the camera while an image is being sent. At this point, an earlier version stopped sending images but still said "Connected".
- **Programs That Hang Do Not Block NEXA:** `SetWindowPos`, `ShowWindow` and `BringWindowToTop` normally wait until the other program responds. A test program called them for a window that hung for 3 seconds, and each call took the full 3 seconds. NEXA uses the asynchronous variants, which returned after at most 0.2 ms. Windows makes the change as soon as the program responds again. Only `SetForegroundWindow` still took about 0.1 s.
- **Reading Keys Without Waiting:** `WaitKey(1)` from OpenCV took about 15 ms on the test PC, because Windows rounds such a short pause up. NEXA processes the window messages itself instead. Showing an image and reading the keys now takes less than 1 ms.
- **Speed-Adaptive 1€ Filter:** A standard low-pass filter adds a noticeable delay during fast hand movements. The $1\text{€}$ filter adjusts its cutoff frequency to the current speed. A still hand stays steady, while a fast one is followed with little delay.
- **Following Instead of Searching:** The landmarks of a known hand show which part of the next image to examine. NEXA only searches the whole image while no hand is known or one is missing, if a hand is uncertain or has moved a lot, and otherwise in the first frame after 100 ms (every fourth frame at 30 FPS). While a hand is still, the same part is examined again. Otherwise, the landmarks and this part would keep changing each other: In a photo, they moved by up to 3.7 pixels per frame. [Measurements with real videos](#hand-tracking) led to these rules.
- **Tracking Across Frames:** The `HandTrackManager` matches new detections to known hands by distance and side. If the hand in control is missing for up to 300 ms, the other known hand does not take over. The rules for duplicates are based on measurements:
  - **Same side:** In test photos, duplicates were at most 1.06 palm sizes apart, real pairs of hands at least 1.66.
  - **Different sides:** The model sometimes mixes up left and right. A single hand could then count as two, which can even look like a clap. With drawn hands, these duplicates were at most 0.56 palm sizes apart. Two touching hands can be just as close, so they only count as two if both were visible nearby before.
- **Relative Window Movement:** A held window moves relative to the position where it was grabbed, so it does not jump to the hand. Its size is stored separately and changes around its center.
- **State Machines with Time Limits:** Gestures with several steps, such as locking the PC, only count consecutive frames. Each transition has a time limit ($0.8\text{s}$ for the PC lock), and cooldowns prevent repeated actions.
- **Native Memory:** Loading a model many times could crash the process. Once .NET had optimized the loading method, the garbage collector could free the session options while the native code still used them. A missing `using` was the cause. A stress test shows the problem in Release mode: With `using`, 10 of 10 complete runs of `NEXA.Tests` passed. Without it, all 10 crashed. Another missing `using` wasted memory: A part of an image keeps the memory of the whole image until it is released. The garbage collector rarely did this, because it only sees a small .NET object. In a test with 1,500 frames, the process grew to about 3 GB. Now it needs about 200 MB, and all landmarks are exactly the same.
- **Independent of the Windows Region:** Depending on the region, .NET writes numbers with characters that OpenCV cannot draw. With the Persian region, this ended the app with the first frame. NEXA now always uses the same number format. A single class draws all texts and replaces such characters, and an architecture test makes sure that no other class draws text. The tests use these characters on purpose.
- **Realistic Gesture Tests:** Hand landmarks detected in public MediaPipe test photos, along with poses derived from them, run through the same dependency injection setup as in the app. Fakes replace the Windows adapters. These tests reveal when gestures block each other, which tests of a single detector cannot show.
- **Tests from the Image to the Action:** The real models recognize simple drawn hands, even their gestures. Two tests show such images to the real main loop and check that the cursor moves and the PC is locked. Only the hardware and Windows are replaced. One of these tests found an endless loop in the hand tracking that the tests with simulated models had missed.

---

## 8. Performance

All values were measured on an AMD Ryzen 9 9950X3D (16 cores, 32 threads) with Windows 11 and ONNX Runtime 1.29 on the CPU. They were measured with .NET 10. NEXA now uses .NET 11, which is [equally fast](#net-10-and-net-11). Other PCs will give different results.

### Recognition
A still image with two hands and one face, measured with BenchmarkDotNet. Camera, display and Windows actions are not included:

| Threads per Model | Spinning | One After Another | Hands and Face in Parallel |
| :---: | :---: | ---: | ---: |
| ONNX Runtime default | on (default) | 46.4 ms | 44.3 ms |
| ONNX Runtime default | off | 13.0 ms | 10.5 ms |
| 2 | on | 9.4 ms | 7.7 ms |
| **2 (NEXA default)** | **off (NEXA default)** | 9.7 ms | **7.8 ms** |

All variants allocated 14 to 15 KB of managed memory per frame.

- **Why fewer threads are faster:** By default, each model creates threads for all physical cores. After each run, these threads keep checking for new work ("spinning") and slow down the other models.
- **Hands and face in parallel:** With the NEXA defaults, this reduced the time from 9.7 to 7.8 ms. With the ONNX Runtime defaults, the difference was smaller than the variation (standard deviation of about 7 ms).
- **CPU load:** In an earlier test with three photos and the models running one after another, the NEXA defaults used 2–3 logical cores. The ONNX Runtime defaults used 24–27. Turning off spinning hardly affected the speed, but roughly halved the CPU load with two threads.
- **Memory:** The indexer of `DenseTensor` allocates an array for every single value. With test photos, this added up to 16–18 MB per frame. Writing directly to the buffer reduced this to about 20 KB.

Run this benchmark and the one for hand tracking on your own PC:

```bash
dotnet run -c Release --project benchmarks/NEXA.Benchmarks -- --filter "*VisionFrame*" "*HandTracking*"
```

### Hand Tracking
Two drawn hands, measured with BenchmarkDotNet for a 30 FPS camera. Searching the whole image in every frame is how NEXA used to work:

| Movement per Frame | Search in Every Frame | NEXA |
| :--- | ---: | ---: |
| 0.02 palm sizes (calm) | 7.7 ms | **4.9 ms** |
| 0.3 palm sizes (fast) | 7.4 ms | 7.4 ms |

The rules were developed with 14 freely licensed videos from [Wikimedia Commons](https://commons.wikimedia.org/) (28,120 frames, mostly sign language). Another 12 videos (5,901 frames) were only used to check them, never for tuning: once before and once after the last fixes, with almost the same results. The final results are:

| Measured per Frame | Search in Every Frame | NEXA |
| :--- | ---: | ---: |
| Hands in all frames | 4,621 | **4,974** |
| Average error (99th percentile) | 0.0433 (0.192) palm sizes | 0.0434 (0.194) palm sizes |
| Jitter of calm hands | 0.039 palm sizes | **0.012 palm sizes** |
| Time | 4.5 ms | 4.6 ms |

- **Error:** The exact positions are unknown. Each hand that both methods found in every fourth frame was therefore compared with an average: its landmarks from 16 slightly different parts of the image, half of them based on each method.
- **Jitter:** How far the landmarks deviate from a straight movement over three frames (median). Only hands that both methods followed without a gap and that moved less than 0.05 palm sizes per frame count. In the other 14 videos, NEXA reduced the jitter from 0.034 to 0.024.
- **Time:** In these videos, the hands often move fast or no hand is visible, so NEXA searches in 91 % of the frames.
- **Additional hands:** NEXA keeps more blurry hands, fists and hands at the edge of the image. In samples, 49 of 61 additional hands were real and in the right place. The others were feet in a video about weaving (9), a face, a head, and a blurry hand whose landmarks were partly on the face. In the scenes that were checked frame by frame, the search itself had first reported a hand there. NEXA then followed it for some frames.

NEXA does not contain any of these videos.

### Main Loop
This test used the real models and a real window. The camera was simulated, and the Windows actions were replaced. The age is the median time between the simulated capture and the display. Delays of a real camera and the monitor are not included:

| Camera | Image | Previous Main Loop | Current Main Loop |
| :---: | :--- | ---: | ---: |
| 30 FPS | One hand | 30.0 FPS, 12.1 ms old | 30.0 FPS, 4.5 ms old |
| 30 FPS | Two hands | 30.0 FPS, 13.6 ms old | 30.0 FPS, 6.4 ms old |
| 60 FPS | One hand | 59.2 FPS, 16.1 ms old | **60.0 FPS, 4.2 ms old** |
| 60 FPS | Two hands | 43.0 FPS, 19.8 ms old | **60.0 FPS, 5.4 ms old** |

Each value is the median of three runs. The images are photos, so the hands do not move and NEXA mostly follows them instead of searching. With moving hands, it takes longer: When the current loop still searched in every frame, the same images were 9.9 to 13.5 ms old. With 60 FPS and two hands, the previous loop could not process every frame, mainly because of `WaitKey(1)`. Slower PCs have not been measured.

### .NET 10 and .NET 11
The values above were measured with .NET 10 on a quiet PC. After the move to .NET 11, both versions were compared with the NEXA defaults, using a separate program that is not part of this repository. Other programs were running on the PC, so even normal benchmark runs of the same version differed by up to 52 %. Both versions therefore processed short parts of the same benchmarks in turns, in random order. Only neighboring measurements were compared, 300 pairs per benchmark:

| Benchmark | Time With .NET 11 Compared to .NET 10 (95 % Confidence Interval) |
| :--- | ---: |
| Two hands and one face, in parallel | +0.4 % (+0.1 to +0.9 %) |
| Two hands and one face, one after another | -0.1 % (-0.5 to +0.4 %) |
| Hand tracking, calm hands | +0.4 % (-0.3 to +0.9 %) |
| Hand tracking, fast hands | -0.4 % (-0.9 to +0.1 %) |
| Drawing a semi-transparent box | -0.1 % (-0.3 to +0.1 %) |

As a check, .NET 10 was also compared with itself (150 pairs). The differences were just as small, from -0.6 to +0.5 %, so both versions are equally fast within this accuracy. This was to be expected, because ONNX Runtime and OpenCV do most of the work in native code.

The recognition also stays the same: For 240 drawn images, all four models return exactly the same 1,534,333 values with both versions. As a check, one factor was changed by the smallest possible step. This changed 701 of 720 hands.

### Hand Poses
NEXA uses the same rules for all gestures to decide whether a finger is extended or folded ([`HandShape`](src/NEXA.Domain/Tracking/Hand/HandShape.cs)). Their limits were set with 16,476 hands from the validation data of [HaGRIDv2](https://github.com/hukenovs/hagrid), a public dataset for hand gestures. After that, they were checked once with 16,315 hands of other people from its test data:

| Pose | Used For | Recognized (Before → Now) | Examples of Wrong Detections (Before → Now) |
| :--- | :--- | :---: | :--- |
| L with one hand | Volume | 99.7 → 99.5 % | Pointing hands: 15.5 → **0.0 %** |
| L in a frame of both hands | Screenshot | 91.2 → 88.2 % | Hands with the rock sign: 72.8 → **0.3 %** |
| Open hand | Clap, PC lock | 100 → 100 % | OK signs: 86.7 → **0.8 %**, hands without a gesture: 89.7 → **54.7 %** |
| Fist | PC lock | 99.7 → 98.5 % | Gripping hands: 84.9 → **10.6 %** |
| Peace sign | Undo / Redo | 99.2 → 97.7 % | Hands without a gesture: 10.5 → **0.3 %** |
| Four fingers, folded thumb | Microphone | 76.0 → **99.0 %** | Claw-like hands: 49.6 → **3.1 %** |

The first values come from the previous rules, when most of these gestures had their own limits. They compared the fingertips with the base of the fingers and used limits of 1.05 to 1.30. The best limit for this ratio would have been 1.59. Comparing the fingertips with the middle joints works better. The new rules miss some real poses a little more often, but cause far fewer accidental actions. If the wrong pose is recognized for up to 0.15 s, these gestures continue (except the clap and the PC lock). If the hand itself is missing, they start over.

Only the hand landmarks, which MediaPipe had detected in the photos, and the image sizes were used. They show single moments, not movements. NEXA does not contain any data from the dataset.

---

## 9. Known Limitations & Roadmap

- **Windows Only:** Window control and audio use the Win32 and Core Audio APIs. Linux or macOS would need separate adapters. Only the logic tests in `NEXA.Domain.Tests` also run on Linux.
- **Phone Camera:** The website and the receiver were tested together in desktop Chrome with a simulated camera, but not yet with a real phone or Safari. If you confirm the certificate warning without comparing the fingerprint, an attacker in the same network could intercept the connection and send their own images. NEXA recognizes the phone by its IP address, so it has to be restarted if this address changes. A device that keeps opening new connections can keep the phone from connecting. After a crash, signing out or shutting down, the private key of the certificate can stay in the Windows user profile. The certificate expires after 7 days.
- **Multiple Monitors:** By default, the pointer and held windows only use the primary monitor. With `UseAllMonitors` in `appsettings.json`, they use all of them. The same hand movement then covers a larger area, so the pointer becomes less precise. This setting was only tested with simulated monitors.
- **Display Scaling:** Screenshots always use the full resolution. Mouse and window positions use the scaled coordinates that Windows provides.
- **Occlusion:** If one hand covers the other, the models can briefly lose a hand or confuse both hands. In one of the 26 test videos, a fist that moved behind an open hand was therefore counted as a clap. Real claps have not been tested yet, so it is not clear how reliably they are recognized. Two hands that touch when they appear only count as two once they have moved apart.
- **Wrong Hands:** The models sometimes take feet, faces or heads for a hand. NEXA can then follow them for a few frames.

---

## 10. Development Approach

NEXA was conceptualized and developed with AI-assisted pair-programming workflows, where architectural decision-making, system modeling, signal processing design, and quality assurance were directed through iterative engineering refinement.

---

## 11. License

This project is licensed under the [MIT License](LICENSE).
