import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3
from PIL import Image

WAD = '/root/.hermes/cache/scratch/hlroot/valve/halflife.wad'
w = Wad3.load(WAD)
names = [n for n in w.lumps if 'light' in n.lower() or 'lamp' in n.lower() or 'bulb' in n.lower()]
print('candidates:', names[:14])
for n in names[:6]:
    m = w.miptex(n)
    pal = m.palette
    idx = m.indices
    out = Image.new('RGBA', (m.width, m.height))
    px = out.load()
    for y in range(m.height):
        for x in range(m.width):
            i = idx[y * m.width + x]
            r, g, b = pal[i * 3], pal[i * 3 + 1], pal[i * 3 + 2]
            px[x, y] = (r, g, b, 0 if i == 255 else 255)
    sc = max(1, 128 // max(m.width, m.height))
    out = out.resize((m.width * sc, m.height * sc), Image.NEAREST)
    p = '/root/.hermes/cache/scratch/light_%s.png' % n.strip('{}~+0123456789').lower()
    out.save(p)
    print('wrote', p, m.width, m.height, 'unique palette entries used:', len(set(idx)))
