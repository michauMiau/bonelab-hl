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

## Phase 4a - trigger volumes

**Why not a MonoBehaviour.** The first attempt added a managed `TriggerVolume`
MonoBehaviour with `OnTriggerEnter`. Il2CppInterop refuses: adding a managed
component to an il2cpp GameObject throws
`TypeInitializationException` in `MethodInfoStoreGeneric_AddComponent`. So the
volumes are plain C# objects and the entry mod polls them.

**Built.** `TriggerVolume` holds classname, `target`, `landmark`, `map` and the
world `Bounds` of the entity's BSP model. `TriggerBuilder.Build` walks the
`trigger_*` entities, resolves `model=*N` against the model lump, builds that
model's mesh and takes its bounds. `Entry.OnUpdate` tests the player head
position against each unfired volume and fires it; `trigger_changelevel` loads
`UserData/HL1MapLoader/maps/<map>.bsp`.

**Verified on c1a0.bsp:** 12 volumes, with the bounds in metres:

```
trigger_once         model=*4  bounds=(0.41, 1.63, 2.74)
trigger_once         model=*21 bounds=(1.22, 4.98, 5.08)
trigger_multiple     model=*22 bounds=(1.02, 4.01, 3.25)
trigger_changelevel  model=*12 bounds=(0.30, 0.05, 0.61)
trigger_changelevel  model=*29 bounds=(0.25, 6.35, 5.59)
trigger volumes: 12
```

c1a0 has 15 `trigger_*` entities; the three without a `model` key
(`trigger_auto`, `trigger_relay`) are logic-only and are correctly skipped.

**Approximation, stated.** The volumes are tested as their axis-aligned bounds,
not as the brush hull, and the firing test is the player's head position rather
than a real collider overlap. Both are good enough to drive the I/O graph; they
are not a physics-accurate trigger.

## Phase 4b - the GoldSrc I/O graph, parser

**Built.** `mod/Bsp/IoGraph.cs` reads `targetname` into a name index, collects
each entity's `target` plus its `target1..N` keys (a `multi_manager` fires a
list of names), and builds edges plus a dangling list. `EntityPlacer` logs the
summary and the edges whose source is a `func_*`, `trigger_*` or `multi_*`.

**Verified on c1a0.bsp:**

```
io graph: 123 named, 57 edges, 3 dangling
  dangling target: pond1
  dangling target: entry_light
  func_button[] -> buzzerlightsonmm
  func_button[] -> introroomgizmomm
  func_button[] -> office1mm
  trigger_relay[officerelay] -> office1
  trigger_auto[] -> argument_mm
```

`pond1` and `entry_light` are genuinely absent from c1a0, so the dangling check
is not a parser artefact. The edges are the real ones: a button fires a
multi_manager, a relay fires a door, `trigger_auto` fires a manager.

**Bug found by the numbers.** The first pass counted 180 edges because
`targetname` also starts with `target` and was taken as a target, giving every
named entity a self edge. Excluding it drops the count to the real 57.

**Not done.** Nothing fires yet: the graph is read and logged, but there is no
dispatcher turning an edge into behaviour (a door opening on a button press).
That is the remaining work.

## Phase 4b-2 - the dispatcher

**Built.** `mod/Unity/Dispatcher.cs`. A fired entity schedules its targets;
`Apply` switches on classname: `multi_manager` re-schedules every key that is
not metadata (the key is the target name, the value is the delay), `trigger_relay`
chains, doors/buttons/sounds/sequences log what they would do, and anything
else forwards its own targets. A depth cap of 16 and a per-name de-dupe stop
loops. `TriggerVolume` now carries its entity index so a fired trigger reaches
its source node.

**Verified on c1a0.bsp** by firing a `func_button` through a debug hook (a file
named `debug_fire` in `UserData/HL1MapLoader`, because headless there is no
player to walk into a trigger):

```
debug fired func_button[] -> buzzerlightsonmm
  [1] multi_manager[buzzerlightsonmm]
  white does not exist, edge dropped
  [2] env_render[entry_light_toggle]
  entry_light does not exist, edge dropped
  [3] scripted_sequence[introroomleanersci1]
    sequence introroomleanersci1 would run (needs rigged characters)
  [4] scripted_sentence[buzzerscispeak]
  [5] ambient_generic[red]
    sound red would play (no audio asset yet)
  4 actions still waiting on their delay
```

