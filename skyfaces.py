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
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append((mt, fl))

faces = lump(7)
cnt = defaultdict(int)
for o in range(0, len(faces) - 19, 20):
    ti_, = struct.unpack_from('<h', faces, o + 8)
    if 0 <= ti_ < len(texinfo):
        mt = texinfo[ti_][0]
        if 0 <= mt < len(names):
            cnt[names[mt]] += 1
sky = {k: v for k, v in cnt.items() if k.lower().startswith('sky')}
print('faces using a sky texture:', sky)
print('total faces:', sum(cnt.values()), 'distinct textures used:', len(cnt))
