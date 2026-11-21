import struct, sys
from collections import defaultdict

raw = open(sys.argv[1], 'rb').read()
def lump(i):
    ofs, ln = struct.unpack_from('<ii', raw, 4 + i * 8)
    return raw[ofs:ofs + ln]

mi = lump(2)
c, = struct.unpack_from('<i', mi, 0)
names = []
for i in range(c):
    o, = struct.unpack_from('<i', mi, 4 + i * 4)
    names.append(mi[o:o + 16].split(b'\0')[0].decode('latin1') if 0 <= o < len(mi) else '?')

verts = lump(3)
V = [struct.unpack_from('<3f', verts, o) for o in range(0, len(verts) - 11, 12)]
edges = lump(12)
E = [struct.unpack_from('<hh', edges, o) for o in range(0, len(edges) - 3, 4)]
surf = lump(13)
S = [struct.unpack_from('<i', surf, o)[0] for o in range(0, len(surf) - 3, 4)]
ti = lump(6)
texinfo = []
for o in range(0, len(ti) - 39, 40):
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append(mt)

faces = lump(7)
areas = defaultdict(float)
counts = defaultdict(int)
for o in range(0, len(faces) - 19, 20):
    planenum, side, firstedge, numedges, ti_ = struct.unpack_from('<hhihh', faces, o)
    if ti_ < 0 or ti_ >= len(texinfo):
        continue
    mt = texinfo[ti_]
    nm = names[mt] if 0 <= mt < len(names) else '?'
    pts = []
    for k in range(abs(numedges)):
        se = S[(firstedge + k) % len(S)] if S else 0
        a, b = E[abs(se)] if E else (0, 0)
        p = V[b if se > 0 else a] if V else (0, 0, 0)
        pts.append(p)
    area = 0.0
    for k in range(1, len(pts) - 1):
        ax, ay, az = pts[0]
        bx, by, bz = pts[k]
        cx, cy, cz = pts[k + 1]
        ux, uy, uz = bx - ax, by - ay, bz - az
        vx, vy, vz = cx - ax, cy - ay, cz - az
        nx = uy * vz - uz * vy
        ny = uz * vx - ux * vz
        nz = ux * vy - uy * vx
        area += 0.5 * (nx * nx + ny * ny + nz * nz) ** 0.5
    areas[nm] += area
    counts[nm] += 1

rows = sorted(areas.items(), key=lambda kv: -kv[1])[:14]
for nm, a in rows:
    print('%-20s faces=%-4d area=%.0f' % (nm, counts[nm], a))
