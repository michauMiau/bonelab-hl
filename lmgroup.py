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

lm = lump(8)
ti = lump(6)
texinfo = []
for o in range(0, len(ti) - 39, 40):
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append(mt)

faces = lump(7)
sums = defaultdict(lambda: [0, 0])
for o in range(0, len(faces) - 19, 20):
    planenum, side, firstedge, numedges, ti_ = struct.unpack_from('<hhihh', faces, o)
    nummap, = struct.unpack_from('<h', faces, o + 10)
    lightofs, = struct.unpack_from('<i', faces, o + 16)
    if ti_ < 0 or ti_ >= len(texinfo):
        continue
    nm = names[texinfo[ti_]] if 0 <= texinfo[ti_] < len(names) else '?'
    grp = nm[:1] if nm[:1] in ('~', '!', '{', '+') else 'plain'
    n = abs(numedges) * 16
    if lightofs < 0 or lightofs + n > len(lm):
        continue
    blk = lm[lightofs:lightofs + n]
    sums[grp][0] += sum(blk) / 255.0
    sums[grp][1] += len(blk)

for grp, (s, n) in sorted(sums.items()):
    print('%-6s texels=%-9d mean lightmap=%.3f' % (grp, n, s / max(1, n)))
