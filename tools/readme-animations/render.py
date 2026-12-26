# -*- coding: utf-8 -*-
"""Draws the README animations in Chrome without a window and saves them as animated WebP files.

Usage, from the root of the repository:
    python tools/readme-animations/render.py assets/readme            # all scenes
    python tools/readme-animations/render.py assets/readme mouse zoom # only these scenes
    python tools/readme-animations/render.py assets/readme hero       # the animation at the top of the README

Needs Python 3.10 or newer, Pillow and Google Chrome. Set CHROME to the path of chrome.exe if it is somewhere else.
Chrome uses its own profile in the folder chrome-profile next to this script, never your normal one.
"""
import base64
import io
import os
import re
import subprocess
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
CHROME = os.environ.get('CHROME', r'C:\Program Files\Google\Chrome\Application\chrome.exe')
PROFILE = HERE / 'chrome-profile'
WIDTH, FRAMES, MILLISECONDS = 480, 56, 100

COLORS = {'lime': 'b8f03c', 'amber': 'ffd21f', 'sky': '6fd3ff', 'orange': 'ff9f45', 'mint': '4fe0b5', 'lilac': 'cbb0ff'}

# The color of the camera corners shows the group of the function in the README
SCENES = {
    'mouse': 'lime', 'dwell': 'lime', 'grab': 'lime', 'dock': 'lime', 'resize': 'lime', 'scroll': 'lime', 'maximize': 'lime',
    'minimize': 'lime', 'throw': 'lime',
    'volume': 'amber', 'clap': 'amber', 'screenshot': 'amber', 'undo': 'amber', 'mic': 'amber', 'ears': 'amber',
    'lockpc': 'mint', 'estop': 'mint',
    'pinchbuttons': 'lime', 'zoom': 'lime', 'desktops': 'lime', 'brightness': 'lime',
    'presentation': 'amber', 'drawing': 'amber', 'tracks': 'amber', 'obs': 'amber',
    'custom': 'sky', 'profiles': 'sky', 'head': 'sky', 'calibration': 'sky',
    'desktopfeedback': 'orange', 'settings': 'orange', 'practice': 'orange', 'wake': 'orange',
    'smarthome': 'mint', 'plugins': 'mint', 'awaylock': 'mint',
    'replay': 'lilac', 'prediction': 'lilac',
}

# The animation at the top of the README: four scenes after each other, a little wider and faster
HERO = ('grab', 'pinchbuttons', 'desktops', 'volume')


def frames(scene, width=WIDTH, count=FRAMES):
    """Lets Chrome draw every frame of a scene and returns the frames as images."""
    url = (HERE / 'render.html').as_uri() + f'?scene={scene}&w={width}&n={count}&color={COLORS[SCENES[scene]]}'
    result = subprocess.run([CHROME, '--headless=new', '--disable-gpu', '--hide-scrollbars', f'--user-data-dir={PROFILE}',
                             '--allow-file-access-from-files', '--dump-dom', url], capture_output=True, timeout=300, check=True)
    text = re.search(r'<pre id="out">(.*?)</pre>', result.stdout.decode('utf-8'), re.S).group(1)
    if text.startswith('ERROR'):
        raise RuntimeError(f'{scene}: {text}')
    return [Image.open(io.BytesIO(base64.b64decode(line.split(',', 1)[1]))).convert('RGB') for line in text.split('\n')]


def save(images, path):
    """Saves the frames as an animated WebP that repeats forever."""
    images[0].save(path, save_all=True, append_images=images[1:], duration=MILLISECONDS, loop=0, method=6, lossless=False,
                   quality=85, allow_mixed=True, minimize_size=True)
    print(f'{path.name}: {len(images)} frames, {path.stat().st_size // 1024} KB')


def main(args):
    if not args:
        print(__doc__)
        return 1

    output = Path(args[0])
    output.mkdir(parents=True, exist_ok=True)
    if args[1:] == ['hero']:
        save([image for scene in HERO for image in frames(scene, width=640, count=48)], output / 'hero.webp')
        return 0

    for scene in args[1:] or SCENES:
        if scene not in SCENES:
            print(f'Unknown scene: {scene}. Known scenes: {", ".join(SCENES)}')
            return 1
        save(frames(scene), output / f'{scene}.webp')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
