import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3
from PIL import Image

WAD = '/root/.hermes/cache/scratch/hlroot/valve/halflife.wad'
w = Wad3.load(WAD)
for n in ('{GRATESTEP2', '~SPOTBLUE', '~SPOTYELLOW'):
    if n not in w.lumps:
        print(n, 'missing')
        continue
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
    out = out.resize((m.width * 8, m.height * 8), Image.NEAREST)
    p = '/root/.hermes/cache/scratch/t2_%s.png' % n.strip('{}~').lower()
    out.save(p)
    print('wrote', p, m.width, m.height)
