import sys
sys.path.insert(0, '/home/truanas_admin/hl1mod')
from hl1bsp.bsp import BSP
from hl1bsp.mesh import build_meshes

path = sys.argv[1]
bsp = BSP.load(path)
meshes = build_meshes(bsp)
print('faces', len(bsp.faces), 'meshes', len(meshes))
texinfo = bsp.texinfo
miptex_names = {}
for i, m in enumerate(bsp.miptexes):
    miptex_names[i] = m.name
for m in meshes:
    ti = texinfo[m.texinfo] if m.texinfo is not None and m.texinfo < len(texinfo) else None
    if ti is None:
        continue
    name = miptex_names.get(ti.miptex, '?')
    if not name.startswith('{'):
        continue
    s = m._uv[0] if hasattr(m, '_uv') else None
    print('brace face tex=%-16s verts=%d' % (name, len(m.positions)))
