# N.E.X.A. — Neural EXtended Augmented-Reality Platform

> **Real-Time Touchless Control for Windows 10/11**  
> Translates hand and face landmarks into Windows actions, using local ONNX neural networks and a standard webcam.

<!-- 
  =======================================================================
  DEMO PLACEHOLDER: Insert your high-resolution animated demo GIF/MP4 here
  Example: ![NEXA Spatial Control Demo](assets/demo.gif)
  =======================================================================
-->
```
                                 +------------------------+
                                 | Webcam / Video Stream  |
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

N.E.X.A. is a local desktop application built with **C# 14 and .NET 10**. It turns a standard webcam into a touchless controller for Windows: you can move the mouse, scroll, manage windows, change the volume, take screenshots and lock the PC with hand gestures. A **Hexagonal Architecture (Ports & Adapters)** separates the gesture logic from the Windows APIs.

### Key Highlights
- **Fully Local:** NEXA needs no cloud service and collects no telemetry. ONNX Runtime runs all four models on the CPU, so no GPU is required.
- **Measured Performance:** On the test PC, the recognition of a frame with two hands and one face takes about 10 ms. With the ONNX Runtime defaults, it took 47 ms and used far more CPU cores ([details](#8-performance)).
- **Gesture Coordination:** Only one gesture can act at a time. Two-hand gestures can interrupt one-hand gestures, and nothing can interrupt a window that is being held. Interrupted gestures start over, so they never continue with outdated values.
- **Stable Hand Tracking:** Every hand keeps its own ID and its own **$1\text{€}$ filters**. Duplicate detections are merged, and control does not jump between hands.
- **Error Isolation:** An error in one gesture does not affect the others. After repeated errors, only that gesture is switched off.
- **Validated Settings:** `appsettings.json` is checked at startup. Invalid values and misspelled settings are reported instead of being ignored.

---

## 2. Gestures

All gestures use landmarks from the camera image. The values below are the defaults.

| Category | Gesture | Conditions | Windows Action | Visual Feedback |
| :--- | :--- | :--- | :--- | :--- |
| **Mouse Navigation** | **Pointing index finger** or pinch | Visible for 2 frames in a row. Can interrupt other one-hand gestures. | Moves the cursor with a $2.5\text{px}$ deadzone and speed-dependent smoothing. | — |
| **Dwell Click** | **Hold the pointer still** | Stay within $28\text{px}$ for $0.85\text{s}$. For another click, move the pointer away or point again. | Left click (`SendInput`). | Progress ring at the fingertip and a ripple after the click. |
| **Window Drag** | **Fist** | Hold a fist over a window for $2.0\text{s}$. | Resizes the window to half the screen width and height and moves it with the hand (`SetWindowPos`). | Countdown ring, then a frame with the window title. |
| **Window Docking** | **Drag to a screen edge** | Move the held window to an edge or a corner. | Docks the window to one of four screen halves or four corners. | Frame with the docking position. |
| **Window Resize** | **Second hand** | While holding a window, change the distance between thumb and index finger of the other hand. | Resizes the window around its center. | Line between the fingers and the current scale. |
| **Scrolling** | **Open hand, swipe up or down** | Up to $3\text{s}$ after pointing or the previous swipe. Speed above $0.16\text{px/ms}$. | Scrolls with momentum (`WHEEL_DELTA` 120). Moving the hand up scrolls down. | Animated arrow. |
| **Volume** | **"L" with one hand** | Only one hand may be visible. Turn the hand. | $75^\circ$ cover the whole volume range. The volume changes by at most 2 percentage points per frame. | Circular gauge with volume and angle. |
| **Screenshot** | **"L" with both hands** | Let the fingertips touch for $2.0\text{s}$. | Saves the primary screen at full resolution as a PNG in `Pictures\NEXA-Screenshots` and copies it to the clipboard. | Frame between both hands, flash and result. |
| **Media Control** | **Clap** | Bring both open palms together. | Play/Pause (`VK_MEDIA_PLAY_PAUSE`). | Animated circle. |
| **Maximize** | **Touch fingertips, then pull them apart** | Touch with both index fingers and pull them apart within $0.6\text{s}$. Up to $3\text{s}$ after releasing a held window. | Maximizes the window (`ShowWindow`). | Line between the fingertips, then an animated circle. |
| **Minimize** | **Move both hands down** | Both hands move at the same time. Up to $3\text{s}$ after releasing a held window. | Minimizes the window (`ShowWindow`). | Animated circle. |
| **Monitor Throw** | **Swipe sideways with the edge of the hand** | Needs a window that was held before. | Moves this window to the next monitor. | Highlighted hand edge and an arrow. |
| **Lock PC** | **Open → Fist → Open → Fist with both hands** | Each step must be visible for 2 frames in a row and follow within $0.8\text{s}$. | `LockWorkStation`. | Steps with a countdown bar. |
| **Undo / Redo** | **Turn a peace sign** | Turn the hand by at least $42^\circ$. | Left: `Ctrl + Z`, right: `Ctrl + Y`. | Dial with the angle. |
| **Microphone Mute** | **Four fingers in front of the mouth** | $2.0\text{s}$ with a visible face. $5.0\text{s}$ cooldown. | Toggles the default microphone. | Progress ring at the mouth and a status message. |
| **Speaker Mute** | **Both hands at the ears** | $2.0\text{s}$. The face must have been visible within the last second when the hold starts. $5.0\text{s}$ cooldown. | Toggles the default speakers. | Progress rings at the ears and a status message. |

Ten controllers implement these gestures. With `--demo`, an eleventh one shows a virtual object that can be grabbed and scaled. It never blocks the real gestures.

---

## 3. Architecture & Design Patterns

NEXA is a **multi-project hexagonal solution (.NET 10)** that separates the gesture logic from the hardware and Windows adapters:

```mermaid
graph TD
    A["Frame source (webcam or network stream)"] --> B["NexaEngine (main loop)"]
    B --> C["HandTracker (palm detection and hand landmarks)"]
    B --> D["FaceTracker (BlazeFace and Face Mesh)"]
    C --> E["HandTrackManager (IDs, duplicates, 1€ filters per hand)"]
    E --> F["HandGestureClassifier"]
    F --> G["FrameContext"]
    D --> G
    G --> H["GestureCoordinator (order, priorities, error isolation)"]
    H --> I["Gesture controllers (one vertical slice per gesture)"]
    I --> J["Ports (IInputSink, IAudioSink, IScreenshotSink)"]
    J --> K["Windows adapters (Win32 API, Core Audio COM, GDI)"]
