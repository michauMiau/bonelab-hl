"""Render a BSP with each lighting strategy so the result can be inspected."""

from __future__ import annotations

import argparse
import math
from pathlib import Path

import numpy as np
from PIL import Image

from .bsp import BSP
from .lighting import baked_cost, lightmap_atlas
from .mesh import build_meshes
from .raster import Camera, render


def embedded_textures(bsp: BSP) -> dict:
    out = {}
    for m in bsp.miptexes:
        rgb = np.frombuffer(m.rgb(), dtype=np.uint8).reshape(m.height, m.width, 3)
        out[m.name.lower()] = rgb
    return out


def wad_textures(paths: list) -> dict:
    from .wad3 import Wad3

    out = {}
    for p in paths:
        f = Path(p)
        if not f.exists():
            continue
        try:
            wad = Wad3.load(f)
        except ValueError:
            continue
        for name in wad.lumps:
            try:
                m = wad.miptex(name)
            except (KeyError, ValueError):
                continue
            rgb = np.frombuffer(m.rgb(), dtype=np.uint8).reshape(m.height, m.width, 3)
            out.setdefault(name.lower(), rgb)
    return out


def player_camera(bsp: BSP, height: float = 64.0, yaw_offset: float = 0.0):
    starts = [e for e in bsp.entities if e.keys.get("classname") == "info_player_start"]
    m = bsp.models[0]
    center = np.array(
        [
            (m.mins[0] + m.maxs[0]) / 2,
            (m.mins[1] + m.maxs[1]) / 2,
            (m.mins[2] + m.maxs[2]) / 2,
        ]
    )
    if starts:
        eye = np.array(starts[0].origin, dtype=np.float64)
        yaw = math.radians(float(starts[0].keys.get("angle", 0)) + yaw_offset)
        forward = np.array([math.cos(yaw), math.sin(yaw), 0.0])
        target = eye + forward * 128
    else:
        eye = center
        target = center + np.array([1.0, 0.0, 0.0])
    eye = eye + np.array([0.0, 0.0, height])
    return Camera(eye, target)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("bsp")
    ap.add_argument("-o", "--outdir", default="out")
    ap.add_argument("--wad-dir", action="append", default=[])
    ap.add_argument("--atlas-size", type=int, default=512)
    ap.add_argument("--width", type=int, default=960)
    ap.add_argument("--height", type=int, default=600)
    ap.add_argument("--mode", default="all")
    ap.add_argument("--flip-v", action="store_true")
    args = ap.parse_args()

    outdir = Path(args.outdir)
    outdir.mkdir(parents=True, exist_ok=True)

    bsp = BSP.load(args.bsp)
    faces = build_meshes(bsp)
    textures = embedded_textures(bsp)
    for d in args.wad_dir:
        textures.update(wad_textures([str(p) for p in Path(d).glob("*.wad")]))

    atlas, rects = lightmap_atlas(faces, args.atlas_size)
    Image.fromarray(atlas).save(outdir / "lightmap_atlas.png")

    cam = player_camera(bsp)
    modes = ["albedo", "lightmap", "vertex"] if args.mode == "all" else [args.mode]
    for mode in modes:
        img = render(
            faces,
            textures,
            mode,
            atlas,
            rects,
            cam,
            width=args.width,
            height=args.height,
            flip_v=args.flip_v,
        )
        Image.fromarray(img).save(outdir / f"{mode}.png")
        print(f"wrote {outdir / (mode + '.png')}")

    print(f"faces={len(faces)} textures={len(textures)}")
    print(f"atlas {args.atlas_size}x{args.atlas_size}x3 = {atlas.nbytes / 1e6:.2f} MB")
    print(f"baked per-face copies = {baked_cost(faces) / 1e6:.2f} MB")


if __name__ == "__main__":
    main()
