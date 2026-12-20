"""Periodic bark with a neutral UV strip for untextured faces."""
import struct
import zlib
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter


def chunk(tag, data):
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))


def generate():
    rng = np.random.default_rng(746)
    grain = gaussian_filter(rng.normal(size=(256, 256)), (12, 1.8), mode="wrap")
    shade = np.clip(229 + 370 * grain - 22 * (grain < -.055), 166, 255)
    shade[:, :16] = 255
    rows = b"".join(bytes(1) + row.tobytes() for row in shade.astype('u1'))
    header = struct.pack(">2I5B", 256, 256, 8, 0, 0, 0, 0)
    out = Path(__file__).resolve().parents[2] / "game/assets/trees"
    out.mkdir(exist_ok=True)
    (out / "bark_albedo.png").write_bytes(
        b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
        + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


if __name__ == "__main__":
    generate()
