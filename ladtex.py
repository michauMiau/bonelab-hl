import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3

w = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')
for n in ('{ladder1', '{ladder3b', '{grate2a', '{rail1', '{fence2'):
    if n not in w.lumps:
        print(n, 'NOT IN WAD')
        continue
    m = w.miptex(n)
    pal = getattr(m, 'palette', None)
    idx = getattr(m, 'indices', None)
    c255 = tuple(pal[765:768]) if pal is not None and len(pal) >= 768 else None
    cnt = sum(1 for v in (idx or []) if v == 255)
    print('%-12s %3dx%-3d pal255=%s idx255=%d/%d' % (n, m.width, m.height, c255, cnt, len(idx or [])))
