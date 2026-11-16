import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from hl1bsp.bsp import BSP, LUMP_LIGHTING
from hl1bsp.mesh import build_meshes, lightmap_byte_sum

ROOT = Path(__file__).resolve().parents[1]
BSP_PATH = ROOT / "data" / "c1a0.bsp"


@unittest.skipUnless(BSP_PATH.exists(), "run tools/fetch_test_data.sh first")
class RealBSPTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.bsp = BSP.load(BSP_PATH)
        cls.faces = build_meshes(cls.bsp)

    def test_header_and_lumps(self):
        self.assertEqual(self.bsp.version, 30)
        self.assertEqual(len(self.bsp.faces), 3695)
        self.assertEqual(len(self.bsp.vertexes), 5203)
        self.assertEqual(len(self.bsp.miptexes), 164)
        self.assertGreater(len(self.bsp.entities), 200)

    def test_lightmap_bytes_match_lump(self):
        total = lightmap_byte_sum(self.faces)
        lump = self.bsp.lumps[LUMP_LIGHTING][1]
        self.assertEqual(total, lump)

    def test_every_lightmap_block_matches_its_offset(self):
        faces = sorted(
            (f for f in self.faces if f.lm_samples is not None),
            key=lambda f: f.lightofs,
        )
        lump = self.bsp.lumps[LUMP_LIGHTING][1]
        for i, f in enumerate(faces):
            end = faces[i + 1].lightofs if i + 1 < len(faces) else lump
            w, h = f.lm_dims
            self.assertEqual(end - f.lightofs, f.numstyles * w * h * 3)

    def test_every_face_resolves_a_texture(self):
        names = {m.name.lower() for m in self.bsp.miptexes}
        for f in self.faces:
            self.assertIn(f.texture.lower(), names)

    def test_worldspawn_lists_wads(self):
        self.assertTrue(self.bsp.wad_paths())
        self.assertTrue(any(p.endswith("halflife.wad") for p in self.bsp.wad_paths()))

    def test_lightmap_uvs_are_normalised(self):
        for f in self.faces:
            if f.lm_samples is None:
                continue
            self.assertGreaterEqual(float(f.lm_uv.min()), 0.0)
            self.assertLessEqual(float(f.lm_uv.max()), 1.0)


if __name__ == "__main__":
    unittest.main()
