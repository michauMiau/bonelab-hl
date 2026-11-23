"""Render one face by sampling the dumped atlas with the mod's UV maths and
compare against the source WAD texture. This is the end-to-end UV check."""
import sys, struct
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from PIL import Image
from hl1bsp.wad3 import Wad3

WANT = sys.argv[1]
raw = open('/root/.hermes/cache/scratch/hlroot/valve/maps/boot_camp.bsp', 'rb').read()
def lump(i):
    ofs, ln = struct.unpack_from('<ii', raw, 4 + i * 8)
    return raw[ofs:ofs + ln]

mi = lump(2); c, = struct.unpack_from('<i', mi, 0)
names = []
for i in range(c):
    o, = struct.unpack_from('<i', mi, 4 + i * 4)
    names.append(mi[o:o + 16].split(b'\0')[0].decode('latin1'))
ti = lump(6)
texinfo = [(struct.unpack_from('<8f', ti, o),) + struct.unpack_from('<ii', ti, o + 32) for o in range(0, len(ti) - 39, 40)]
verts = lump(3)
V = [struct.unpack_from('<3f', verts, o) for o in range(0, len(verts) - 11, 12)]
ed = lump(12); E = struct.unpack('<%di' % (len(ed) // 4), ed)
se = lump(13); S = struct.unpack('<%di' % (len(se) // 4), se)
faces = lump(7)

# rects from the log
rects = {}
for line in open('/root/.hermes/cache/scratch/rects.txt'):
    line = line.split(']:', 1)[-1].strip() if line.startswith('[') else line.strip()
    p = line.split()
    if len(p) < 8:
        continue
    rects.setdefault(p[0], []).append((int(p[1].split('=')[1]), int(p[2].split('=')[1]),
                                       int(p[3].split('=')[1]), int(p[4].split('=')[1]),
                                       int(p[5].split('=')[1]), int(p[6].split('=')[1])))

page = Image.open('/root/.hermes/cache/scratch/atlas/fresh.png').convert('RGBA')
PS = page.size[0]
px = page.load()
wad = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')

found = 0
for o in range(0, len(faces) - 19, 20):
    pn, side, first, ne, ti_ = struct.unpack_from('<hihhh', faces, o)
    vecs, mt, fl = texinfo[ti_]
    if names[mt].lower() != WANT.lower():
        continue
    idx = []
    for e in range(ne):
        s = S[first + e]
        v = E[abs(s)] & 0xFFFFFFFF
        a, b = v & 0xFFFF, (v >> 16) & 0xFFFF
        idx.append(a if s > 0 else b)
    if len(idx) < 3:
        continue
    sA = vecs[0:3]; sO = vecs[3]; tA = vecs[4:7]; tO = vecs[7]
    ss = [V[i][0]*sA[0]+V[i][1]*sA[1]+V[i][2]*sA[2]+sO for i in idx]
    tt = [V[i][0]*tA[0]+V[i][1]*tA[1]+V[i][2]*tA[2]+tO for i in idx]
    x = int(min(ss)//1); y = int(min(tt)//1)
    tex = wad.miptex(WANT.upper())
    w = min(int(max(ss)//1) - x + 1, tex.width)
    h = min(int(max(tt)//1) - y + 1, tex.height)
    cand = [r for r in rects.get(WANT, []) if r[2] == w and r[3] == h]
    if not cand:
        continue
    rx, ry = cand[0][0], cand[0][1]
    found += 1
    if found > 1:
        break
    print('face rect would be', x, y, w, h, 'tex', tex.width, tex.height, 'using logged atlas rect', rx, ry)
    # sample the atlas with the mod's UVs on a grid over (s,t)
    ok = bad = 0
    for gy in range(24):
        for gx in range(24):
            s = x + (gx + 0.5) / 24 * w
            t = y + (gy + 0.5) / 24 * h
            su = int(s) - x
            sv = int(t) - y
            u = (rx + su) / PS
            v = (ry + sv) / PS
            ax = int(u * PS); ay = PS - 1 - int(v * PS)
            r, g, b, a = px[ax, ay]
            six = int(s) % tex.width; tix = int(t) % tex.height
            pi = tex.indices[tix * tex.width + six] * 3
            pr, pg, pb = tex.palette[pi], tex.palette[pi+1], tex.palette[pi+2]
            if a and abs(r-pr) < 30 and abs(g-pg) < 30 and abs(b-pb) < 30:
                ok += 1
            else:
                bad += 1
    print(f'{WANT}: atlas-vs-source over the face: match {ok} mismatch {bad}')