The dangling drops are the same `white` / `entry_light` names the graph pass
reported, so the two agree.

**Two bugs the run exposed.** `multi_manager` keys are the target names
themselves with the delay as the value - not `target1..N` keys - so the graph
first counted 106 edges with no multi_manager output at all, and the dispatcher
then read the value as the target. Both fixed; the graph is 123 named / 106
edges / 11 dangling.

**Still stubs, on purpose.** Doors and buttons report that they would move,
because their brushes are baked into the static atlas pages and cannot be
animated; giving them their own meshes is the next piece of work. Sound and
scripted sequences have no assets behind them.

## Phase 4c - moving brushes

**The problem.** Doors, buttons and rotating brushes were baked into the static
atlas pages, so they could not move. The fix is architectural: brush entities
that can move get their own GameObject and their own baked page, and their
faces are left out of the static bake.

**Built.** `MovingEntity` + `MovingEntityBuilder`. `Collect` finds the model
indices of `func_door`, `func_door_rotating`, `func_plat`, `func_rotating`,
`func_pushable` and `func_button`. `Entry` bakes the remaining faces into the
static pages and builds one object per moving entity from the same
`BakedAtlasBuilder` + `MapBuilder.BuildMesh` path, so a moving brush carries its
own lightmap. `FaceMesh.ModelIndex` was added to know which model a face came
from. Travel comes from the brush size projected on `movedir`; speed from the
entity's `speed`. `Entry.AnimateMoving` eases each one between its closed and
open position.

**Verified on c1a0.bsp:**

```
moving entities: 14
loaded 3695 faces, 3282 static + 413 moving, 3695 meshes, 9855 triangles,
17245 vertices, 15 atlas pages, 13664382 px, bounds (70.00, 20.90, 56.08), 1207 ms
```

and firing whatever targets `doorbars`:

```
[6] func_door[doors]        door doors x2 -> open
[7] func_door[doorbars]     door doorbars x4 -> open
[8] func_door_rotating[doorwheels]  door doorwheels x4 -> open
```

**Bug the run exposed.** Several brushes in c1a0 share one targetname on purpose
so a single trigger opens them all, and the first version keyed the moving
entities by name so only the last brush moved. The dictionary is now keyed to a
list, and the dispatcher toggles every brush with that name.

**Still open.** `func_door_rotating` currently slides like a door instead of
rotating, and the buttons have no physical press. `func_plat` and `func_rotating`
have no HL1 map instance in c1a0 to check against.

## Phase 4d - spawn retry and rotating doors

**Spawn.** The teleport was applied once, at a moment when `RigManager` and
`Player.Head` do not exist yet, so it never landed. `info_player_start` now
stores a pending spawn and `Entry.OnUpdate` retries `TryApplySpawn` every frame
until the rig exists. Headless it still logs
`waiting for the player rig before applying the spawn`, which is the expected
path; on a real machine the rig is there.

**Rotating doors.** `func_door_rotating` was sliding like a door. It now lerps
`localRotation` between identity and `Quaternion.Euler(0, 180 - distance, 0)`
using the same `T` as the sliding doors, with `distance` from the entity
(default 90). Verified on c1a0: `door doorwheels x4 -> open` with no errors.

**Still open.** Buttons have no physical press, and `func_plat` /
`func_rotating` have no instance in c1a0 to check against.

## Phase 5 - level menu

**Built.** `mod/Unity/LevelMenu.cs` lists every `*.bsp` in
`UserData/HL1MapLoader/maps` as a `BoneMenu` page named `HL1 Maps`, one
`FunctionElement` per map, each calling back into `Entry.LoadMap`. Built on
scene load, guarded so a menu failure cannot break the map load.

**Verified:** `BoneMenu: 1 maps listed under "HL1 Maps"`, no errors.

**Trap worth recording.** `Page.Root` collides with the mod's own
`HL1MapLoader.Unity.Page` (an atlas page), so `Page` inside the
`HL1MapLoader.Unity` namespace resolves to the wrong type and the build fails
with `'Page' does not contain a definition for 'Root'`. It has to be
`BoneLib.BoneMenu.Page.Root`. `Root` is a public getter with a private setter.

