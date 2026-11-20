import struct, sys
from collections import Counter

path = sys.argv[1]
raw = open(path, 'rb').read()

def lump(off):
    n, o = struct.unpack_from('<ii', raw, 4 + off * 8)
    return raw[o:o + n]

names = []
mi = lump(2)
count, = struct.unpack_from('<i', mi, 0)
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
    texinfo.append((vecs, mt, fl))

f = lump(7)
cnt = Counter()
for o in range(0, len(f) - 19, 20):
    planenum, side, loff, ti_, nlm, sm, lm, fl = struct.unpack_from('<hhhihhhh', f, o)
    if ti_ >= len(texinfo):
        continue
    vecs, mt, _ = texinfo[ti_]
    nm = names[mt] if 0 <= mt < len(names) else '?'
    cnt[nm] += 1
print('faces', sum(cnt.values()), 'texinfo', len(texinfo))
for nm, c in sorted(cnt.items()):
    if nm.startswith('{'):
        print('  %-18s faces=%d' % (nm, c))
