import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import numpy as np

from hl1bsp.wad3 import PALETTE, Wad3, write_wad3

ROOT = Path(__file__).resolve().parents[1]


class Wad3Test(unittest.TestCase):
    def test_roundtrip_pixel_exact(self):
        out = ROOT / "data" / "_test.wad"
        out.parent.mkdir(exist_ok=True)
        write_wad3(
            out,
            {"flat16": (16, 16, bytes(range(256))), "ramp8": (8, 8, bytes([7] * 64))},
        )
        wad = Wad3.load(out)
        self.assertEqual(set(wad.lumps), {"flat16", "ramp8"})

        m = wad.miptex("flat16")
        self.assertEqual((m.width, m.height), (16, 16))
        rgb = np.frombuffer(m.rgb(), dtype=np.uint8).reshape(16, 16, 3)
        pal = np.frombuffer(PALETTE, dtype=np.uint8).reshape(256, 3)
        self.assertTrue(np.array_equal(rgb.reshape(-1, 3), pal))

        m2 = wad.miptex("RAMP8")
        self.assertEqual((m2.width, m2.height), (8, 8))
        want7 = pal[7]
        self.assertTrue(np.all(np.frombuffer(m2.rgb(), dtype=np.uint8) == np.tile(want7, 64)))
        out.unlink()

    def test_rejects_non_wad(self):
        with self.assertRaises(ValueError):
            Wad3(b"NOTAWAD")


if __name__ == "__main__":
    unittest.main()
