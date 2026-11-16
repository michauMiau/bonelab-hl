import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from hl1bsp.bsp import BSP, LUMP_LIGHTING
from hl1bsp.mesh import build_meshes, lightmap_byte_sum

bsp = BSP.load(sys.argv[1])
lump_len = bsp.lumps[LUMP_LIGHTING][1]
faces = build_meshes(bsp)
total = lightmap_byte_sum(faces)
print(f"faces={len(faces)} lightmap bytes={total} lump={lump_len} match={total == lump_len}")

lit = sorted((f for f in faces if f.lm_samples is not None), key=lambda f: f.lightofs)
bad = 0
for i, f in enumerate(lit):
    end = lit[i + 1].lightofs if i + 1 < len(lit) else lump_len
    measured = end - f.lightofs
    expected = f.numstyles * f.lm_dims[0] * f.lm_dims[1] * 3
    if measured != expected:
        bad += 1
        print("  MISMATCH", f.lightofs, f.lm_dims, f.numstyles, measured, expected)
print(f"per-face block mismatches: {bad}/{len(lit)}")
