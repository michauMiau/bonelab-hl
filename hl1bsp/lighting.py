"""Lighting strategies: lightmap atlas, bake-into-texture, vertex colours."""

from __future__ import annotations

import numpy as np

from .mesh import FaceMesh


def pack_rects(sizes: list, atlas_size: int) -> list | None:
    order = sorted(range(len(sizes)), key=lambda i: -sizes[i][1])
    placed = [None] * len(sizes)
    x = y = row_h = 0
    for i in order:
        w, h = sizes[i]
        if x + w > atlas_size:
            x = 0
            y += row_h
            row_h = 0
        if y + h > atlas_size:
            return None
        placed[i] = (x, y)
        x += w
        row_h = max(row_h, h)
    return placed


def lightmap_atlas(faces: list, atlas_size: int = 0) -> tuple:
    """Pack every face's lightmap into one texture. Returns (pixels, rects)."""
    lit = [i for i, f in enumerate(faces) if f.lm_samples is not None]
    sizes = [faces[i].lm_dims for i in lit]
    total = sum(w * h for w, h in sizes)
    candidates = (
        [atlas_size]
        if atlas_size
        else []
    ) + [512, 1024, 2048, 4096, 8192]
    for size in candidates:
        if size * size < total:
            continue
        rects = pack_rects(sizes, size)
        if rects is None:
            continue
        pixels = np.zeros((size, size, 3), dtype=np.uint8)
        placed = {}
        for k, i in enumerate(lit):
            f = faces[i]
            x, y = rects[k]
            w, h = f.lm_dims
            pixels[y : y + h, x : x + w] = f.lm_samples.astype(np.uint8)
            placed[id(f)] = (x, y, w, h)
        return pixels, placed
    raise ValueError("atlas overflow")


def baked_cost(faces: list) -> int:
    """Bytes if every face got its own lightmapped copy of its source texture."""
    return sum(f.tex_width * f.tex_height * 3 for f in faces)


def vertex_light(f: FaceMesh) -> np.ndarray:
    if f.lm_samples is None:
        return np.ones((len(f.positions), 3))
    lum = f.lm_samples.mean(axis=(0, 1)) / 255.0
    return np.tile(lum, (len(f.positions), 1))
