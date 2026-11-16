import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import numpy as np

from hl1bsp.bsp import BSP
from hl1bsp.mesh import build_meshes
from hl1bsp.lighting import baked_cost, lightmap_atlas

bsp = BSP.load(sys.argv[1])
faces = build_meshes(bsp)

used = {}
for f in faces:
    used[f.texture] = (f.tex_width, f.tex_height)
src_bytes = sum(w * h * 3 for w, h in used.values())
print(f"distinct source textures used: {len(used)}  total {src_bytes / 1e6:.2f} MB")

rect = 0
for f in faces:
    s, t = f._st
    rect += (s.max() - s.min()) * (t.max() - t.min())
print(f"sum of per-face texture rects: {rect * 3 / 1e6:.2f} MB (RGB)")

print(f"naive per-face full-texture copies: {baked_cost(faces) / 1e6:.2f} MB")

atlas, _ = lightmap_atlas(faces)
print(f"lightmap atlas: {atlas.shape[1]}x{atlas.shape[0]} = {atlas.nbytes / 1e6:.2f} MB")

total_lux = sum(f.lm_dims[0] * f.lm_dims[1] for f in faces)
print(f"total luxels: {total_lux}")
