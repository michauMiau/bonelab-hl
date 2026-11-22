"""Simulate the mod's rect + UV for every face and report any UV that lands
outside its own rect, or on a texel the bake did not write."""
import struct, sys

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

ti = lump(6)
texinfo = []
for o in range(0, len(ti) - 39, 40):
    v = struct.unpack_from('<8f', ti, o)
    mt, fl = struct.unpack_from('<ii', ti, o + 32)
    texinfo.append((v, mt, fl))

verts = lump(3)
V = [struct.unpack_from('<3f', verts, o) for o in range(0, len(verts) - 11, 12)]

import sys as _sys
_sys.path.insert(0, '/home/truanas_admin/hl1mod')
from hl1bsp.wad3 import Wad3
_sizes = {}
for w in ('halflife', 'decals', 'liquids', 'xeno'):
    try:
        for n in Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/%s.wad' % w).lumps:
            m = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/%s.wad' % w).miptex(n)
            _sizes[n.lower()] = (m.width, m.height)
    except Exception:
        pass
print('wad texture sizes:', len(_sizes))
edges = lump(12)
E = struct.unpack('<%di' % (len(edges) // 4), edges)
surf = lump(13)
S = struct.unpack('<%di' % (len(surf) // 4), surf)

faces = lump(7)
PAGE = 1024
bad_out = 0
bad_wrap = 0
checked = 0
worst = []
for o in range(0, len(faces) - 19, 20):
    pn, side, first, ne, ti_, = struct.unpack_from('<hihhh', faces, o)
    if not (0 <= ti_ < len(texinfo)):
        continue
    vecs, mt, fl = texinfo[ti_]
    if not (0 <= mt < len(names)):
        continue
    name = names[mt]
    sAxis = vecs[0:3]; sOff = vecs[3]
    tAxis = vecs[4:7]; tOff = vecs[7]
    idx = []
    for e in range(ne):
        se = S[first + e]
        e = E[abs(se)] & 0xFFFFFFFF
        a, b = e & 0xFFFF, (e >> 16) & 0xFFFF
        idx.append(a if se > 0 else b)
    if len(idx) < 3:
        continue
    ss = [V[i][0] * sAxis[0] + V[i][1] * sAxis[1] + V[i][2] * sAxis[2] + sOff for i in idx]
    tt = [V[i][0] * tAxis[0] + V[i][1] * tAxis[1] + V[i][2] * tAxis[2] + tOff for i in idx]
    if any(v != v or v in (float('inf'), float('-inf')) for v in ss + tt):
        continue
    x = int(min(ss) // 1); y = int(min(tt) // 1)
    tw, th = _sizes.get(name.lower(), (0, 0))
    if tw == 0:
        tw = int(max(ss) - min(ss)) or 1
        th = int(max(tt) - min(tt)) or 1
    w = min(int(max(ss) // 1) - x + 1, tw)
    h = min(int(max(tt) // 1) - y + 1, th)
    if w <= 0 or h <= 0:
        continue
    wrapS = (max(ss) - min(ss)) > tw
    wrapT = (max(tt) - min(tt)) > th
    checked += 1
    for i in range(len(idx)):
        s0 = int(ss[i] // 1); t0 = int(tt[i] // 1)
        su = ((s0 - x) % tw) if wrapS else (s0 - x)
        sv = ((t0 - y) % th) if wrapT else (t0 - y)
        if su < 0 or su > w - 1 or sv < 0 or sv > h - 1:
            bad_out += 1
            if len(worst) < 6:
                worst.append((name, su, sv, w, h))
        # the bake wrote column xx with six = (x + xx) % tw ; the UV must sample
        # a column whose six equals the texel under the vertex
        want = s0 % tw
        got = (x + su) % tw
        if abs(want - got) > 0.51:
            bad_wrap += 1
print('faces checked:', checked)
print('UV outside its rect:', bad_out)
print('UV texel mismatch vs bake:', bad_wrap)
for w in worst:
    print('  e.g.', w)
