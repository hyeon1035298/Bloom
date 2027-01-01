"""Packs capture.mjs's frames into a looping animated WebP: frames the same as the one before are merged into its
duration, so a held moment costs one frame.

    python pack.py <frames dir> <out.webp> [--quality 82] [--width 1184]

--width: wider frames are made this wide.
"""
import json
import sys
from pathlib import Path

from PIL import Image

from webp_anim import make


def frames(src, width):
    for path in sorted(src.glob("f*.png")):
        im = Image.open(path).convert("RGB")
        if width and im.width > width:
            im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
        yield im


def main():
    src, out = Path(sys.argv[1]), Path(sys.argv[2])
    given = lambda name, usual: int(sys.argv[sys.argv.index(name) + 1]) if name in sys.argv else usual
    quality, width = given("--quality", 82), given("--width", None)
    out.parent.mkdir(parents=True, exist_ok=True)
    print(f"{out.name}: " + make(out, frames(src, width), json.loads((src / "meta.json").read_text())["fps"], quality))


if __name__ == "__main__":
    main()
