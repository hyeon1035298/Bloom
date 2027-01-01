"""Writes an animated WebP from full frames, without leftovers of earlier pictures (pack.py uses it).

libwebp's own animation encoder leaves a pixel alone when it changed little since the frame before, so a slow fade piles up
into ghosts of the last picture. Here each 16 px block is compared with what was last written there, and written again as
soon as it is more than TOLERANCE levels off. Once the picture stands still, everything that is off at all is written.
"""
import io
import struct

import numpy as np
from PIL import Image

BLOCK = 16     # VP8's macroblock
TOLERANCE = 1  # levels a block may lag behind while things move


def _chunk(tag, data):
    return tag + struct.pack("<I", len(data)) + data + (b"\0" if len(data) & 1 else b"")


def _u24(n):
    return struct.pack("<I", n)[:3]


def _still(rgb, quality):
    """The picture's own chunks (ALPH, VP8) of a still lossy WebP."""
    held = io.BytesIO()
    Image.fromarray(rgb).save(held, "WEBP", quality=quality, method=6, exact=True)
    data, at, kept = held.getvalue(), 12, b""
    while at < len(data):
        tag, size = data[at:at + 4], struct.unpack("<I", data[at + 4:at + 8])[0]
        if tag in (b"ALPH", b"VP8 "):
            kept += _chunk(tag, data[at + 8:at + 8 + size])
        at += 8 + size + (size & 1)
    return kept


def _blocks(mask):
    """Any true pixel in a block: one value for each block."""
    h, w = mask.shape
    rows, cols = -(-h // BLOCK), -(-w // BLOCK)
    full = np.zeros((rows * BLOCK, cols * BLOCK), bool)
    full[:h, :w] = mask
    return full.reshape(rows, BLOCK, cols, BLOCK).any(axis=(1, 3))


def _with_neighbours(blocks):
    out = np.pad(blocks, 1)
    out = out | np.roll(out, 1, 0) | np.roll(out, -1, 0)
    out = out | np.roll(out, 1, 1) | np.roll(out, -1, 1)
    return out[1:-1, 1:-1]


def _pixels(blocks, w, h):
    return blocks.repeat(BLOCK, 0).repeat(BLOCK, 1)[:h, :w]


def _means(rgb):
    """Each block's mean colour: the codec's noise evens out in it, a leftover does not."""
    h, w = rgb.shape[0] // BLOCK, rgb.shape[1] // BLOCK
    return rgb[:h * BLOCK, :w * BLOCK].reshape(h, BLOCK, w, BLOCK, 3).mean(axis=(1, 3), dtype=np.float32)


def make(file, frames, fps, quality):
    """Writes the frames (pictures of one size, any iterable) and reads the file back. Returns a line of numbers."""
    parts, means, shown, last = [], [], None, None
    for n, image in enumerate(frames):
        now = np.asarray(image.convert("RGB"))
        h, w = now.shape[:2]
        span = round((n + 1) * 1000 / fps) - round(n * 1000 / fps)
        means.append(_means(now))
        if shown is None:
            shown = now.copy()
            parts.append([0, 0, w, h, span, 0b10, _still(now, quality)])
            last = now
            continue
        allowed = 0 if np.array_equal(now, last) else TOLERANCE
        last = now
        blocks = _blocks(np.abs(now.astype(np.int16) - shown).max(axis=2) > allowed)
        if not blocks.any():
            parts[-1][4] += span
            continue
        rows, cols = np.flatnonzero(blocks.any(1)), np.flatnonzero(blocks.any(0))
        y0, y1 = int(rows[0]) * BLOCK, min(h, (int(rows[-1]) + 1) * BLOCK)
        x0, x1 = int(cols[0]) * BLOCK, min(w, (int(cols[-1]) + 1) * BLOCK)
        drawn = _pixels(blocks, w, h)
        shown[drawn] = now[drawn]
        piece = now[y0:y1, x0:x1]
        whole = bool(drawn[y0:y1, x0:x1].all())
        if not whole:
            # what lies right beside a written block goes along unseen, so that the codec's smoothing of block edges meets
            # the real picture; farther away one flat colour costs nothing
            near = _pixels(_with_neighbours(blocks), w, h)
            unseen = np.where(near[..., None], now, np.uint8(32))
            piece = np.dstack([unseen, drawn.astype(np.uint8) * np.uint8(255)])[y0:y1, x0:x1]
        parts.append([x0, y0, x1 - x0, y1 - y0, span, 0b10 if whole else 0, _still(np.ascontiguousarray(piece), quality)])

    body = _chunk(b"VP8X", struct.pack("<I", 0x12) + _u24(w - 1) + _u24(h - 1)) + _chunk(b"ANIM", struct.pack("<IH", 0, 0))
    for x, y, pw, ph, span, flags, data in parts:
        body += _chunk(b"ANMF", _u24(x // 2) + _u24(y // 2) + _u24(pw - 1) + _u24(ph - 1) + _u24(span) + bytes([flags]) + data)
    with open(file, "wb") as out:
        out.write(b"RIFF" + struct.pack("<I", len(body) + 4) + b"WEBP" + body)
    return f"{len(parts)} of {len(means)} frames, {len(body) // 1024} KB, " + _checked(file, means, fps)


def _checked(file, means, fps):
    """The finished file, decoded, against the frames it was made of."""
    made = Image.open(file)
    ends, total = [], 0
    for i in range(made.n_frames):
        made.seek(i)
        made.load()
        total += made.info["duration"]
        ends.append(total)
    worst, i, held = (0.0, 0, 0, 0), -1, None
    for n, want in enumerate(means):
        at = round(n * 1000 / fps)
        if held is None or at >= ends[i]:
            i += 1
            made.seek(i)
            held = _means(np.asarray(made.convert("RGB")))
        gap = np.abs(held - want).max(axis=2)
        y, x = np.unravel_index(gap.argmax(), gap.shape)
        if gap[y, x] > worst[0]:
            worst = (float(gap[y, x]), at, int(x) * BLOCK, int(y) * BLOCK)
    return f"{total} ms, a block is at most %.1f levels off (at %d ms, x %d, y %d)" % worst

