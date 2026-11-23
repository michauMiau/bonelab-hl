"""Compare an atlas rect's alpha mask with the source WAD texture's mask."""
import sys
sys.path.insert(0, '/home/truenas_admin/hl1mod')
from PIL import Image
from hl1bsp.wad3 import Wad3

page = Image.open('/root/.hermes/cache/scratch/atlas/page_0.png').convert('RGBA')
px = page.load()

rects = []
for line in open('/root/.hermes/cache/scratch/rects.txt'):
    line = line.split(']:', 1)[-1].strip() if line.startswith('[') else line
    p = line.split()
    if len(p) < 7:
        continue
    rects.append((p[0], int(p[1].split('=')[1]), int(p[2].split('=')[1]),
                  int(p[3].split('=')[1]), int(p[4].split('=')[1]),
                  int(p[5].split('=')[1]), int(p[6].split('=')[1]), p[7].split('=')[1]))

wad = Wad3.load('/root/.hermes/cache/scratch/hlroot/valve/halflife.wad')
for (name, x, y, w, h, texX, texY, src) in rects:
    tex = wad.miptex(name.upper())
    if tex is None or tex.width == 0:
        print(name, 'NOT IN WAD')
        continue
    bad = tot = 0
    for yy in range(h):
        for xx in range(w):
            six = (texX + xx) % tex.width
            tix = (texY + yy) % tex.height
            srcA = 0 if tex.indices[tix * tex.width + six] == 255 else 255
            dstA = px[x + xx, page.size[1] - 1 - (y + yy)][3]
            tot += 1
            if (srcA == 0) != (dstA == 0):
                bad += 1
    print(f"{name} rect=({x},{y},{w},{h}) tex=({texX},{texY}) src={tex.width}x{tex.height} alpha mismatch {bad}/{tot}")