## Phase 6 - Valve layout, miptex indices, real-run fixes

**The real run said three things.** `10482 faces` became `1251 meshes` (9231
dropped); the map was built twice, once in a loading scene and again after the
scene change; and `waiting for the player rig` printed every frame, ~1000 lines.

**Bug found by reading the parser.** `ParseMiptexes` did `continue` on any entry
whose offset, size or palette looked wrong, so those entries were *missing from
the list* while `texinfo.miptex` still indexed them - every texture after the
first bad entry was shifted. c1a0 has no bad entries, which is why the harness
never caught it; a map with one does loses most of its faces. Invalid entries are
now placeholders, so indices stay aligned, and both the declared and the
placeholder counts are exposed.

**Also fixed.** `Texture2D` was `RGB24` while it was filled with
`SetPixels32(Color32[])`, a format mismatch - now `RGBA32`. The rig wait logs
once. The BoneMenu page was added twice (once by `createLink`, once by the
explicit `CreatePageLink`). Scene names are logged, and `*loading*` scenes are
skipped. Every reason a face is dropped is counted:
`faces built N, dropped: model range X, texinfo Y, miptex Z, degenerate W`.

**Valve layout.** `config.txt` takes `game_dir`, the Half-Life install root (the
directory containing `valve`). Maps come from `<game_dir>/valve/maps`, WADs from
`<game_dir>/valve`. Without it the old `UserData/HL1MapLoader` layout is used.
`/`-separated paths are also tried as `Z:\...`, because the game is Windows.

**WAD3 reader.** `mod/Bsp/Wad3.cs`, ported from `hl1bsp/wad3.py`, with the
miptex header, mip chain and palette. Loads each `*.wad` and logs its texture
count; verified against a synthetic two-texture WAD.

## Phase 7 - WAD-backed textures (the real cause of the missing level)

**The user sent `boot_camp.bsp`. It is not a broken map.** Its texture lump is
129 entries of exactly 40 bytes - name, width, height and four zero mip offsets -
with **no pixel data at all**. The pixels live in `halflife.wad`, `decals.wad`
and `liquids.wad`, which is what the worldspawn `wad` keyvalue lists. The
engine resolves those textures **by name**.

So the chain is: `texinfo.miptex` -> name out of the lump -> pixels out of the
WAD. Neither half was implemented, and the two bugs that followed explain the
whole report:

- the old `ParseMiptexes` did `continue` on entries with no pixel data, so the
  100 external entries vanished and every later index shifted. 10482 faces
  became 1251 meshes.
- placeholders introduced to fix that kept no name, so `BakeInto` divided by
  `tex.Height == 0` and the load died with `DivideByZeroException`.

**Fix.** Entries with no pixels are kept as *external* (name and size preserved,
no indices), `BspFile.WadTextures` holds the WAD textures by name, and
`BspFile.Resolve` returns the WAD copy for an external entry. `BakedAtlasBuilder`
resolves before baking and counts anything still unresolvable; `BakeInto`
returns early on a zero-size texture.

**Verified on `boot_camp.bsp`** with a synthetic WAD carrying the same 129 names
and sizes:

```
wad halflife.wad: 129 textures
miptex lump: 129 declared 129, external 100, placeholders 0
mesh stats: faces built 10482, dropped: model range 0, texinfo 0, miptex 0, degenerate 0
bake: 0 faces had no texture
loaded 10482 faces, 10446 static + 36 moving, 10482 meshes, 26395 triangles,
46087 vertices, 63 atlas pages, 56591822 px, bounds (142.65, 55.27, 122.73), 4164 ms
```

**Cost, stated.** 63 pages of 1024x1024 RGBA is about 264 MB of texture memory
for one map, and the bake took 4.2 s. A map this size wants smaller pages or a
texture budget; neither is implemented.

## Phase 8 - the UV shift, or why nothing had textures

**Symptom.** Every run reported a correct bake (`page mean 37`, `0 faces had no
texture`) and a correct load, while the player saw invisible colliders in a
void. No error anywhere.