```

### Solution Layout

```text
NEXA/
├── NEXA.slnx
├── src/
│   ├── NEXA.Domain/             # Core: no references to other NEXA projects
│   │   ├── Abstractions/        # Ports (IInputSink, IAudioSink, IFrameSource, ...) and gesture contracts
│   │   ├── Filter/              # 1€-filter signal smoothing
│   │   ├── Gestures/            # Arbitration/ + one folder per feature (detector, state)
│   │   ├── Timing/              # Timer based on TimeProvider
│   │   └── Tracking/            # Detection, Face and Hand tracking models
│   ├── NEXA.Application/        # Configuration, gesture coordinator, frame pipeline, shared helpers
│   ├── NEXA.Infrastructure/     # Adapters (Capture, Display, Win32 Output) and ONNX Vision
│   ├── NEXA.Presentation/       # Gestures/ (controller, renderer per feature) and Overlays/
│   └── NEXA/                    # Host: Program, Startup, DependencyInjection, Engine, models
├── tests/
│   └── NEXA.Tests/              # Mirrors the src layers, plus EndToEnd/ and Fakes/
└── benchmarks/
    └── NEXA.Benchmarks/         # BenchmarkDotNet suite
```

`NEXA.Presentation` and `NEXA.Infrastructure` do not reference each other. Both depend only on `NEXA.Application` and `NEXA.Domain`, and `NEXA.Application` depends only on `NEXA.Domain`. The host `NEXA` connects all layers. Namespaces match the folder structure, and the feature folders use the same names in `NEXA.Domain/Gestures` and `NEXA.Presentation/Gestures`.

### Architectural Principles
1. **Hexagonal Domain (`NEXA.Domain`):** Contains filters, regression, hand tracking, gesture state machines and the ports. It does not reference any other NEXA project. Its only external dependency is OpenCvSharp, mainly for types such as points and rectangles.
2. **Vertical Slices:** Most features (e.g. `Volume`, `Scroll`, `WindowGrab`, `HearNoEvil`) have a detector and a state class in `NEXA.Domain/Gestures/<Feature>`, and a controller and a renderer in `NEXA.Presentation/Gestures/<Feature>`.
3. **Central Gesture Coordination (`GestureCoordinator`):** Controllers only contain their own logic. The coordinator decides which gesture may run, based on a fixed order and four priorities: one hand, pointer, two hands and exclusive. It calls `Suspend()` on blocked gestures, which discards everything in progress. Cooldowns keep running.
4. **Controllable Time:** Gestures measure time with `TimeProvider`. Tests can therefore simulate several seconds within a few milliseconds, without waiting.
5. **Explicit Dependencies:** The Windows adapters are passed to the controllers through their constructors, so tests cannot use the real mouse, sound or screen by accident.

---

## 4. Technology Stack & Technical Justifications

| Component | Selected Technology | Technical Justification |
| :--- | :--- | :--- |
| **Runtime & Language** | **C# 14 / .NET 10** | Modern language features, `Span<T>` for memory access without copies, and the built-in `TimeProvider`. |
| **Computer Vision** | **OpenCvSharp4** | OpenCV bindings for capturing, transforming and displaying images, with direct access to the image data. |
| **Deep Learning Inference** | **Microsoft.ML.OnnxRuntime (CPU)** | Runs the models locally and needs no GPU. All sessions use the same settings. `EnableGpuAcceleration` requires the separate DirectML package. Without it, NEXA logs a warning and uses the CPU. |
| **Vision Models** | **MediaPipe Palm + HandPose + BlazeFace + Face Mesh** | Compact models for real-time recognition on standard PCs. |
| **Signal Processing** | **Custom 1€ Filter** | A low-pass filter that adapts to speed: it reduces jitter during slow movements and adds little delay during fast ones. |
| **OS Automation** | **Native Win32 Interop (`P/Invoke`)** | Direct use of `SetWindowPos`, `SendInput`, `keybd_event` and `LockWorkStation`. |
| **Audio Subsystem** | **Windows Core Audio COM Interop** | Controls volume and mute without additional packages. Speakers and microphone are independent, so one still works if the other is missing. |
| **Dependency Injection** | **Microsoft.Extensions.DependencyInjection** | Connects the ports to the adapters. The registrations are validated at startup. |
| **Unit Testing** | **xUnit, FakeTimeProvider and fake adapters** | More than 300 tests that need neither a camera nor sound devices. Complete gesture sequences run with realistic hand landmarks and a simulated clock. |
| **Benchmarking** | **BenchmarkDotNet** | Measures the recognition, filters, coordinate mapping and regression. |

---

## 5. Setup & Installation

### Prerequisites
- **Operating System:** Windows 10 (Build 19041+) or Windows 11 (64-bit).
- **Runtime:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or higher.
- **Camera:** A standard USB webcam or a network video stream. A GPU is not required.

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

   # Show the virtual test object
   dotnet run --project src/NEXA -- --demo
   ```

   The video source is selected at startup. `--phone` starts the smartphone receiver. It is an unfinished prototype and never starts on its own (see [Known Limitations](#9-known-limitations--roadmap)).

4. **Run Automated Test Suite:**
   ```bash
   dotnet test
   ```

### Settings
You can change the camera resolution, model paths, CPU threads per model, gesture thresholds and filter values in [`appsettings.json`](src/NEXA/appsettings.json). NEXA does not start with invalid values and names the affected setting. Log files are stored in `%LOCALAPPDATA%\NEXA\logs`.

---

## 6. Interactive Keyboard Controls

While the camera feed window is focused, use the following hotkeys to toggle features and visual layers:

| Key | Action / Feature Toggle |
| :---: | :--- |
| `ESC` / `Q` | Exit application cleanly |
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

- **Speed-Adaptive 1€ Filter:** A standard low-pass filter adds a noticeable delay during fast hand movements. The $1\text{€}$ filter adjusts its cutoff frequency to the current speed. A still hand stays steady, while a fast one is followed with little delay.
- **Tracking Across Frames:** The `HandTrackManager` matches new detections to known hands by distance and side. If the hand in control is missing for up to 300 ms, the other hand does not take over. The rule for duplicates is based on test photos: duplicates were at most 1.06 palm sizes apart, real pairs of hands at least 1.66.
- **Relative Window Movement:** A held window moves relative to the position where it was grabbed, so it does not jump to the hand. Its size is stored separately and changes around its center.
- **State Machines with Time Limits:** Gestures with several steps, such as locking the PC, only count consecutive frames. Each transition has a time limit ($0.8\text{s}$ for the PC lock), and cooldowns prevent repeated actions.
- **Native Memory Safety:** Loading a model many times could crash the process. Once .NET had optimized the loading method, the garbage collector could free the session options while the native code still used them. A missing `using` was the cause. In 10 complete test runs, the new stress test found no crash with `using`, while 9 of 10 runs without it were aborted.
- **Realistic Gesture Tests:** Hand landmarks detected in public MediaPipe test photos, along with poses derived from them, run through the same dependency injection setup as in the app. Fakes replace the Windows adapters. These tests reveal when gestures block each other, which tests of a single detector cannot show.

---

## 8. Performance

These values only cover the recognition. Camera, display and Windows actions are not included. They were measured on an AMD Ryzen 9 9950X3D (16 cores, 32 threads) with Windows 11, .NET 10 and ONNX Runtime 1.29 on the CPU. Other PCs will give different results.

One frame with two hands and one face, measured with BenchmarkDotNet:

| Threads per Model | Spinning | Time per Frame | Managed Memory per Frame |
| :---: | :---: | ---: | ---: |
| ONNX Runtime default | on (default) | 46.6 ms | 14.5 KB |
| ONNX Runtime default | off | 14.3 ms | 14.5 KB |
| 2 | on | 10.1 ms | 14.5 KB |
| **2 (NEXA default)** | **off (NEXA default)** | **10.5 ms** | **14.5 KB** |

- **Why fewer threads are faster:** The models run one after another. By default, each session creates threads for all physical cores. These threads keep checking for new work after each run ("spinning") and slow down the next model.
- **CPU load:** In a separate test with three photos, the NEXA defaults used 2–3 logical cores instead of 24–27. Turning off spinning made little difference to the speed but roughly halved the CPU load with two threads.
- **Memory:** The indexer of `DenseTensor` allocates an array for every single value. With test photos, this added up to 16–18 MB per frame. Writing directly to the buffer reduced this to about 20 KB.

Run the benchmark on your own PC:

```bash
dotnet run -c Release --project benchmarks/NEXA.Benchmarks -- --filter "*VisionFrame*"
```

---

## 9. Known Limitations & Roadmap

- **Windows Only:** Window control and audio use the Win32 and Core Audio APIs. Linux or macOS would need separate adapters. Parts of the test suite also require Windows.
- **Smartphone Receiver:** The receiver for the smartphone camera (`--phone`) is a prototype. Browsers only allow camera access over HTTPS, which it does not support yet, so streaming from a phone does not work. It also has no access protection and should not be used in shared networks.
- **Primary Monitor:** The pointer and the window drag only cover the primary monitor. Only the monitor throw moves windows to other monitors.
- **Display Scaling:** Screenshots always use the full resolution. Mouse and window positions use the scaled coordinates that Windows provides.
- **Asynchronous Main Loop:** `RunAsync` captures and processes frames on separate threads and is meant to reuse image buffers with `MatRingBuffer`. It is still experimental, and the app does not use it.
- **Fixed Pixel Values:** Some gestures still use fixed pixel distances. They can react differently depending on how far the hand is from the camera.
- **Occlusion:** If one hand covers the other, the models can briefly lose a hand or confuse both hands.

---

## 10. Development Approach

NEXA was conceptualized and developed with AI-assisted pair-programming workflows, where architectural decision-making, system modeling, signal processing design, and quality assurance were directed through iterative engineering refinement.

---

## 11. License

This project is licensed under the [MIT License](LICENSE).
