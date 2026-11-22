import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3
from PIL import Image

w = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')
m = w.miptex('SKY')
pal = m.palette
idx = m.indices
out = Image.new('RGBA', (m.width, m.height))
px = out.load()
for y in range(m.height):
    for x in range(m.width):
        i = idx[y * m.width + x]
        px[x, y] = (pal[i * 3], pal[i * 3 + 1], pal[i * 3 + 2], 0 if i == 255 else 255)
out = out.resize((256, 256), Image.NEAREST)
out.save('/root/.hermes/cache/scratch/sky_tex.png')
print('wrote', m.width, m.height)
