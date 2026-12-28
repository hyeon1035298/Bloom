"""A looping animated WebP that fades from one screen picture to the next, each held a while, and back to the first.

    python slides.py <out.webp> <a.png> <b.png> [<c.png> ...] [--size WxH] [--quality 82]

--size fits every picture into W x H (made smaller when it is larger, never larger) on its own top-left pixel's
colour; without it the pictures must all be the size of the first.
"""
import sys
from pathlib import Path

from PIL import Image

HOLD, FADE, STEPS = 2200, 420, 7  # four pictures loop in about 10.5 s (WhatsNewPictureTests wants 5 to 15 s)


def fit(im, size):
    if im.size == size:
        return im
    s = min(size[0] / im.width, size[1] / im.height, 1.0)
    if s < 1.0:
        im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    canvas = Image.new("RGB", size, im.getpixel((0, 0)))
    canvas.paste(im, ((size[0] - im.width) // 2, (size[1] - im.height) // 2))
    return canvas


def main():
    args = sys.argv[1:]
    quality, size = 82, None
    if "--quality" in args:
        i = args.index("--quality")
        quality = int(args[i + 1])
        del args[i:i + 2]
    if "--size" in args:
        i = args.index("--size")
        size = tuple(int(v) for v in args[i + 1].lower().split("x"))
        del args[i:i + 2]
    out, pictures = Path(args[0]), [Image.open(p).convert("RGB") for p in args[1:]]
    if len(pictures) < 2:
        sys.exit("give two pictures or more")
    size = size or pictures[0].size
    if size == pictures[0].size and any(p.size != size for p in pictures) and "--size" not in sys.argv:
        sys.exit("sizes differ: " + ", ".join(f"{p.width}x{p.height}" for p in pictures) + " (give --size)")
    pictures = [fit(p, size) for p in pictures]
    step = FADE // STEPS
    frames, ms = [], []
    for a, b in zip(pictures, pictures[1:] + pictures[:1]):
        frames.append(a)
        ms.append(HOLD)
        for i in range(1, STEPS):
            frames.append(Image.blend(a, b, i / STEPS))
            ms.append(step)
    out.parent.mkdir(parents=True, exist_ok=True)
    # every frame whole (kmax=1): stored as differences, a held picture keeps faint traces of the one before it
    frames[0].save(out, save_all=True, append_images=frames[1:], duration=ms, loop=0, quality=quality, method=6, kmin=0, kmax=1)
    print(f"{out.name}: {len(frames)} frames, {sum(ms)} ms, {out.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
