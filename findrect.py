"""Find where a source texture actually sits in the dumped page, and compare
with the rect the log claimed."""
import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from PIL import Image
from hl1bsp.wad3 import Wad3

page = Image.open('/root/.hermes/cache/scratch/atlas/page_0.png').convert('RGBA')
W, H = page.size
px = page.load()
wad = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')

name = sys.argv[1]
tex = wad.miptex(name.upper())
tw, th = tex.width, tex.height
pal = [tuple(tex.palette[i * 3:i * 3 + 3]) for i in range(len(tex.palette) // 3)]
# build the expected RGB (ignore alpha: the bake multiplies by a lightmap gain)
exp = []
for ty in range(th):
    for tx in range(tw):
        exp.append(pal[tex.indices[ty * tw + tx]])

best = None
step = 1
for oy in range(0, H - th, step):
    for ox in range(0, W - tw, step):
        score = 0
        for ty in range(0, th, 3):
            base = (oy + ty) * W + ox
            for tx in range(0, tw, 3):
                r, g, b, a = px[ox + tx, oy + ty]
                e = exp[ty * tw + tx]
                if a and abs(r - e[0]) < 26 and abs(g - e[1]) < 26 and abs(b - e[2]) < 26:
                    score += 1
        tot = len(range(0, th, 3)) * len(range(0, tw, 3))
        frac = score / tot
        if best is None or frac > best[0]:
            best = (frac, ox, oy)
        if frac > 0.9:
            break
    if best and best[0] > 0.9:
        break
print(name, 'best match', round(best[0], 3), 'at', best[1], best[2], 'claimed rect in rects.txt')
