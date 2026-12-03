# README Animations

The animations in the [README](../../README.md) are drawn, not recorded. This folder contains everything to draw them again, for example after a gesture has changed.

- **`scenes.js`:** Functions that draw hands, a face, windows and rings, and one scene for each animation. A scene draws the camera image on the left and the screen on the right for a time `t` from 0 to 1.
- **`render.html`:** Draws one scene frame by frame on a canvas.
- **`render.py`:** Opens `render.html` in Chrome without a window and saves the frames as an animated WebP file: 56 frames, 480 pixels wide, 10 frames per second.

## Usage

You need Python 3.10 or newer with [Pillow](https://pypi.org/project/pillow/) and Google Chrome. Run the commands from the root of the repository:

```bash
python tools/readme-animations/render.py assets/readme            # all scenes
python tools/readme-animations/render.py assets/readme mouse zoom # only these two
python tools/readme-animations/render.py assets/readme hero       # the animation at the top
```

If Chrome is not in its default place, set the environment variable `CHROME` to the path of `chrome.exe`. The script gives Chrome its own profile in the folder `chrome-profile`, so it never uses your normal profile.

## Adding a Scene

1. Add a scene to `SCENES` in `scenes.js`. `c(g, t)` draws the camera image (120 × 120 units), `s(g, t)` the screen (160 × 100 units).
2. Add its name and the color of its group to `SCENES` in `render.py`.
3. Render it and add it to the README with a short caption and an `alt` text that describes the movement.

Keep a scene close to what NEXA really does: the same hand, the same direction and the same order of steps as in the code.
