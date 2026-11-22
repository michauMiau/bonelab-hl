"""Check BuildHoles' interpolation: the quad corners must land on the face plane.
For each { face, interpolate the (s,t) corners and compare against the face's
own polygon vertices (they lie on the same plane)."""
import struct, sys
from collections import deque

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
ed = lump(12)
E = struct.unpack('<%di' % (len(ed) // 4), ed)
se = lump(13)
S = struct.unpack('<%di' % (len(se) // 4), se)
faces = lump(7)

checked = 0
bad = 0
worst = []
for o in range(0, len(faces) - 19, 20):
    pn, side, first, ne, ti_ = struct.unpack_from('<hihhh', faces, o)
    if not (0 <= ti_ < len(texinfo)):
        continue
    vecs, mt, fl = texinfo[ti_]
    if not (0 <= mt < len(names)) or not names[mt].startswith('{'):
        continue
    sA = vecs[0:3]; sO = vecs[3]
    tA = vecs[4:7]; tO = vecs[7]
    idx = []
    for e in range(ne):
        s = S[first + e]
        v = E[abs(s)] & 0xFFFFFFFF
        a, b = v & 0xFFFF, (v >> 16) & 0xFFFF
        idx.append(a if s > 0 else b)
    if len(idx) < 3:
        continue
    P = [V[i] for i in idx]
    ss = [p[0] * sA[0] + p[1] * sA[1] + p[2] * sA[2] + sO for p in P]
    tt = [p[0] * tA[0] + p[1] * tA[1] + p[2] * tA[2] + tO for p in P]
    s0, t0 = ss[0], tt[0]
    sl2 = sum(x * x for x in sA)
    tl2 = sum(x * x for x in tA)
    if sl2 < 1e-12 or tl2 < 1e-12:
        continue
    # solve p = p0 + a*sA + b*tA for (a,b) from the two dot equations
    aa = sl2
    bb = sum(sA[k] * tA[k] for k in range(3))
    dd = tl2
    det = aa * dd - bb * bb
    checked += 1
    err = 0.0
    for i, p in enumerate(P):
        if abs(det) < 1e-12:
            break
        u = ss[i] - s0
        v = tt[i] - t0
        a = (u * dd - v * bb) / det
        b = (v * aa - u * bb) / det
        for k in range(3):
            want = p[k]
            got = P[0][k] + a * sA[k] + b * tA[k]
            err = max(err, abs(want - got))
    if err > 0.02:
        bad += 1
        if len(worst) < 5:
            worst.append((names[mt], round(err, 3), round(sl2, 2), round(tl2, 2)))
print('cutout faces checked:', checked)
print('interpolation error > 2cm:', bad)
for w in worst:
    print('  e.g.', w)
