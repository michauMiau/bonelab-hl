import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3
from PIL import Image

w = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')
for n in ('{LADDER1', '{LADDER3B', '{GRATE2A', '{RAIL1', '{FENCE2'):
    m = w.miptex(n)
    pal = m.palette
    idx = m.indices
    out = Image.new('RGBA', (m.width, m.height))
    px = out.load()
    for y in range(m.height):
        for x in range(m.width):
            i = idx[y * m.width + x]
            r, g, b = pal[i * 3], pal[i * 3 + 1], pal[i * 3 + 2]
            a = 0 if i == 255 else 255
            px[x, y] = (r, g, b, a)
    out = out.resize((m.width * 6, m.height * 6), Image.NEAREST)
    p = '/root/.hermes/cache/scratch/tex_%s.png' % n.strip('{}').lower()
    out.save(p)
    print('wrote', p, m.width, m.height)
