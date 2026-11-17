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

## Phase 2 - the MelonLoader mod

**Goal.** Run the loader inside BONELAB: read a BSP at runtime and build the
level in the live scene.

**Environment (measured 2026-11-17).**

- BONELAB PC (Meta store app 5088709007839657, PCBinary 8284525864924606),
  Patch 6 build 1.744.58126, 8,390 files / 11.65 GB, unpacked to
  `/home/truenas_admin/bonelab/BONELAB`.
- MelonLoader 0.7.3 installed by extracting the release zip; BoneLib 3.2.2 in
  `Mods/`. The installer source (`MLManager.InstallAsync`) confirms that is all
  it does, plus the four user directories.
- `MelonLoader/Il2CppAssemblies` (164 DLLs, 37 MB) are NOT in the release zip
  and the installer does not create them. The first game launch produces them;
  running the game under Wine with `WINEDLLOVERRIDES="version=n,b"` booted the
  loader, generated them and loaded BoneLib and a test mod
  (`[HL1_Map_Loader] HL1 map loader initialized`). The game itself then dies on
  a page fault, which is expected without a GPU.
- .NET SDK 6.0.428 at `/home/truenas_admin/.dotnet`.

**Built.**

- `mod/Bsp/` - the BSP v30 parser in C#: header, all 15 lumps, planes, vertexes,
  edges, surfedges, texinfo, faces, models, embedded miptex, entities; face
  meshes with texture and lightmap UVs, lightmap size reconciliation against the
  lighting lump, atlas packing.
- `tools/verify/` - harness that runs the parser over `data/c1a0.bsp` and asserts
  the numbers the Python loader produced.

**Verified.** `tools/verify` on c1a0.bsp: ALL PASS - 3,695 faces, 5,203 vertexes,
164 miptexes, 252 entities, lightmap bytes 376,230 equal to the lump, 0 block
mismatches / 3,695, 0 unresolved textures, 0 out-of-range lightmap UVs, 512x512
atlas. The harness caught one struct bug on the way: `dface_t.side` and
`dface_t.texinfo` are 16-bit, not 8/32.
