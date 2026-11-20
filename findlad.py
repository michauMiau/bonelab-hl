import sys, glob
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from hl1bsp.wad3 import Wad3

want = ('{ladder1', '{ladder3b', '{grate2a', '{rail1', '{fence2', 'sky')
for p in sorted(glob.glob('/root/.hermes/cache/scratch/hlroot/valve/*.wad')):
    try:
        w = Wad3.load(p)
    except Exception as e:
        print(p, 'ERR', e)
        continue
    hit = [n for n in w.lumps if n.lower().startswith(want)]
    print('%-14s lumps=%-5d %s' % (p.split('/')[-1], len(w.lumps), hit[:8]))
    for n in hit[:3]:
        m = w.miptex(n)
        pal = getattr(m, 'palette', None)
        idx = getattr(m, 'indices', None)
        c255 = tuple(pal[765:768]) if pal is not None and len(pal) >= 768 else None
        cnt = sum(1 for v in (idx or []) if v == 255)
        print('    %-12s %3dx%-3d pal255=%s idx255=%d/%d' % (n, m.width, m.height, c255, cnt, len(idx or [])))
