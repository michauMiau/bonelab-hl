# hl1-maploader

Reads a GoldSrc BSP v30 (Half-Life 1) and turns it into renderable geometry with
its own textures and baked lightmaps. Built as the loader core for loading
Half-Life maps into BONELAB without a Unity crate; the parsing code is plain
C#/-able Python with no Unity dependency, so it ports to a MelonLoader mod.

## What it does

- Parses the BSP v30 lumps: planes, vertexes, edges, surfedges, texinfo, faces,
  lighting, models, embedded miptex textures and the entity lump.
- Resolves each face's texture, first from the embedded miptex lump, then from
  the WAD3 files the worldspawn entity lists in its `wad` keyvalue.
- Builds per-face triangles with texture UVs and lightmap UVs.
- Packs every lightmap into one atlas texture.
- Renders previews with a small software rasteriser so the result can be
  checked without a GPU or a game.

## Run it

```sh
python3 -m unittest discover -s tests          # needs data/c1a0.bsp
sh tools/fetch_test_data.sh                    # fetch that test map
python3 -m hl1bsp.preview data/c1a0.bsp -o out
```

`out/` gets `albedo.png`, `lightmap.png`, `vertex.png` and `lightmap_atlas.png`.

Useful checks:

```sh
python3 tools/check_lightmap.py data/c1a0.bsp   # byte-exact lightmap blocks
python3 tools/measure_memory.py data/c1a0.bsp   # atlas vs baked cost
python3 tools/engine_extents.py data/c1a0.bsp   # independent extents formula
```

## Layout

- `hl1bsp/bsp.py` BSP v30 reader, entities, embedded textures
- `hl1bsp/wad3.py` WAD3 reader and writer
- `hl1bsp/mesh.py` faces to triangles, lightmap extents, reconciliation
- `hl1bsp/lighting.py` atlas packing, bake and vertex-colour costing
- `hl1bsp/raster.py` software rasteriser used for previews
- `hl1bsp/preview.py` CLI
- `docs/LIGHTING.md` the lighting options, measured, and the recommendation

## Status

Local only for now: no git remote, the mod is developed locally too. Verified
against a real Valve BSP v30: 3,695 faces, lightmap blocks byte-exact, every face
resolves a texture, lightmap UVs normalised. See `docs/LIGHTING.md` for what is
measured and what is still unproven. `data/` is gitignored; the test map is
fetched by `tools/fetch_test_data.sh`.
