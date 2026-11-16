# Lighting a ported GoldSrc map inside BONELAB

Measured on a real GoldSrc BSP v30 (`c1a0.bsp`, Half-Life, 2,546,336 bytes).
Nothing here is a guess: every number comes from `tools/measure_memory.py`,
`tools/check_lightmap.py` and `tools/engine_extents.py` run against that file.

## What the map actually contains

| Quantity | Value |
|---|---|
| Faces | 3,695 |
| Lightmap lump | 376,230 bytes |
| Lightmap blocks (styles x luxels x 3) | 376,230 bytes, exact match |
| Faces with a lightmap | 3,695 (100%) |
| Total luxels (style 0) | 105,519 |
| Light styles | 3,042 faces with one, 653 with two |
| Distinct textures used by faces | 129 |
| Source texture memory | 2.72 MB |

The lightmap block size derived from each face's texture extents matches the
block size implied by the face's `lightofs` for 3,695 / 3,695 faces. The one
face that disagrees on raw extents is resolved from the file's own block size
(`hl1bsp.mesh.build_meshes`), so the extraction is byte-exact rather than
approximately correct.

## The three ways to carry that lighting into Unity

**1. Lightmap atlas + a second UV channel.** Pack every face's lightmap into
one texture and store per-vertex lightmap UVs.

- Cost: **0.79 MB** (512 x 512 x 3). 105,519 luxels need 0.79 MB packed; a
  2048 atlas would waste 12.6 MB.
- Fidelity: exact, per-luxel. This is what the original engine does.
- Price: the material must sample a second texture with UV2. A ~15-line
  ShaderLab unlit shader does it. No UV2 support in a stock material.

**2. Bake the lightmap into the diffuse texture.** No second UV channel, no
custom shader, works with any material.

- Naive (one full copy of the source texture per face): **109.33 MB**.
- Per-face texture rect instead of the whole source texture: **41.47 MB**.
- Both are 52x to 138x the atlas, and the bake has to be redone for every map.
- Fidelity: equal to the atlas as long as the texture resolution is at least
  the lightmap resolution (HL1 is ~1 texel per world unit, 16 world units per
  luxel, so a 256 px texture covers 256 units = 16 luxels 1:1). It degrades on
  faces whose texture rect is smaller than its luxel count.

**3. Vertex colours.** Average each face's lightmap into its vertices.

- Cost: free.
- Fidelity: visibly flatter. Every face here has at least a 2x2 luxel
  lightmap, so even the smallest faces would lose their gradient, and the
  653 faces carrying two light styles would lose the animated one entirely.

## Recommendation

Use **option 1, the lightmap atlas**, with an unlit shader that multiplies
`_MainTex` by `_LightmapTex` using UV2. It is 0.79 MB against 41 MB, it is the
same data the original game samples, and the shader is small and testable in
isolation. Keep the baked variant as the fallback only if BONELAB's material
system refuses a second texture; pay the 41 MB then, not the 109 MB, by baking
per-face rects rather than whole textures.

Do not use vertex colours for anything other than a distant LOD.

## What this POC does not yet prove

- It renders with a software rasteriser written for this purpose, not inside
  Unity. Geometry, texture placement and lightmap alignment are confirmed by
  the checks above and by the rendered previews; the Unity-side material,
  UV2 handling and collision mesh are the next step.
- Only one map (`c1a0`) is covered. The extents formula is cross-checked
  against an independent implementation in `tools/engine_extents.py`, which
  agrees on 3,694 / 3,695 faces and disagrees on the same single face this
  code reconciles from the file.
- Animated textures (`+`/`~`/`{` prefixed), sky faces and `TEX_SPECIAL` are
  parsed but not yet given BONELAB behaviour.
