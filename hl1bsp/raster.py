"""Minimal software rasteriser used to eyeball lighting without a GPU."""

from __future__ import annotations

import numpy as np


class Camera:
    def __init__(self, eye, target, up=(0.0, 0.0, 1.0), fov=75.0, width=900, height=600):
        self.eye = np.array(eye, dtype=np.float64)
        fwd = np.array(target, dtype=np.float64) - self.eye
        fwd = fwd / np.linalg.norm(fwd)
        up = np.array(up, dtype=np.float64)
        right = np.cross(fwd, up)
        right = right / np.linalg.norm(right)
        up2 = np.cross(right, fwd)
        self.rot = np.stack([right, up2, fwd])
        self.f = (height / 2.0) / np.tan(np.radians(fov) / 2.0)
        self.cx = width / 2.0
        self.cy = height / 2.0


def _sample(tex: np.ndarray, u: np.ndarray, v: np.ndarray) -> np.ndarray:
    h, w = tex.shape[:2]
    x = np.mod(u, 1.0) * w
    y = np.mod(v, 1.0) * h
    xi = np.clip(x.astype(np.int64), 0, w - 1)
    yi = np.clip(y.astype(np.int64), 0, h - 1)
    return tex[yi, xi]


def _tri(img, zbuf, pts2d, depth, uv, lmuv, vcol, mode, tex, atlas, rect, flip_v):
    xs = pts2d[:, 0]
    ys = pts2d[:, 1]
    x0 = max(int(np.floor(xs.min())), 0)
    x1 = min(int(np.ceil(xs.max())) + 1, img.shape[1])
    y0 = max(int(np.floor(ys.min())), 0)
    y1 = min(int(np.ceil(ys.max())) + 1, img.shape[0])
    if x0 >= x1 or y0 >= y1:
        return

    ax, ay = xs[0], ys[0]
    bx, by = xs[1], ys[1]
    cx, cy = xs[2], ys[2]
    denom = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(denom) < 1e-12:
        return

    px, py = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
    w0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / denom
    w1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / denom
    w2 = 1.0 - w0 - w1
    inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
    if not inside.any():
        return

    z = w0 * depth[0] + w1 * depth[1] + w2 * depth[2]
    sub = zbuf[y0:y1, x0:x1]
    vis = inside & (z < sub)
    if not vis.any():
        return

    u = w0 * uv[0, 0] + w1 * uv[1, 0] + w2 * uv[2, 0]
    v = w0 * uv[0, 1] + w1 * uv[1, 1] + w2 * uv[2, 1]
    col = _sample(tex, u, v).astype(np.float64)

    if mode == "lightmap" and rect is not None:
        lu = w0 * lmuv[0, 0] + w1 * lmuv[1, 0] + w2 * lmuv[2, 0]
        lv = w0 * lmuv[0, 1] + w1 * lmuv[1, 1] + w2 * lmuv[2, 1]
        x, y, w, h = rect
        au = (x + np.clip(lu, 0, 1) * w) / atlas.shape[1]
        av = (y + np.clip(lv, 0, 1) * h) / atlas.shape[0]
        lm = _sample(atlas, au, av).astype(np.float64) / 255.0
        col = col * lm
    elif mode == "vertex":
        lc = w0[..., None] * vcol[0] + w1[..., None] * vcol[1] + w2[..., None] * vcol[2]
        col = col * lc

    sub[vis] = z[vis]
    img[y0:y1, x0:x1][vis] = col[vis]


def render(faces, textures, mode, atlas, rects, cam, width=900, height=600, flip_v=False):
    img = np.zeros((height, width, 3), dtype=np.float64)
    img[:] = (12, 14, 20)
    zbuf = np.full((height, width), np.inf)

    for f in faces:
        tex = textures.get(f.texture.lower())
        if tex is None:
            tex = np.full((8, 8, 3), 90, dtype=np.uint8)
        p = f.positions
        cam_p = (p - cam.eye) @ cam.rot.T
        if (cam_p[:, 2] < 0.5).any():
            continue
        sx = cam.cx + cam.f * cam_p[:, 0] / cam_p[:, 2]
        sy = cam.cy - cam.f * cam_p[:, 1] / cam_p[:, 2]
        pts2d = np.stack([sx, sy], axis=1)
        n = len(p)
        rect = rects.get(id(f))
        vcol = None
        if mode == "vertex":
            from .lighting import vertex_light

            vcol = vertex_light(f)
        for k in range(1, n - 1):
            idx = (0, k, k + 1)
            _tri(
                img,
                zbuf,
                pts2d[list(idx)],
                cam_p[list(idx), 2],
                f.tex_uv[list(idx)],
                f.lm_uv[list(idx)],
                vcol[list(idx)] if vcol is not None else None,
                mode,
                tex,
                atlas,
                rect,
                flip_v,
            )
    return np.clip(img, 0, 255).astype(np.uint8)
