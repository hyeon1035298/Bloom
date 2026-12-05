"""The pieces of 1.8.6's picture (scenes.html's browser scene), cut from captures into assets/browser.

    python browser_pieces.py <bookmark capture folder> <result page> <1.8.5 result page> [<assets folder>]

  bookmarks-before.png, bookmarks-after.png   the first three 북마크 rows without and with their site icons
  lens-after.png                              Google Lens' picture box on the result page
  lens-before.png                             the same page as 1.8.5 opened it: the results never came

Take the captures first:
  the bookmark rows: a --data folder whose settings list a 북마크 폴더 holding a made-up Chromium profile, then
      Bloom.exe --data <folder> --no-hook --no-tray --demo --capture <folder> --qa-set bookmarkicons --qa-scale 2
  the result page: Bloom.exe --data <empty folder> --no-hook --no-tray --capture <folder> --qa-set lens-google, then a
      screenshot of the tab it opened (1264 wide, any scale) over the browser's debugging port
  the 1.8.5 page: a screenshot of the address a 1.8.5 upload opened, the same size
"""
import sys
from pathlib import Path

from PIL import Image

ROWS = (24, 512, 560, 764)  # in the 2x frame: three rows of 84, as wide as the scene's box is to their height
BOX = (221, 78, 957, 526)  # Google Lens' picture box on a page 1264 wide
EMPTY = (90, 200, 846, 556)  # the lines standing in for results, under the page's tabs
CORNER = 28  # px of lens-after.png: the box's round corners, where the white page shows


def main():
    cap, page, old = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
    out = Path(sys.argv[4]) if len(sys.argv) > 4 else Path(__file__).with_name("assets") / "browser"
    out.mkdir(parents=True, exist_ok=True)
    for name in ("before", "after"):
        Image.open(cap / f"bookmarkicons-{name}.png").convert("RGB").crop(ROWS).save(out / f"bookmarks-{name}.png", optimize=True)
    shot = Image.open(page).convert("RGB")
    k = shot.width / 1264
    box = shot.crop(tuple(round(v * k) for v in BOX)).resize((736, 448), Image.LANCZOS)
    dark, px = box.getpixel((box.width // 2, 4)), box.load()  # the box's own colour over the page's white in its corners
    for xs in (range(CORNER), range(box.width - CORNER, box.width)):
        for ys in (range(CORNER), range(box.height - CORNER, box.height)):
            for x in xs:
                for y in ys:
                    if sum(px[x, y]) > 240:
                        px[x, y] = dark
    box.save(out / "lens-after.png", optimize=True)
    Image.open(old).convert("RGB").crop(EMPTY).save(out / "lens-before.png", optimize=True)
    print("4 pieces ->", out)


if __name__ == "__main__":
    main()
