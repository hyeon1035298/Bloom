"""A looping animated WebP that fades between two screen pictures of the same size (before and after), each held a while.

    python fade.py <before.png> <after.png> <out.webp> [--border RRGGBB] [--quality 82]

--border draws a 1 px line round the before picture as well (when the after one has it, e.g. 실시간 번역's red line,
the line stays put while the rest fades).
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw

HOLD_BEFORE, HOLD_AFTER, FADE, STEPS = 1600, 3200, 420, 7  # a loop of 5 to 15 s (WhatsNewPictureTests)


def main():
    before, after, out = (Path(a) for a in sys.argv[1:4])
    quality = int(sys.argv[sys.argv.index("--quality") + 1]) if "--quality" in sys.argv else 82
    a = Image.open(after).convert("RGB")
    b = Image.open(before).convert("RGB")
    if "--border" in sys.argv:
        rgb = "#" + sys.argv[sys.argv.index("--border") + 1]
        framed = Image.new("RGB", a.size, rgb)
        framed.paste(b, ((a.width - b.width) // 2, (a.height - b.height) // 2))
        ImageDraw.Draw(framed).rectangle([0, 0, a.width - 1, a.height - 1], outline=rgb)
        b = framed
    if b.size != a.size:
        sys.exit(f"sizes differ: {b.size} and {a.size}")
    step = FADE // STEPS
    frames, ms = [b], [HOLD_BEFORE]
    for i in range(1, STEPS):
        frames.append(Image.blend(b, a, i / STEPS))
        ms.append(step)
    frames.append(a)
    ms.append(HOLD_AFTER)
    for i in range(STEPS - 1, 0, -1):
        frames.append(Image.blend(b, a, i / STEPS))
        ms.append(step)
    out.parent.mkdir(parents=True, exist_ok=True)
    frames[0].save(out, save_all=True, append_images=frames[1:], duration=ms, loop=0, quality=quality, method=6)
    print(f"{out.name}: {len(frames)} frames, {sum(ms)} ms, {out.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
