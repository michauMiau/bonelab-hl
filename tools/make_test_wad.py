"""Write a small synthetic WAD3 so the reader has a pixel-exact oracle."""

from __future__ import annotations

import numpy as np

from hl1bsp.wad3 import write_wad3


def main() -> None:
    rng = np.random.default_rng(7)
    a = rng.integers(0, 256, size=(16 * 16), dtype=np.uint8).tobytes()
    b = (np.add.outer(np.arange(8), np.arange(8)) % 256).astype(np.uint8).tobytes()
    write_wad3("test.wad", {"flat16": (16, 16, a), "ramp8": (8, 8, b)})
    print("wrote test.wad")


if __name__ == "__main__":
    main()
