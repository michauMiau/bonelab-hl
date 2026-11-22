import sys, glob
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3

for p in sorted(glob.glob('/root/.hermes/cache/scratch/hlroot/valve/maps/*.bsp')):
    raw = open(p, 'rb').read()
    import struct
    ofs, ln = struct.unpack_from('<ii', raw, 4 + 2 * 8)
    mi = raw[ofs:ofs + ln]
    c, = struct.unpack_from('<i', mi, 0)
    names = []
    for i in range(c):
        o, = struct.unpack_from('<i', mi, 4 + i * 4)
        names.append(mi[o:o + 16].split(b'\0')[0].decode('latin1') if 0 <= o < len(mi) else '?')
    sky = [n for n in names if n.lower().startswith('sky')]
    print('%-14s miptexes=%-4d sky=%s' % (p.split('/')[-1], c, sky[:6]))

w = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')
sky = [n for n in w.lumps if n.lower().startswith('sky')]
print('halflife.wad sky lumps:', sky)
for n in sky[:6]:
    m = w.miptex(n)
    print('  %-10s %dx%d pal255=%s idx255=%d/%d' % (n, m.width, m.height, tuple(m.palette[765:768]),
          sum(1 for v in m.indices if v == 255), len(m.indices)))
