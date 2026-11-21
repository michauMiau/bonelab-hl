import sys, glob
sys.path.insert(0, '/home/truanas_admin/hl1mod')
from hl1bsp.wad3 import Wad3

order = [p for p in sorted(glob.glob('/root/.hermes/cache/scratch/hlroot/valve/*.wad'))]
seen = {}
for p in order:
    try:
        w = Wad3.load(p)
    except Exception:
        continue
    for n in w.lumps:
        if n in seen:
            print('OVERRIDE %-18s %-14s -> %-14s' % (n, seen[n], p.split('/')[-1]))
        seen[n] = p.split('/')[-1]
print('total distinct names', len(seen))
