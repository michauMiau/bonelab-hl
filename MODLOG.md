# MODLOG

## Phase 1 - loader core and the lighting question

**Goal.** Load a Half-Life 1 BSP into BONELAB with its map logic and entities,
without a Unity crate, and answer what to do about lighting.

**Route.** Runtime loader rather than a pallet: a pallet is packed by the Unity
Asset Warehouse and a level crate is a Unity scene, so avoiding Unity means
building the level in the live scene from code. This phase builds and verifies
the engine-agnostic half of that (BSP, textures, lightmaps) and settles the
lighting choice with measurements.

**Built.**

- BSP v30 reader (`hl1bsp/bsp.py`), including embedded miptex and entities.
- WAD3 reader/writer (`hl1bsp/wad3.py`), driven by the worldspawn `wad` list.
- Face to triangle conversion with texture and lightmap UVs (`hl1bsp/mesh.py`).
- Lightmap atlas packing (`hl1bsp/lighting.py`).
- Software rasteriser and preview CLI (`hl1bsp/raster.py`, `hl1bsp/preview.py`).

**Verified.**

- Real Valve BSP v30 (`c1a0.bsp`, 2,546,336 bytes): 3,695 faces, 164 embedded
  textures, 129 used by faces.
- Lightmap block sizes match the face `lightofs` layout for 3,695 / 3,695 faces;
  the sum equals the lighting lump length exactly (376,230 bytes).
- The extents formula is cross-checked against an independent implementation
  (`tools/engine_extents.py`); both disagree on the same single face, which the
  loader reconciles from the file's own block size.
- WAD3 round trip is pixel-exact (`tests/test_wad3.py`).
- Rendered previews show correctly placed, upright textures and plausible baked
  lighting.

**Decision.** Lightmap atlas + UV2 with a small unlit shader: 0.79 MB against
41 MB for a per-face-rect bake and 109 MB for a naive bake. Details and numbers
in `docs/LIGHTING.md`.

**Next.**

1. Port the loader to a MelonLoader mod (C#), reading the user's own BSP and
   WAD files.
2. Emit a Unity mesh with UV2 and an unlit two-texture material; add a
   MeshCollider from the BSP triangles.
3. Map entities to BONELAB equivalents: `func_button` to a MarrowSDK fixture,
   `func_ladder` to a climbable, `trigger_changelevel` to a reload.
4. Then map logic: the GoldSrc I/O graph (`target`/`targetname`,
   `multi_manager`) has no BONELAB equivalent and needs its own layer.
