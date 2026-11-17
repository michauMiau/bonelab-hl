# HL1 Map Loader - mod log

## Phase 1 - BSP v30 parser in C#

Port of the Python loader (`hl1-maploader/hl1bsp`). Header, all 15 lumps,
planes, vertexes, edges, surfedges, texinfo, faces, models, embedded miptex,
entities; face meshes with texture and lightmap UVs, lightmap size
reconciliation against the lighting lump, atlas packing.

Verified by `tools/verify` on `data/c1a0.bsp`: 3695 faces, 5203 vertexes,
164 miptexes, 252 entities, lightmap bytes 376230 equal to the lump, 0 block
mismatches, 0 unresolved textures, 512x512 atlas. The harness caught a struct
bug: `dface_t.side` and `dface_t.texinfo` are 16-bit, not 8/32.

## Phase 2 - emit the map into BONELAB

**Lighting decision, measured.** The build ships only `Unlit/Texture`,
`VertexLit`, `Standard`, `Sprites/Default`, `UI/Default` and `Hidden/*`.
`Shader.Find` returns null for every `Legacy Shaders/Lightmapped/*` and every
`Universal Render Pipeline/*` name, and `_LightMap` appears nowhere in
`BONELAB_Oculus_Windows64_Data`. The lightmap atlas + UV2 route needs a
two-texture shader, which cannot be built without the Unity editor, so the
baked route is used: each face's texture rect multiplied by its lightmap,
packed into atlas pages.

**Built.** `mod/Unity/BakedAtlas.cs` bakes and packs; `mod/Unity/MapBuilder.cs`
builds one mesh per page (axis conversion Z-up to Y-up, scale 0.0254, winding
fixed against the plane normal, normals from the plane), a material per page
with `Unlit/Texture`, and a `MeshCollider`. `mod/Unity/Entry.cs` finds
`UserData/HL1MapLoader/maps/*.bsp` on scene load.

**Verified in the game** (BONELAB Patch 6 under Wine, `version=n,b`):

```
loaded 3695 faces, 3695 meshes, 9855 triangles, 17245 vertices,
16 atlas pages, 13845824 px, bounds (70.00, 20.90, 56.08), 1158 ms
```

- 9855 triangles equals `sum(numedges - 2)` over the BSP faces.
- 17245 vertices equals the surfedges lump count.
- 13845824 px at 3 bytes = 41.5 MB, matching the bake measurement.
- No errors or exceptions in the loader log.

**Not done yet.** Entity mapping (`func_button`, `func_ladder`,
`trigger_changelevel`) and the GoldSrc I/O graph (`target`/`targetname`,
`multi_manager`), which has no BONELAB equivalent.

## Phase 3 - entities

**Built.** `mod/Unity/EntityPlacer.cs` classifies every entity by `classname`,
reports the counts, places `info_player_start` (axis conversion plus the HL1
yaw to a Unity rotation, then `Player.RigManager.TeleportEvent`) and reads
`trigger_changelevel` for the target map. Runs on the first `OnLateUpdate`
after the map is built.

**Verified in the game** on c1a0.bsp:

```
entities: 252 total, 32 classnames
info_player_start at unity (12.29, -5.18, -8.08) yaw 180
trigger_changelevel map=c0a0e
trigger_changelevel map=c1a0d
```

- 484 * 0.0254 = 12.29 and -204 * 0.0254 = -5.18, so the origin conversion is
  right; the class counts match an independent Python pass over the same BSP.
- `RigManager` is still null when the loader runs, so the teleport is recorded
  but not applied. The game dies before the player rig exists, which is
  expected without a GPU; on a real machine the rig is there.
- `trigger_changelevel` carries `map=c0a0e` and `map=c1a0d` in c1a0.

**Gap, deliberately.** Behaviour for `func_door`, `func_button`,
`func_breakable`, `func_door_rotating`, `func_pushable`, `multi_manager` and
the `scripted_*`/`monster_*` entities is not implemented: it needs the GoldSrc
I/O graph (`target`/`targetname`), which has no BONELAB equivalent. That is the
next phase. `func_ladder` does not appear in c1a0, so the ladder path is
untested.
