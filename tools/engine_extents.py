import sys
import math
import struct
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import numpy as np

from hl1bsp.bsp import BSP, LUMP_LIGHTING

bsp = BSP.load(sys.argv[1])
lump_len = bsp.lumps[LUMP_LIGHTING][1]
texinfo = bsp.texinfo
verts32 = np.array(bsp.vertexes, dtype=np.float32)
edges = bsp.edges
surfedges = bsp.surfedges


def engine_product(point, vecs):
    val = np.float32(np.float64(point[0]) * np.float64(vecs[0]))
    tmp = np.float32(np.float64(point[1]) * np.float64(vecs[1]))
    val = np.float32(np.float64(val) + np.float64(tmp))
    tmp = np.float32(np.float64(point[2]) * np.float64(vecs[2]))
    val = np.float32(np.float64(val) + np.float64(tmp))
    val = np.float32(np.float64(val) + np.float64(vecs[3]))
    return float(val)


rows = []
for face in bsp.faces:
    ti = texinfo[face.texinfo]
    idx = []
    for se in surfedges[face.firstedge : face.firstedge + face.numedges]:
        v0, v1 = edges[abs(se)]
        idx.append(v0 if se >= 0 else v1)
    wh = []
    for j in (0, 1):
        vals = [engine_product(verts32[i], ti.vecs[j]) for i in idx]
        mn = math.floor(min(vals) / 16.0)
        mx = math.ceil(max(vals) / 16.0)
        wh.append(int(mx - mn) + 1)
    rows.append((face, wh))

ordered = sorted(rows, key=lambda r: r[0].lightofs)
bad = 0
for i, (face, wh) in enumerate(ordered):
    end = ordered[i + 1][0].lightofs if i + 1 < len(ordered) else lump_len
    blk = end - face.lightofs
    if blk != face.numstyles * wh[0] * wh[1] * 3:
        bad += 1
        if bad <= 5:
            print("MISMATCH", face.lightofs, wh, face.numstyles, blk)
print(f"engine-exact arithmetic mismatches: {bad}/{len(ordered)}")
