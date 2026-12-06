"""The pieces of 1.9.0's picture (scenes.html's dew scene), cut from the styles QA set into assets/dew.

    python dew_pieces.py <capture folder> [<assets folder>]

  <lang>-default.png, <lang>-dew.png   the launcher in each style (dark) as the 메모 / Notes search shows it: its search
                                       line with the typed query, the 결과 header and the first three results, and the
                                       foot; the rows between are left out

Reads <lang>-{default,dew}-dark-2-search.png for ko and en. The cuts below assume those captures at scale 1, 760x476:
take them, one run per language, into one folder:
    Bloom.exe --data <empty folder> --no-hook --no-tray --demo --lang <lang> --capture <folder> --qa-set styles
"""
import sys
from pathlib import Path

from PIL import Image

SIZE = (760, 476)  # the launcher at scale 1
TOP = {"default": 61 + 164, "dew": 52 + 164}  # the search line (61 with its rule, 52 for the capsule and the gap), then 결과 and three rows
FOOT = 433  # the foot's top, to the bottom


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    cap = Path(sys.argv[1])
    out = Path(sys.argv[2]) if len(sys.argv) > 2 else Path(__file__).with_name("assets") / "dew"
    # every capture checked before any piece is written: a bad one leaves the old pieces as they were
    shots = {}
    for lang in ("ko", "en"):
        for style in ("default", "dew"):
            path = cap / f"{lang}-{style}-dark-2-search.png"
            if not path.is_file():
                sys.exit(f"missing {path}: take the styles QA set for {lang} into {cap} first")
            found = Image.open(path).convert("RGBA")
            if found.size != SIZE:
                sys.exit(f"{path.name} is {found.size[0]}x{found.size[1]}, the cuts need {SIZE[0]}x{SIZE[1]} (scale 1)")
            shots[lang, style] = found
    out.mkdir(parents=True, exist_ok=True)
    for (lang, style), found in shots.items():
        top = found.crop((0, 0, found.width, TOP[style]))
        foot = found.crop((0, FOOT, found.width, found.height))
        piece = Image.new("RGBA", (found.width, top.height + foot.height), (0, 0, 0, 0))
        piece.paste(top, (0, 0))
        piece.paste(foot, (0, top.height))
        piece.save(out / f"{lang}-{style}.png", optimize=True)
        print(f"{lang}-{style}.png {piece.size[0]}x{piece.size[1]}")


if __name__ == "__main__":
    main()
