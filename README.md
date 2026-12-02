# N.E.X.A. — Neural EXtended Augmented-Reality Platform

[![CI](https://github.com/meelinaa/NEXA/actions/workflows/ci.yml/badge.svg)](https://github.com/meelinaa/NEXA/actions/workflows/ci.yml)

> **Real-Time Touchless Control for Windows 10/11**  
> Translates hand and face landmarks into Windows actions, using local ONNX neural networks and a webcam or a phone camera.

<p align="center">
  <img src="assets/readme/hero.webp" width="640" alt="Animation: a fist grabs a window and moves it, a pinch drags a file into a folder, three fingers switch the virtual desktop, and a turned L changes the volume.">
</p>
<p align="center"><sub>All animations in this README are drawn illustrations, not screen recordings. The left side shows what the camera sees, the right side what happens on the screen.</sub></p>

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

N.E.X.A. is a local desktop application built with **C# 15 and .NET 11**. It turns a webcam or a phone camera into a touchless controller for Windows: you can move and click the mouse, scroll, zoom, manage windows and virtual desktops, change the volume and the brightness, control slides, music, OBS and a smart home lamp, take screenshots and lock the PC with hand gestures, or move the pointer with your head. A **Hexagonal Architecture (Ports & Adapters)** separates the gesture logic from the Windows APIs.

### Key Highlights
- **Fully Local:** NEXA needs no cloud service and collects no telemetry. ONNX Runtime runs all four models on the CPU, so no GPU is required.
- **Measured Performance:** On the test PC, the recognition of a still image with two hands and one face takes about 8 ms. With the ONNX Runtime defaults, it took 44 ms and used far more CPU cores ([details](#9-performance)).
- **Emergency Stop:** `Ctrl + Alt + P` stops all gestures, no matter which program is active. They stay off until you press `P` in the NEXA window. With the phone camera, a button on the phone stops them too.
- **Phone as a Camera:** Scan a QR code, and the phone sends its camera images over HTTPS. A random access code protects the connection, and only one phone can connect per start ([setup](#phone-camera)).
- **Gesture Coordination:** Only one gesture can act at a time. Two-hand gestures can interrupt one-hand gestures, and nothing can interrupt a window that is being held. Interrupted gestures start over, so they never continue with outdated values.
- **Stable Hand Tracking:** NEXA follows calm hands instead of searching the whole image in every frame. This makes them steadier. Every hand keeps its own ID and its own **$1\text{€}$ filters**. A hand that is detected twice only counts once, and control does not jump between hands.
- **Error Isolation:** An error in one gesture does not affect the others. After repeated errors, only that gesture is switched off. Errors in the recognition do not end NEXA either.
- **Made for Your Hand:** You can record your own hand shapes and give them an action, change actions for each program, calibrate the pointer for a trembling hand, practice every gesture with hints, or control the pointer with your head and a long blink ([details](#3-more-gestures-and-features)).
- **Extensible:** Other developers can add gestures as plugins. A plugin that fails is switched off, and the other gestures go on.
- **Validated Settings:** `appsettings.json` is checked at startup and at every change while NEXA runs. Invalid values and misspelled settings are reported instead of being ignored. A small settings window changes the most important values.

---

## 2. Gestures

All gestures use landmarks from the camera image. Distances and speeds in this image are relative to the size of the hand or the face, so they do not depend on the distance to the camera. The values below are the defaults.

### At a Glance

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/mouse.webp" width="400" alt="A pointing hand moves, and the mouse pointer follows it across the desktop."><br><b>Move the Pointer</b> · <kbd>C</kbd><br>Point with the index finger.</td><td width="50%" valign="top"><img src="assets/readme/dwell.webp" width="400" alt="A pointing hand stops over a button. A ring fills at the fingertip, then the button is clicked."><br><b>Dwell Click</b> · <kbd>C</kbd><br>Hold the pointer still for 0.85 s.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/grab.webp" width="400" alt="A fist is held until a ring is full. The window gets smaller and follows the fist."><br><b>Grab a Window</b> · <kbd>G</kbd><br>Hold a fist over it for 2 s.</td><td width="50%" valign="top"><img src="assets/readme/dock.webp" width="400" alt="A fist drags a window to the left edge, and the window fills the left half of the screen."><br><b>Dock a Window</b> · <kbd>G</kbd><br>Drag it to an edge or a corner.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/resize.webp" width="400" alt="One hand holds a window as a fist, the other one spreads thumb and index finger, and the window grows."><br><b>Resize a Window</b> · <kbd>G</kbd><br>Spread thumb and index finger of the other hand.</td><td width="50%" valign="top"><img src="assets/readme/scroll.webp" width="400" alt="An open hand swipes up twice, and a page scrolls down with momentum."><br><b>Scroll</b> · <kbd>W</kbd><br>Swipe an open hand up or down.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/maximize.webp" width="400" alt="Two index fingers touch and pull apart, and a window fills the screen."><br><b>Maximize</b> · <kbd>T</kbd><br>Touch both index fingers, then pull them apart.</td><td width="50%" valign="top"><img src="assets/readme/minimize.webp" width="400" alt="Two open hands move down, and a window shrinks into the taskbar."><br><b>Minimize</b> · <kbd>T</kbd><br>Move both hands down.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/throw.webp" width="400" alt="The edge of a hand swipes to the right, and a window moves from the left to the right monitor."><br><b>Throw to Another Monitor</b> · <kbd>M</kbd><br>Swipe sideways with the edge of the hand.</td><td width="50%" valign="top"><img src="assets/readme/volume.webp" width="400" alt="A hand forms an L and turns, and the volume rises from 20 to 85."><br><b>Volume</b> · <kbd>V</kbd><br>Turn an "L" like a knob.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/clap.webp" width="400" alt="Two open hands clap, and a paused video starts to play."><br><b>Play / Pause</b> · <kbd>T</kbd><br>Clap your hands.</td><td width="50%" valign="top"><img src="assets/readme/screenshot.webp" width="400" alt="Two L-shaped hands form a frame until a ring is full. The screen flashes and shrinks into a saved picture."><br><b>Screenshot</b> · <kbd>T</kbd><br>Form a frame with two "L" hands for 2 s.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/undo.webp" width="400" alt="A peace sign turns left and a word disappears with Ctrl+Z, then it turns right and the word returns with Ctrl+Y."><br><b>Undo / Redo</b> · <kbd>U</kbd><br>Turn a peace sign to the left or right.</td><td width="50%" valign="top"><img src="assets/readme/mic.webp" width="400" alt="Four fingers cover the mouth until a ring is full, and the microphone in a video call is muted."><br><b>Microphone</b> · <kbd>X</kbd><br>Four fingers in front of the mouth for 2 s.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/ears.webp" width="400" alt="Both hands cover the ears until two rings are full, and the speakers are muted."><br><b>Speakers</b> · <kbd>E</kbd><br>Both hands at the ears for 2 s.</td><td width="50%" valign="top"><img src="assets/readme/lockpc.webp" width="400" alt="Both hands go open, fist, open, fist, and the lock screen appears."><br><b>Lock the PC</b> · <kbd>L</kbd><br>Open, fist, open, fist with both hands.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/estop.webp" width="400" alt="Ctrl, Alt and P are pressed, and a red banner says that all gestures are stopped."><br><b>Emergency Stop</b> · <kbd>P</kbd><br>Ctrl + Alt + P in any program.</td><td width="50%" valign="top"><img src="assets/readme/phone.webp" width="400" alt="A phone starts its camera after scanning a QR code, and NEXA shows the hand that the phone sees."><br><b>Phone as a Camera</b> · <code>--phone</code><br>Scan the QR code with the phone.</td></tr>
</table>

### Details

| Category | Gesture | Conditions | Windows Action | Visual Feedback |
| :--- | :--- | :--- | :--- | :--- |
| **Mouse Navigation** | **Pointing index finger** or pinch | Visible for 2 frames in a row. Can interrupt other one-hand gestures. With [pinch clicks](#windows-and-mouse) on, a pinch holds the pointer still, except during a drag. | Moves the cursor with a $2.5\text{px}$ deadzone and speed-dependent smoothing. It can also move ahead of fast hands ([prediction](#under-the-hood)). | — |
| **Dwell Click** | **Hold the pointer still** | Stay within $28\text{px}$ for $0.85\text{s}$. For another click, move the pointer away or point again. After a pinch click, the pointer must move away first. | Left click (`SendInput`). | Progress ring at the fingertip and a ripple after the click. |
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

## 3. More Gestures and Features

These functions came after the basic gestures. They use the same coordinator, the same hand poses and the same emergency stop. Most of them have a key in the NEXA window, and functions that could surprise you are off until you switch them on. The keys are listed in [section 7](#7-interactive-keyboard-controls).

### Windows and Mouse

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/pinchbuttons.webp" width="400" alt="A hand pinches and moves, and a file is dragged into a folder."><br><b>Pinch Clicks</b> · <kbd>K</kbd><br>Pinch to click, hold to drag.</td><td width="50%" valign="top"><img src="assets/readme/zoom.webp" width="400" alt="Two pinching hands move apart, and a map zooms in."><br><b>Zoom</b> · <kbd>Z</kbd><br>Pinch with both hands and pull apart.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/desktops.webp" width="400" alt="A hand with three extended fingers swipes left, and the next virtual desktop slides in."><br><b>Virtual Desktops</b> · <kbd>D</kbd><br>Swipe with three fingers.</td><td width="50%" valign="top"><img src="assets/readme/brightness.webp" width="400" alt="A left hand forms an L and turns, and a dark landscape on the screen gets bright."><br><b>Brightness</b> · <kbd>1</kbd><br>Turn an "L" of the left hand.</td></tr>
</table>

| Function | Gesture | Conditions | Windows Action |
| :--- | :--- | :--- | :--- |
| **Pinch Clicks** | **Point, then touch thumb and index finger** | Touching means less than $0.25$ palm sizes apart, releasing more than $0.4$. A second pinch within $0.45\text{s}$ at the same place is a double click. Holding for $0.35\text{s}$ starts a drag, which ends when the hand opens. The pointer stays still while pinching, so the click lands where you aimed. | Left click, double click, drag and drop (`SendInput`). Thumb on the bent middle finger, with the index finger extended, clicks once with the right button. A pressed button is released when the hand is missing for $0.2\text{s}$, at the emergency stop and when NEXA ends. |
| **Zoom** | **Pinch with both hands, then move them apart or together** | Both hands pinch for $0.15\text{s}$. Every $0.4$ palm sizes are one step, at most 2 per frame. The rest of a step is kept for the next frame. | `Ctrl` + mouse wheel. `Ctrl` is always released again, even after an error. |
| **Virtual Desktops** | **Swipe with three fingers** | Index, middle and ring finger extended, little finger folded. At least $0.8$ palm sizes sideways within $0.3\text{s}$, at most $0.45$ up or down. $0.8\text{s}$ cooldown. | Swiping to the left shows the desktop on the right (`Ctrl + Win + →`), as on a touchpad. |
| **Brightness** | **"L" with the left hand, turned like a knob** | The same dial as the volume: $75^\circ$ cover the whole range, changes below 2 percentage points are ignored. While this gesture is on, the volume only reacts to the right hand. | Built-in displays through WMI, external monitors through DDC/CI. A separate thread sends the newest value, so a slow monitor never blocks NEXA. |

### Presenting and Media

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/presentation.webp" width="400" alt="A pointing finger moves a red dot over a chart, then an open hand swipes left and the next slide appears."><br><b>Presentation Mode</b> · <kbd>I</kbd><br>Point for a light dot, swipe for the next slide.</td><td width="50%" valign="top"><img src="assets/readme/drawing.webp" width="400" alt="A pinching hand moves in a circle, and a red circle is drawn around the peak of a chart."><br><b>Drawing</b> · <kbd>Y</kbd><br>Pinch and draw on the screen.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/tracks.webp" width="400" alt="A thumb tilts to the right, and the next song starts."><br><b>Next Title</b> · <kbd>N</kbd><br>Fist with the thumb to the side.</td><td width="50%" valign="top"><img src="assets/readme/obs.webp" width="400" alt="One, two and three fingers choose the first, second and third scene of a stream."><br><b>OBS Scenes</b> · <kbd>8</kbd><br>Show one, two or three fingers.</td></tr>
</table>

| Function | Gesture | Conditions | Windows Action |
| :--- | :--- | :--- | :--- |
| **Presentation Mode** | **Open hand, swiped sideways** | Only while a presentation program is in front (`PresentationApps`, by default PowerPoint and LibreOffice Impress). The hand must be open for $0.15\text{s}$ before, then move at least 1 palm size within $0.3\text{s}$ and at most $0.4$ up or down. $0.7\text{s}$ cooldown. | Swiping to the left shows the next slide (`→`), to the right the previous one (`←`). A fist held for $0.6\text{s}$ blacks the slide out (`B`). The index finger moves a red light dot on the screen. While a hand is visible, the other gestures wait, so talking hands neither move the pointer nor scroll. |
| **Drawing** | **Pinch and move** | Off until you press `Y`. An open hand held still for $0.6\text{s}$ erases everything. At most 20,000 points. | Draws on a transparent window above all programs. Clicks of the real mouse still reach the program below, and screenshots include the drawing. |
| **Next / Previous Title** | **Fist with the thumb pointing sideways** | The thumb must point at least twice as far sideways as up or down, for $0.3\text{s}$. One title per tilt, then the thumb has to come back for $0.3\text{s}$. | Thumb to the right: next title, to the left: previous title (media keys). |
| **OBS Scenes** | **One, two or three fingers** | Off until it is set up in `appsettings.json` (`Obs`). The fingers are counted from the index finger, and the little finger must be folded. Hold them for $0.3\text{s}$. While the mode is on and a hand is visible, the other gestures wait. | Switches to the first, second or third scene in `Obs:Scenes` through the OBS WebSocket 5 protocol. The password comes from the Windows Credential Manager (`NEXA/OBS`). |

Seeking within a title and showing its name are not implemented. They need the media session API of Windows, which only works with a Windows-specific target framework. `NEXA.Infrastructure` and all projects that use it would have to switch to it.

### Personal and Accessible

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/custom.webp" width="400" alt="A rock sign is recorded for 20 frames, becomes a card, and opens a program."><br><b>Own Gestures</b> · <kbd>5</kbd> / <kbd>6</kbd><br>Record a hand shape and give it an action.</td><td width="50%" valign="top"><img src="assets/readme/profiles.webp" width="400" alt="The same three-finger swipe sends Alt+Left in the browser, Page Down in the slides and next track in the music player."><br><b>Profiles for Programs</b> · <code>appsettings</code><br>The same gesture, a different key in each program.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/head.webp" width="400" alt="A face turns, the pointer follows to a button, and closing the eyes clicks it."><br><b>Head Control</b> · <kbd>3</kbd><br>Turn the head, blink a little longer to click.</td><td width="50%" valign="top"><img src="assets/readme/calibration.webp" width="400" alt="A finger points at the four corners of a frame. A trembling line becomes a smooth line."><br><b>Calibration</b> · <kbd>2</kbd><br>Point at four corners and hold still.</td></tr>
</table>

| Function | How It Works | Details |
| :--- | :--- | :--- |
| **Own Gestures** | Press `6` and hold a new hand shape still for 20 frames. Hold it for $0.4\text{s}$ later to trigger its action. | NEXA rejects shapes that one of its own gestures uses or that are too close to an own gesture. A new gesture presses `F13`, which most programs ignore, until you give it an action in `%LOCALAPPDATA%\NEXA\gestures.json`: keys, a program, file or web address, or a media key ([example](#own-gestures-and-profiles)). `5` switches all own gestures on and off, and switching them on reads the file again. |
| **Profiles for Programs** | In `appsettings.json`, each program can switch gestures off or give them other keys. | The program is recognized by its process name, such as `POWERPNT` or `chrome`. The three-finger swipe, the title gesture and the zoom can send other keys ([example](#own-gestures-and-profiles)). A new profile only applies when no gesture is in progress. The HUD shows the active profile. |
| **Head Control** | Turn the head to move the pointer. Close both eyes for $0.4$ to $1.5\text{s}$ to click. | Off until you press `3`. It needs the face models. The position of the head in the first $0.5\text{s}$ is the center, and turning by $0.12$ face widths reaches the edge of the screen. The click happens when the eyes open again. Normal blinks are shorter and are ignored. If an eye cannot be measured, it counts as open, so it never clicks by mistake. |
| **Calibration** | Press `2`, point at the four corners shown and hold the hand still at each. | NEXA measures how far you can reach and how much the hand trembles. From this, it sets the unused edge of the camera image, the dwell radius ($28$ to $80\text{px}$), the dwell time ($0.85$ to $2\text{s}$) and the filter. The result is saved in `%LOCALAPPDATA%\NEXA\calibration.json` and applied at every start. The other gestures wait while it runs. |

### Easier to Use

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/desktopfeedback.webp" width="400" alt="A ring fills around the mouse pointer on the desktop, then a button is clicked."><br><b>Feedback on the Desktop</b> · <kbd>O</kbd><br>The dwell ring appears at the pointer.</td><td width="50%" valign="top"><img src="assets/readme/settings.webp" width="400" alt="A slider in the settings window moves, and the allowed trembling around the fingertip grows and shrinks at once."><br><b>Settings Window</b> · <code>NEXA.Settings</code><br>Change values while NEXA runs.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/practice.webp" width="400" alt="A hand turns an L toward a dashed outline. A ring fills, the hint says to move further, then well done."><br><b>Practice Mode</b> · <kbd>4</kbd><br>Hints from the rules of the real gestures.</td><td width="50%" valign="top"><img src="assets/readme/wake.webp" width="400" alt="An open hand is held still until a ring is full. NEXA wakes up and the icon next to the clock turns green."><br><b>Wake Gesture and Tray Icon</b> · <code>appsettings</code><br>Hold an open hand still to wake NEXA.</td></tr>
</table>

| Function | How It Works | Details |
| :--- | :--- | :--- |
| **Feedback on the Desktop** | The dwell ring, the drag ring, the desktop arrow, the title and the lock countdown appear directly at the pointer or in the middle of the screen. | Off until you press `O` or set `ShowFeedbackOnDesktop`. A transparent window above all programs shows it. It never takes the focus or a click. The light dot of the presentation mode and the drawing always appear there. |
| **Settings Window** | `NEXA.Settings` changes the dwell time, the trembling allowed while resting, the unused edge, the prediction and three switches. | It writes `appsettings.json` and keeps all other values. It checks the values with the same rules as NEXA. A running NEXA takes the click values, the edge and the switches over at once, but only between two gestures. The prediction and the wake gesture apply at the next start. |
| **Practice Mode** | Press `4`. Six exercises: click by resting, click with a pinch, switch the desktop, next title, zoom and volume. | The hints come from the rules of the real gestures: show your hand, change the shape, move further, stay level, hold still, show both hands. During the practice, NEXA only counts the actions and does not send them to Windows. The results are saved in `%LOCALAPPDATA%\NEXA\practice.json`. |
| **Wake Gesture and Tray Icon** | With `RequireWakeGesture`, NEXA starts asleep. An open hand held still for $1\text{s}$ wakes it, and after $30\text{s}$ without a hand it falls asleep again. | Off by default. The colored icon next to the clock always shows whether NEXA is active, asleep or stopped. A right click opens a menu to stop the gestures or to end NEXA, and a double click stops the gestures or switches them on again. |

### Connected and Protected

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/smarthome.webp" width="400" alt="A fist opens and the lamp turns on, then a turned L dims it to about 40 percent."><br><b>Smart Home Lamp</b> · <kbd>7</kbd><br>Open hand: on. Fist: off. Turned L: dim.</td><td width="50%" valign="top"><img src="assets/readme/remote.webp" width="400" alt="A finger taps the stop button on a phone, and NEXA shows that all gestures are stopped."><br><b>Phone as a Remote</b> · <code>--phone</code><br>Stop all gestures from the phone.</td></tr>
<tr><td width="50%" valign="top"><img src="assets/readme/plugins.webp" width="400" alt="A waving hand is recognized by a plugin, which appears in the list of gestures."><br><b>Plugins</b> · <kbd>9</kbd><br>New gestures from a DLL.</td><td width="50%" valign="top"><img src="assets/readme/awaylock.webp" width="400" alt="A face leaves the camera image, a countdown runs from 3 to 1, and the PC is locked."><br><b>Lock When Away</b> · <kbd>A</kbd><br>Nobody there: countdown, then lock.</td></tr>
</table>

| Function | How It Works | Details |
| :--- | :--- | :--- |
| **Smart Home Lamp** | Open hand for $0.5\text{s}$: on. Fist for $0.5\text{s}$: off. Turned "L": dims in steps of at least 5 %. | Off until it is set up in `appsettings.json` (`SmartHome`). NEXA sends JSON messages in the format of Home Assistant to an MQTT broker (topic `nexa/light/set`), with user name and password from the Windows Credential Manager (`NEXA/MQTT`). While the mode is on and a hand is visible, the other gestures wait. Without a connection, commands are dropped instead of being sent later. |
| **Phone as a Remote** | With `--phone`, the website on the phone shows the state of NEXA and has a stop button. | The state arrives as a live stream. The stop button works like the emergency stop. Continuing is only possible at the PC, so a lost phone cannot switch the gestures on again. Both need the access code of the QR code. |
| **Plugins** | Every DLL in the folder `plugins` next to `NEXA.exe` can add gestures. | A plugin implements `IGesturePlugin` from `NEXA.Plugins`. It gets the hands with their 21 points and their pose, and can press keys or show a message. Each DLL runs in its own load context and is read from memory, so it can be replaced. A plugin that fails in three frames in a row is switched off, and all other gestures go on. **A plugin has all rights of NEXA, so only use plugins you trust.** Example: [`samples/NEXA.Plugins.Sample`](samples/NEXA.Plugins.Sample/README.md). |
| **Lock When Away** | If no face, no hand and no keyboard or mouse input was seen for $60\text{s}$, a countdown of $10\text{s}$ starts, then the PC is locked. | Off until you press `A` or set `LockWhenAway`. Coming back or any input stops the countdown. A covered or dark camera, a pause of more than $1\text{s}$ between frames and the emergency stop start the count again, so a broken camera never locks the PC. |

### Under the Hood

<table>
<tr><td width="50%" valign="top"><img src="assets/readme/replay.webp" width="400" alt="A moving hand is recorded as points, then the recording is played back."><br><b>Record and Replay</b> · <code>--record / --replay</code><br>Save the movements and play them back.</td><td width="50%" valign="top"><img src="assets/readme/prediction.webp" width="400" alt="Two dots follow a moving hand. The one with prediction stays much closer to it."><br><b>Pointer Prediction</b> · <code>appsettings</code><br>The pointer lags less behind fast hands.</td></tr>
</table>

| Function | How It Works | Details |
| :--- | :--- | :--- |
| **Record and Replay** | `--record moves.jsonl` saves what the recognition found in every frame. `--replay moves.jsonl` plays it back instead of the camera. | The file contains the hands after tracking and smoothing, and the face, but no images. A replay needs neither a camera nor the models, and the gestures react exactly as before. **A replay performs the same Windows actions as the original.** |
| **Pointer Prediction** | `Filtering:PredictionMilliseconds` moves the pointer ahead along its current speed. | Off by default (0), at most $100\text{ms}$. The pointer runs at most $25\text{px}$ ahead, and the prediction gets smaller as soon as the hand slows down, so the pointer does not overshoot when it stops. |

### Not Yet Implemented

Two ideas from the list of possible features are still open, because they need software or data that is not part of this repository:

- **A learned model instead of fixed rules:** A small neural network could recognize the hand poses and be compared with the current rules. Training it needs the HaGRIDv2 dataset (several gigabytes), whose license must be checked first, and a training environment in Python.
- **NEXA in the browser:** A demo page could run the gesture logic in WebAssembly. This needs the `wasm-tools` workload of .NET and a place to publish the page.

---

## 4. Architecture & Design Patterns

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
    P["Plugins (one load context per DLL)"] --> H
    T["Settings window (NEXA.Settings)"] -->|"appsettings.json, taken over between gestures"| B
    I --> J["Ports (IInputSink, IAudioSink, IScreenshotSink, IBrightnessSink, ISmartHomeSink, ...)"]
    J --> K["Adapters (Win32 API, Core Audio COM, GDI, WMI, DDC/CI, MQTT, OBS WebSocket)"]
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
│   ├── NEXA.Plugins/            # The small contract for gesture plugins, without other NEXA projects
│   ├── NEXA.Settings/           # WPF settings window, uses the validation of NEXA.Application
│   └── NEXA/                    # Host: Program, Startup, DependencyInjection, Engine, models
├── tests/
│   ├── NEXA.Domain.Tests/       # Logic tests that also run on Linux
│   ├── NEXA.Tests/              # Tests of all other layers, plus EndToEnd/ and Fakes/
│   ├── NEXA.BrowserTests/       # Tests of the phone website in Chrome
│   └── NEXA.TestSupport/        # Fakes and hand poses that several projects use
├── samples/
│   └── NEXA.Plugins.Sample/     # Example plugin: a waving hand shows a greeting
├── benchmarks/
│   └── NEXA.Benchmarks/         # BenchmarkDotNet suite
└── assets/readme/               # The animations of this README
```

`NEXA.Presentation` and `NEXA.Infrastructure` do not reference each other. Both depend on `NEXA.Application` and `NEXA.Domain`, and `NEXA.Application` depends only on `NEXA.Domain`. `NEXA.Presentation` also uses the plugin contract `NEXA.Plugins`, which depends on nothing, so a plugin only needs this small project. The host `NEXA` connects all layers. Namespaces match the folder structure, and the feature folders use the same names in `NEXA.Domain/Gestures` and `NEXA.Presentation/Gestures`.

### Architectural Principles
1. **Hexagonal Domain (`NEXA.Domain`):** Contains filters, regression, hand tracking, gesture state machines and the ports for Windows actions. It only uses .NET, for example `Vector2` and `Rectangle`. Windows handles are hidden behind `WindowId`. `NEXA.Application` only uses OpenCV's image type, without processing the images. Architecture tests check these rules, the dependencies between the layers, and which projects can use internal members.
2. **Vertical Slices:** Most features (e.g. `Volume`, `Scroll`, `WindowGrab`, `HearNoEvil`) have a detector and a state class in `NEXA.Domain/Gestures/<Feature>`, and a controller and a renderer in `NEXA.Presentation/Gestures/<Feature>`.
3. **Central Gesture Coordination (`GestureCoordinator`):** Controllers only contain their own logic. The coordinator decides which gesture may run, based on a fixed order and four priorities: one hand, pointer, two hands and exclusive. It calls `Suspend()` on blocked gestures, which discards everything in progress. Cooldowns keep running. It also checks the emergency stop before every gesture. New gestures implement `ISwitchableGesture`, so they get their key, their line in the HUD and their place in the order without changes to the main loop.
4. **Controllable Time:** Gestures measure time with `TimeProvider`. Tests can therefore simulate several seconds in a fraction of a second, without waiting.
5. **Explicit Dependencies:** The Windows adapters are passed to the controllers through their constructors, so tests cannot use the real mouse, sound or screen by accident.
6. **One Testable Main Loop:** The window and its keys always use the same thread. Reading the camera has its own thread, and the recognition uses additional ones. The loop only knows interfaces, so tests run the real loop with simulated hands.

---

## 5. Technology Stack & Technical Justifications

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
| **Brightness** | **WMI and DDC/CI (`dxva2.dll`)** | Built-in displays only understand WMI, external monitors only DDC/CI. Both work without additional packages. |
| **Smart Home** | **Own MQTT 3.1.1 client over `TcpClient`** | The lamp needs only two kinds of messages, so a client of about 250 lines replaces a package. Tests run it against a small test broker on `127.0.0.1`. |
| **OBS** | **`ClientWebSocket` with the OBS WebSocket 5 protocol** | Includes the challenge-response login of OBS. Tests use a local WebSocket server. Passwords for OBS and MQTT stay in the Windows Credential Manager instead of a file. |
| **Plugins** | **`AssemblyLoadContext`** | Each plugin DLL gets its own context and can bring its own versions of libraries. Only the contract `NEXA.Plugins` is shared. |
| **Settings Window** | **WPF** | A separate small program. It uses the same validation as NEXA, so it cannot save values that NEXA would reject. |
| **Dependency Injection** | **Microsoft.Extensions.DependencyInjection** | Connects the ports to the adapters. The registrations are validated at startup. |
| **Unit Testing** | **xUnit v3, FakeTimeProvider and fake adapters** | More than 1,600 tests, including those in Chrome. None of them needs a camera or sound devices. Complete gesture sequences run with realistic hand landmarks and a simulated clock. |
| **Browser Testing** | **PuppeteerSharp and Chrome** | Checks the phone website in a browser without a window and with a simulated camera. PuppeteerSharp uses the installed Chrome, so the tests do not need to download a browser. Without Chrome, these tests are skipped. On GitHub, they would fail. |
| **Benchmarking** | **BenchmarkDotNet** | Measures the recognition, filters, coordinate mapping and regression. |
| **Code Analysis** | **.NET analyzers and `.editorconfig`** | The recommended rules of .NET 11 and the style rules apply to all projects. Four rules do not apply to tests or benchmarks, and one name is an exception. The reasons are in the code. |
| **Continuous Integration** | **GitHub Actions** | Builds without warnings, including those from the code analysis, and checks the formatting. All tests run on Windows, and the logic tests also run on Linux. A time limit stops tests that hang. |

---

## 6. Setup & Installation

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

   # Save the recognized movements, or play them back instead of the camera
   dotnet run --project src/NEXA -- --record moves.jsonl
   dotnet run --project src/NEXA -- --replay moves.jsonl
   ```

   The video source is selected at startup. You can only choose one of `--cam`, `--url`, `--phone` and `--replay`. If no frames arrive for 3 seconds, a webcam or a stream is opened again. NEXA ends cleanly when you press `Q` or `ESC` in its window, close the window or the console, or press `Ctrl + C` in the console.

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

NEXA reads the copy next to `NEXA.exe`, for example `src/NEXA/bin/Debug/net11.0/appsettings.json`. While NEXA runs, it takes over changes of the dwell time, the dwell radius, the unused edge and the switches for the desktop feedback and the away lock, but only between two gestures. All other values apply at the next start, and a file with mistakes is not taken over.

The settings window changes the most important values and checks them before saving:

```bash
dotnet run --project src/NEXA.Settings -- src/NEXA/bin/Debug/net11.0/appsettings.json
```

The settings of the newer functions, with their defaults:

| Setting | Default | Meaning |
| :--- | :--- | :--- |
| `Gestures:RequireWakeGesture` | `false` | Start asleep and wake NEXA with an open hand held still. |
| `Gestures:WakeHoldSeconds` / `SleepAfterSeconds` | `1.0` / `30` | How long to hold the hand still, and after how many seconds without a hand NEXA falls asleep again. |
| `Gestures:LockWhenAway` | `false` | Lock the PC when nobody is there. |
| `Gestures:AwaySeconds` / `LockCountdownSeconds` | `60` / `10` | How long nobody must be there (10 to 3,600 s), and how long the countdown runs (3 to 60 s). |
| `Gestures:ShowFeedbackOnDesktop` | `false` | Show the rings, arrows and texts directly on the desktop. |
| `Gestures:PresentationApps` | `"POWERPNT, soffice.bin"` | The programs in which the presentation mode works, separated by commas. |
| `Filtering:PredictionMilliseconds` | `0` | How far the pointer moves ahead of the hand (0 to 100 ms, 0 is off). |
| `Profiles` | `[]` | The gestures and keys for single programs ([example](#own-gestures-and-profiles)). |
| `SmartHome` | off | The MQTT broker of the lamp: `Enabled`, `Host`, `Port` (1883), `Topic` (`nexa/light/set`) and `CredentialName` (`NEXA/MQTT`). |
| `Obs` | off | The WebSocket server of OBS: `Enabled`, `Host`, `Port` (4455), `Scenes` (three names, separated by commas) and `CredentialName` (`NEXA/OBS`). |

### Own Gestures and Profiles
A profile switches gestures off in one program or gives them other keys. The keys can replace `DesktopSwitch.Left`, `DesktopSwitch.Right`, `TrackSkip.Previous`, `TrackSkip.Next`, `PinchZoom.In` and `PinchZoom.Out`. `DesktopSwitch.Right` is the swipe to the left, which normally shows the desktop on the right. The names in `Off` are the names of the gestures, such as `Scroll`, `Volume` or `DesktopSwitch`. If a name is wrong, NEXA does not start and lists all valid names:

```json
"Profiles": [
  {
    "App": "POWERPNT",
    "Off": [ "Scroll" ],
    "Keys": { "DesktopSwitch.Right": "PageDown", "DesktopSwitch.Left": "PageUp" }
  },
  {
    "App": "chrome",
    "Keys": { "DesktopSwitch.Right": "Alt+Left", "DesktopSwitch.Left": "Alt+Right" }
  },
  {
    "App": "Spotify",
    "Keys": { "DesktopSwitch.Right": "MediaNext", "DesktopSwitch.Left": "MediaPrevious" }
  }
]
```

Own gestures are saved in `%LOCALAPPDATA%\NEXA\gestures.json`. After recording one with `6`, change its `action` to one of three forms. NEXA reads the file at the start and whenever the own gestures are switched on again with `5`, so press `5` twice after a change:

```json
"action": { "keys": "Ctrl+Shift+S" }
"action": { "path": "https://github.com/meelinaa/NEXA" }
"action": { "media": "Next" }
```

### Passwords for the Smart Home and OBS
NEXA reads the passwords from the Windows Credential Manager, never from `appsettings.json`. Save them once in a command prompt. `cmdkey` then asks for the password:

```bash
cmdkey /generic:NEXA/MQTT /user:your-mqtt-user /pass
cmdkey /generic:NEXA/OBS /user:obs /pass
```

Both connections are not encrypted, so only use them in a network you trust.

---

## 7. Interactive Keyboard Controls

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

The newer functions from [section 3](#3-more-gestures-and-features) have these keys:

| Key | Action / Feature Toggle |
| :---: | :--- |
| `K` | Toggle Pinch Clicks (Click, Double Click, Drag, Right Click) |
| `Z` | Toggle Zoom (Pinch with Both Hands) |
| `D` | Toggle Virtual Desktop Switching (Three-Finger Swipe) |
| `1` | Toggle Brightness (L with the Left Hand) |
| `I` | Toggle Presentation Mode (Swipe Slides, Light Dot, Fist Blackout) |
| `Y` | Toggle Drawing Mode (Pinch Draws, Open Hand Erases), off at the start |
| `N` | Toggle Next/Previous Title (Thumb to the Side) |
| `8` | Toggle OBS Mode (One, Two or Three Fingers Choose a Scene) |
| `5` | Toggle Own Gestures and read `gestures.json` again |
| `6` | Record a New Own Gesture (Hold the Shape Still) |
| `3` | Toggle Head Control (Turn the Head, Close the Eyes a Little Longer to Click), off at the start |
| `2` | Start or Cancel the Calibration (Point at the Four Corners) |
| `O` | Show or Hide the Feedback Directly on the Desktop |
| `4` | Start or End the Practice with Hints for Each Gesture |
| `7` | Toggle Smart Home Mode (Open Hand On, Fist Off, Turned L Dims) |
| `9` | Toggle the Gestures from Plugins |
| `A` | Toggle Lock When Away (No Face, Hand or Input) |

The HUD shows each of these functions with its key and its state. A function that is off shows the key that switches it on.

---

## 8. Technical Highlights

- **The Compiler Finds Missing Cases (C# 15):** The video source is a [union type](src/NEXA/Startup/VideoSource.cs), so there can only be one: a webcam, a network stream or a phone. Before, several could be set, and NEXA silently used one of them. The actions with both hands are a [closed class hierarchy](src/NEXA.Domain/Gestures/TwoHand/TwoHandAction.cs), and only actions for windows have a window. Before, maximizing without a window was possible, but did nothing. If a `switch` expression misses a case, the compiler names it, and the CI fails.
- **One Union for Every Desktop Shape, One for Every Action:** The feedback on the desktop is a list of rings, dots, texts, arrows and lines, which is a [union type](src/NEXA.Presentation/Overlays/DesktopShapes.cs). The action of an own gesture is a [union](src/NEXA.Application/CustomGestures/CustomGesture.cs) of keys, a program or a media key. System.Text.Json recognizes the case from the shape of the JSON object, so the file stays easy to edit: `{ "keys": "Ctrl+S" }` or `{ "path": "notepad.exe" }`. The hints of the practice mode are a closed class hierarchy, so the compiler checks that every hint has a text.
- **Buttons Are Always Released:** A held mouse button or a held `Ctrl` key would block the PC. NEXA releases them after an error, at the emergency stop, when the hand is lost for $0.2\text{s}$, when the waiting screen appears and when NEXA ends.
- **Settings Never Change During a Gesture:** A file watcher notices changes of `appsettings.json`. The main loop takes them over only while no gesture holds the coordinator, and checks them with the same rules as at the start. The settings window uses these rules too.
- **Plugins Cannot Stop the Other Gestures:** Each plugin runs in its own `AssemblyLoadContext`, and only the contract is shared. Errors are counted for each plugin, as the coordinator does for the gestures of NEXA. A test loads the sample plugin from a folder that also contains a broken DLL and a second copy of the contract.
- **Tests That Were Tested:** For the new functions, about 700 typical bugs were built into the code, one at a time, with a script that is not part of this repository. Examples are a wrong limit, a missing release of a mouse button or a wrong direction. The tests had to fail for each of them. Where they did not, a test was added, or the code turned out to be unnecessary and was removed. In the end, only changes that do not change the behavior remained undetected, for example a cache that only saves time. This also found several tests that sometimes failed without a bug. They were fixed.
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

## 9. Performance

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

## 10. Known Limitations & Roadmap

- **Windows Only:** Window control and audio use the Win32 and Core Audio APIs. Linux or macOS would need separate adapters. Only the logic tests in `NEXA.Domain.Tests` also run on Linux.
- **Phone Camera:** The website and the receiver were tested together in desktop Chrome with a simulated camera, but not yet with a real phone or Safari. If you confirm the certificate warning without comparing the fingerprint, an attacker in the same network could intercept the connection and send their own images. NEXA recognizes the phone by its IP address, so it has to be restarted if this address changes. A device that keeps opening new connections can keep the phone from connecting. After a crash, signing out or shutting down, the private key of the certificate can stay in the Windows user profile. The certificate expires after 7 days.
- **Multiple Monitors:** By default, the pointer and held windows only use the primary monitor. With `UseAllMonitors` in `appsettings.json`, they use all of them. The same hand movement then covers a larger area, so the pointer becomes less precise. This setting was only tested with simulated monitors.
- **Display Scaling:** Screenshots always use the full resolution. Mouse and window positions use the scaled coordinates that Windows provides.
- **Occlusion:** If one hand covers the other, the models can briefly lose a hand or confuse both hands. In one of the 26 test videos, a fist that moved behind an open hand was therefore counted as a clap. Real claps have not been tested yet, so it is not clear how reliably they are recognized. Two hands that touch when they appear only count as two once they have moved apart.
- **Wrong Hands:** The models sometimes take feet, faces or heads for a hand. NEXA can then follow them for a few frames.
- **Newer Functions:** The functions in [section 3](#3-more-gestures-and-features) were tested with simulated hands and faces, fake Windows adapters, a test MQTT broker and a test WebSocket server, but not yet with a real camera, a real lamp or OBS. The brightness of the test PC was only read, never changed.
- **Unencrypted Connections:** The connections to the MQTT broker and to OBS are not encrypted. Only use them in a network you trust.
- **Plugins:** A plugin runs inside NEXA with all its rights and can do anything that NEXA can do. NEXA logs a warning for every plugin it loads.
- **Lists in the Settings:** `PresentationApps` and `Obs:Scenes` are texts separated by commas. With real lists, the .NET configuration would add the entries of the file to the defaults instead of replacing them.
- **Head Control:** It needs the face models and a face that looks at the camera. Closing the eyes for 0.4 to 1.5 s for another reason, for example to think for a moment, also clicks.

---

## 11. Development Approach

NEXA was conceptualized and developed with AI-assisted pair-programming workflows, where architectural decision-making, system modeling, signal processing design, and quality assurance were directed through iterative engineering refinement.

---

## 12. License

This project is licensed under the [MIT License](LICENSE).
