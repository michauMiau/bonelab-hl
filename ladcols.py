import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3

w = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')
for nm in ('{LADDER1', '{LADDER3B'):
    m = w.miptex(nm)
    tw, th = m.width, m.height
    idx = m.indices
    cols = []
    for x in range(tw):
        z = sum(1 for y in range(th) if idx[y * tw + x] == 255)
        cols.append(z)
    rows = []
    for y in range(th):
        z = sum(1 for x in range(tw) if idx[y * tw + x] == 255)
        rows.append(z)
    print(nm, tw, 'x', th)
    print('  transparent per column:', cols)
    print('  transparent per row   :', rows)
