import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from hl1bsp.bsp import BSP, LUMP_NAMES

bsp = BSP.load(Path(sys.argv[1]))

print("version", bsp.version)
for i, name in LUMP_NAMES.items():
    ofs, ln = bsp.lumps[i]
    print(f"  {name:12s} ofs={ofs:8d} len={ln:8d}")

planes = bsp.planes
verts = bsp.vertexes
edges = bsp.edges
surfedges = bsp.surfedges
texinfo = bsp.texinfo
faces = bsp.faces
models = bsp.models
miptexes = bsp.miptexes

print(
    f"planes={len(planes)} verts={len(verts)} edges={len(edges)} "
    f"surfedges={len(surfedges)} texinfo={len(texinfo)} faces={len(faces)} "
    f"models={len(models)} miptexes={len(miptexes)}"
)

lit = [f for f in faces if f.lit]
print(f"lit faces={len(lit)} unlit={len(faces) - len(lit)}")

total = 0
for f in lit:
    total += f.numstyles * 3
print("lighting lump bytes", bsp.lumps[8][1], "sum over faces (styles*3 placeholder)", total)

missing = [t.miptex for t in texinfo if t.miptex >= len(miptexes)]
print("texinfo with out-of-range miptex:", len(missing))

names = {m.name.lower() for m in miptexes}
used = {miptexes[t.miptex].name.lower() for t in texinfo if 0 <= t.miptex < len(miptexes)}
print("distinct textures used by faces:", len(used))

print("worldspawn wad list:")
for p in bsp.wad_paths():
    print("   ", p)

print("entity classnames:", len({e.keys.get('classname', '') for e in bsp.entities}))
print("first entities:", [(e.keys.get('classname'), e.keys.get('wad', '')[:40]) for e in bsp.entities[:3]])