**Cause.** `PageRect` was created as
`{ MeshIndex, X, Y, Width, Height }` and `TexX`/`TexY` were **never assigned**, so
they were 0. `BuildMesh` computes
`u = (r.X + (m.S[i] - r.TexX)) / page.Size`, and the rect's texture origin is
`floor(Min S)` - which is often negative or large, because GoldSrc wraps UVs.
Dropping it shifted every coordinate: the mesh's UV range came out as
**-1.579/-0.891 .. 2.132/1.080**. With `Clamp` the surface then sampled edge
texels everywhere, so the atlas never showed.

**Fix.** One line: `TexX = rx, TexY = ry` on the rect. UV range is now
`0.000/0.000 .. 0.969/0.894`.

**Verified.** The atlas is dumped to `UserData/HL1MapLoader/atlas/page_0.png`
when `dump_atlas = true`, and read back: it is recognisable Half-Life material
- grates, panelled walls, diamond plate. Also changed: the atlas texture is
created **without a mip chain** (`Texture2D(..., mipChain: false)`) and the
shader name plus the mesh UV range are logged, so this class of failure is
visible in the log instead of silent.

**Not a separate bug.** The WAD texture resolution from Phase 7 was real and is
still needed; this was a second, independent defect on top of it.

## Phase 9 - render-state reporting, gamma/gain

**Added, because guessing had failed twice.** `render state: N renderers (M
enabled), camera at C, map centre B size S, camera inside map: yes/no` - one line
that separates "the geometry is not there", "it is there but not where the player
stands" and "it is there and enabled". On c1a0 headless:
`37 renderers (37 enabled), camera at (0,0,0), map centre (-14.07, 2.55, 4.88)`.

**Gamma and gain.** The bake multiplies the texture by the lightmap in 8-bit,
which double-darkens: the page mean is 37/255. `gamma` (default 1 = off) raises
the lightmap to `1/gamma` before multiplying, which is the gamma-correct form;
`gain` (default 1) scales it. Both are LUTs over the 256 lightmap values, so the
bake cost does not change.

## Phase 10 - URP

**Found by looking at the assemblies, not by guessing.** Bonelab ships
`Unity.RenderPipelines.Universal.Runtime.dll` - it renders through **URP**. A
material built on the built-in `Unlit/Texture` is not a URP shader, which is why
the map could have a correct mesh, a correct baked atlas, correct UVs, an enabled
renderer and still not appear.

`FindShader()` now tries `Universal Render Pipeline/Unlit`, then
`Universal Render Pipeline/Lit`, then `Unlit/Texture`, and finally falls back to
whatever shader an existing scene renderer uses. The chosen name is logged.

**Caveat recorded honestly.** In the headless Wine environment none of the URP
shaders are loaded, so the local run still logs `Unlit/Texture`; the headless
harness cannot confirm this fix. It needs a real run.

## Phase 11 - the shader, found on the Windows box

**Method that worked.** Copied the whole Bonelab install to the Windows box
(`D:\BONELAB`, 11 869 374 590 bytes / 8950 files, matching the container exactly),
ran it in session 1 through a scheduled task, and read
`D:\BONELAB\MelonLoader\Latest.log`. First run on native Windows still chose
`Unlit/Texture`, which disproved the simple "URP shader name" fix.

**Enumerating the loaded shaders settled it.** `Resources.FindObjectsOfTypeAll<Shader>()`
returns 52, and there is **no `Universal Render Pipeline/Lit` or `.../Unlit`**
among them - only `Hidden/Universal Render Pipeline/*`, including
`MaterialError` and `FallbackError`. URP substitutes `MaterialError` for a shader
it cannot use, which renders nothing. That is the "correct mesh, correct atlas,
enabled renderer, invisible" signature.

**Fix.** Pick `SLZ/LitMAS/LitMAS Standard` - the shader Bonelab's own content uses
- with `SLZ/Icon Billboard` and `Unlit/Texture` behind it. Log confirms
`shader SLZ/LitMAS/LitMAS Standard, uv 0.000/0.000 .. 0.969/0.894`.

**Also added:** a screen capture from session 1 to `D:\shot.png`, because the
author cannot see a VR/flat screen from the container.
