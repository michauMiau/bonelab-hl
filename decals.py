import struct, sys

raw = open(sys.argv[1], 'rb').read()
def lump(i):
    ofs, ln = struct.unpack_from('<ii', raw, 4 + i * 8)
    return raw[ofs:ofs + ln]

mi = lump(2)
count, = struct.unpack_from('<i', mi, 0)
names = []
for i in range(count):
    off, = struct.unpack_from('<i', mi, 4 + i * 4)
    if off < 0 or off + 16 > len(mi):
        names.append('?')
        continue
    names.append(mi[off:off + 16].split(b'\0')[0].decode('latin1'))

ti = lump(6)
texinfo = []
for o in range(0, len(ti) - 39, 40):
    vecs = struct.unpack_from('<8f', ti, o)
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append((vecs, mt))

verts = lump(3)
V = []
for o in range(0, len(verts) - 11, 12):
    V.append(struct.unpack_from('<3f', verts, o))

edges = lump(12)
E = []
for o in range(0, len(edges) - 3, 4):
    a, b = struct.unpack_from('<hh', edges, o)
    E.append((a, b))

surf = lump(13)
S = [struct.unpack_from('<i', surf, o)[0] for o in range(0, len(surf) - 3, 4)]

faces = lump(7)
out = []
for o in range(0, len(faces) - 19, 20):
    planenum, side, loff, numedges, ti_ = struct.unpack_from("<hhihh", faces, o)
    if ti_ < 0 or ti_ >= len(texinfo):
        continue
    vecs, mt = texinfo[ti_]
    nm = names[mt] if 0 <= mt < len(names) else '?'
    first, n = struct.unpack_from('<hh', faces, o + 4)  # loff reused? no
    out.append((nm, ti_, vecs))
print('faces with texinfo', len(out))
from collections import Counter
c = Counter(nm for nm, _, _ in out)
print('brace textures:')
for nm, k in sorted(c.items()):
    if nm.startswith('{'):
        print('  %-18s faces=%d' % (nm, k))
