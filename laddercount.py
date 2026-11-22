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

ti = lump(6)
texinfo = []
for o in range(0, len(ti) - 39, 40):
    vecs = struct.unpack_from('<8f', ti, o)
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append((vecs, mt, fl))

planes = lump(4)
pl = []
for o in range(0, len(planes) - 19, 20):
    n = struct.unpack_from('<3f', planes, o)
    d, t = struct.unpack_from('<fi', planes, o + 12)
    pl.append((n, d, t))

verts = lump(10)
vs = [struct.unpack_from('<3f', verts, o) for o in range(0, len(verts) - 11, 12)]

surf = lump(14) if len(raw) > 0 else b''
edges = lump(12)
surfedges = struct.unpack('<%di' % (len(surf) // 4), surf) if len(surf) >= 4 else []
ed = struct.unpack('<%di' % (len(edges) // 4), edges) if len(edges) >= 4 else []

faces = lump(7)
counts = defaultdict(int)
ladder = defaultdict(int)
for o in range(0, len(faces) - 19, 20):
    ne, = struct.unpack_from('<h', faces, o + 2)
    ti_, = struct.unpack_from('<h', faces, o + 8)
    pn, = struct.unpack_from('<h', faces, o + 10)
    if not (0 <= ti_ < len(texinfo)):
        continue
    mt = texinfo[ti_][1]
    if not (0 <= mt < len(names)):
        continue
    n = names[mt]
    counts[n] += 1
    if n.startswith('{') and 'ladder' in n.lower() and 0 <= pn < len(pl):
        nx, ny, nz = pl[pn][0]
        if abs(ny) < 0.2:
            ladder[n] += 1
print('ladder faces (near-vertical, {*ladder*):', dict(ladder))
print('top textures:', sorted(counts.items(), key=lambda kv: -kv[1])[:8])
