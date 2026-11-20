import struct, sys

path = sys.argv[1]
raw = open(path, 'rb').read()

def lump(off):
    ver, = struct.unpack_from('<i', raw, 0)
    n, o = struct.unpack_from('<ii', raw, 4 + off * 8)
    return raw[o:o + n]

# miptex names
names = []
mi = lump(2)
count, = struct.unpack_from('<i', mi, 0)
for i in range(count):
    off, = struct.unpack_from('<i', mi, 4 + i * 4)
    if off < 0 or off + 40 > len(mi):
        names.append('?')
        continue
    nm = mi[off:off + 16].split(b'\0')[0].decode('latin1')
    names.append(nm)

ti = lump(6)
texinfo = []
for o in range(0, len(ti) - 79, 80):
    s = struct.unpack_from('<8f', ti, o)
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append((s, mt, fl))

f = lump(7)
from collections import Counter
cnt = Counter()
ext = {}
for o in range(0, len(f) - 19, 20):
    planenum, side, loff, ti_, nlm, sm, lm, fl = struct.unpack_from('<hhhihhhh', f, o)
    if ti_ >= len(texinfo):
        continue
    s, mt, _ = texinfo[ti_]
    nm = names[mt] if 0 <= mt < len(names) else '?'
    cnt[nm] += 1
    if nm.startswith('{'):
        # S/T extent along this face's verts: lightmap offset gives a hint of size
        ext.setdefault(nm, []).append((lm, nlm))
print('faces', sum(cnt.values()))
print('brace textures used:')
for nm, c in sorted(cnt.items()):
    if nm.startswith('{'):
        print('  %-18s faces=%d  lm/nlm sample=%s' % (nm, c, ext[nm][:3]))
