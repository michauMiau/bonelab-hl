# hl1mod

> **Status: works, but not correctly, and unfinished.** Maps load and build
> geometry in BONELAB, but texture/UV handling still has visible problems
> (stretched/smeared textures, black sky in some cases). No engine or
> physics port — this is geometry + baked lightmaps only. A Black Mesa VR
> port exists and is closer to the goal; this repo is the unfinished attempt
> at the same idea with more detail.

Loads GoldSrc BSP v30 maps into BONELAB at runtime, from the map's own geometry,
textures and baked lightmaps.

Two halves live here:

- `hl1bsp/` - the original Python loader, used to settle the format questions
  (lightmap extents, memory cost of each lighting carry, previews). Plain
  Python, no Unity dependency.
- `mod/` - the C# MelonLoader mod that actually runs in the game.

## Install

1. MelonLoader 0.7.3 in the BONELAB install (the release zip, plus BoneLib in
   `Mods/` if you want the menu).
2. `HL1MapLoader.dll` into `<game>/Mods/`.
3. Your own `.bsp` files into `<game>/UserData/HL1MapLoader/maps/`.

`UserData/HL1MapLoader/maps/` is the only place the mod looks. Every `*.bsp`
there gets an entry in a BoneLib menu page named **HL1 Maps**; at startup the
first one alphabetically is loaded, the rest you pick from that menu.

The maps must be your own copies out of a game you own (Half-Life, Blue Shift,
Opposing Force). The loader reads the BSP only - it does not create or ship
levels.

## Where things show up

`MelonLoader/Latest.log`. The loader logs one block per map:

```
loaded 3695 faces, 3282 static + 413 moving, 3695 meshes, 9855 triangles,
17245 vertices, 15 atlas pages, 13664382 px, bounds (70.00, 20.90, 56.08), 1222 ms
entities: 252 total, 32 classnames
io graph: 123 named, 106 edges, 11 dangling
trigger volumes: 12
moving entities: 14
BoneMenu: 1 maps listed under "HL1 Maps"
```

### Debug hook

Create `<game>/UserData/HL1MapLoader/debug_fire` containing either a classname
or a targetname. At load the mod fires it through the I/O dispatcher and logs
the whole chain. Delete the file to go back to normal play.

```
$ echo doorbars > UserData/HL1MapLoader/debug_fire
[HL1_Map_Loader] [6] func_door[doors]
[HL1_Map_Loader]     door doors x2 -> open
```

## What it does today

- BSP v30: geometry, embedded miptex, entities, all 15 lumps.
- Lighting: each face's texture rect multiplied by its lightmap, packed into
  atlas pages, `Unlit/Texture`. 41.5 MB for c1a0.
- Collision: `MeshCollider` on the static mesh.
- Brush entities that move (`func_door`, `func_door_rotating`, `func_plat`,
  `func_rotating`, `func_pushable`, `func_button`) get their own mesh and baked
  page, so doors slide and rotating doors turn.
- Triggers from the BSP models, tested against the player head.
- GoldSrc I/O graph: `target`/`targetname`/`targetN`, `multi_manager`,
  `trigger_relay`, delay queue.
- `trigger_changelevel` loads the target map.

## What it does not do

- **No characters.** Bonelab NPCs are puppet rigs with `HumanBodyBones`;
  Half-Life NPCs are sprite MDLs. `scripted_sequence` and `monster_*` have
  nothing to animate. See `docs/AI_PORT.md`.
- **No audio.** `ambient_generic` and `scripted_sentence` have no assets behind
  them.
- **Triggers are AABBs** of the brush bounds, not the brush hull, and fire on
  the player's head position rather than a real overlap.
- **Buttons do not physically press**; `func_plat` and `func_rotating` have no
  instance in c1a0 to check against.

## The Python half

```sh
python3 -m unittest discover -s tests          # needs data/c1a0.bsp
sh tools/fetch_test_data.sh                    # fetch that test map
python3 -m hl1bsp.preview data/c1a0.bsp -o out
python3 tools/check_lightmap.py data/c1a0.bsp   # byte-exact lightmap blocks
python3 tools/measure_memory.py data/c1a0.bsp   # atlas vs baked cost
python3 tools/engine_extents.py data/c1a0.bsp   # independent extents formula
```

`out/` gets `albedo.png`, `lightmap.png`, `vertex.png` and `lightmap_atlas.png`.
`data/` is gitignored; the test map is fetched by `tools/fetch_test_data.sh`.

## Verified where

Everything above was run in BONELAB under Wine and read out of
`MelonLoader/Latest.log`. The game dies on a page fault before the player rig
exists in that environment, so rendering, lighting and scale have **not** been
seen by the author - only their numbers. `docs/` and `MODLOG.md` record what was
measured and what was inferred.
