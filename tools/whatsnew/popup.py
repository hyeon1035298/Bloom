"""A window picture with a menu card laid over it as the open popup shows, with a soft shadow under the card.

    python popup.py <window.png> <card.png> <out.png> <x> <bottom>

x is the card's left edge and bottom its lower edge, in pixels of the window picture (above the button that opens it).
The card picture keeps its own transparent corners.
"""
import sys

from PIL import Image, ImageFilter

SHADOW_ALPHA, SHADOW_DROP, SHADOW_BLUR = 150, 8, 14


def main():
    window_path, card_path, out_path = sys.argv[1:4]
    x, bottom = int(sys.argv[4]), int(sys.argv[5])
    window = Image.open(window_path).convert("RGBA")
    card = Image.open(card_path).convert("RGBA")
    y = bottom - card.height

    shade = Image.new("RGBA", card.size, (0, 0, 0, 0))
    shade.putalpha(card.getchannel("A").point(lambda a: a * SHADOW_ALPHA // 255))
    shadow = Image.new("RGBA", window.size, (0, 0, 0, 0))
    shadow.alpha_composite(shade, (x, y + SHADOW_DROP))
    shadow = shadow.filter(ImageFilter.GaussianBlur(SHADOW_BLUR))

    out = Image.alpha_composite(window, shadow)
    out.alpha_composite(card, (x, y))
    out.convert("RGB").save(out_path)


if __name__ == "__main__":
    main()
