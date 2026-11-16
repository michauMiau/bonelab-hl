"""Turn BSP faces into renderable triangles with texture and lightmap UVs."""

from __future__ import annotations

import math
from dataclasses import dataclass, field

import numpy as np

from .bsp import BSP, LUMP_LIGHTING, TEX_SPECIAL


@dataclass
class FaceMesh:
    texture: str
    tex_width: int
    tex_height: int
    positions: np.ndarray
    tex_uv: np.ndarray
    lm_uv: np.ndarray
    lm_dims: tuple
    lm_samples: np.ndarray | None
    normal: np.ndarray
    special: bool
    lightofs: int
    numstyles: int = 1
    _st: tuple = field(default=None, repr=False)
    _lm_origin: tuple = field(default=None, repr=False)
    _axes: tuple = field(default=None, repr=False)

    @property
    def lightmap_bytes(self) -> int:
        w, h = self.lm_dims
        return w * h * 3


def _face_vertices(bsp: BSP, face) -> list:
    edges = bsp.edges
    surfedges = bsp.surfedges
    out = []
    for i in range(face.numedges):
        se = surfedges[face.firstedge + i]
        v0, v1 = edges[abs(se)]
        out.append(v0 if se >= 0 else v1)
    return out


def _newell(points: np.ndarray) -> np.ndarray:
    n = np.zeros(3)
    for i in range(len(points)):
        a = points[i]
        b = points[(i + 1) % len(points)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2])
        n[1] += (a[2] - b[2]) * (a[0] + b[0])
        n[2] += (a[0] - b[0]) * (a[1] + b[1])
    return n


def _snap_floor(x: float, eps: float = 1e-3) -> int:
    r = round(x)
    return r if abs(x - r) <= eps else math.floor(x)


def _snap_ceil(x: float, eps: float = 1e-3) -> int:
    r = round(x)
    return r if abs(x - r) <= eps else math.ceil(x)


def _lightmap_dims(s: np.ndarray, t: np.ndarray) -> tuple:
    lm_min_s = _snap_floor(float(s.min()) / 16.0)
    lm_min_t = _snap_floor(float(t.min()) / 16.0)
    lm_max_s = _snap_ceil(float(s.max()) / 16.0)
    lm_max_t = _snap_ceil(float(t.max()) / 16.0)
    return (int(lm_max_s - lm_min_s) + 1, int(lm_max_t - lm_min_t) + 1), (
        lm_min_s,
        lm_min_t,
    )


def _apply_lightmap(f: FaceMesh, lighting: bytes, dims: tuple, origin: tuple) -> None:
    w, h = dims
    f.lm_dims = dims
    f._lm_origin = origin
    s, t = f._st
    f.lm_uv = np.column_stack(
        ((s / 16.0 - origin[0] + 0.5) / w, (t / 16.0 - origin[1] + 0.5) / h)
    ).astype(np.float32)
    block = w * h * 3
    start = f.lightofs
    if 0 <= start and start + block <= len(lighting):
        raw = np.frombuffer(lighting[start : start + block], dtype=np.uint8)
        f.lm_samples = raw.reshape(h, w, 3).astype(np.float64)
    else:
        f.lm_samples = None


def _model_meshes(bsp: BSP, model_index: int) -> list:
    model = bsp.models[model_index]
    planes = bsp.planes
    texinfo = bsp.texinfo
    miptexes = bsp.miptexes
    verts = bsp.vertexes
    lighting = bsp.lump(LUMP_LIGHTING)

    out = []
    for fi in range(model.firstface, model.firstface + model.numfaces):
        face = bsp.faces[fi]
        ti = texinfo[face.texinfo]
        if not (0 <= ti.miptex < len(miptexes)):
            continue
        tex = miptexes[ti.miptex]
        idx = _face_vertices(bsp, face)
        pts = np.array([verts[i] for i in idx], dtype=np.float64)
        if len(pts) < 3:
            continue

        normal = np.array(planes[face.planenum][0], dtype=np.float64)
        if face.side:
            normal = -normal
        if np.dot(_newell(pts), normal) < 0:
            pts = pts[::-1]

        s_axis = np.array(ti.vecs[0][:3])
        t_axis = np.array(ti.vecs[1][:3])
        s = pts @ s_axis + ti.vecs[0][3]
        t = pts @ t_axis + ti.vecs[1][3]

        special = bool(ti.flags & TEX_SPECIAL)
        dims, origin = (0, 0), (0.0, 0.0)
        if face.lit and not special:
            dims, origin = _lightmap_dims(s, t)

        mesh = FaceMesh(
            texture=tex.name,
            tex_width=tex.width,
            tex_height=tex.height,
            positions=pts.astype(np.float32),
            tex_uv=np.column_stack((s / tex.width, t / tex.height)).astype(np.float32),
            lm_uv=np.zeros((len(pts), 2), dtype=np.float32),
            lm_dims=dims,
            lm_samples=None,
            normal=normal.astype(np.float32),
            special=special,
            lightofs=face.lightofs,
            numstyles=max(1, face.numstyles),
            _st=(s, t),
            _lm_origin=origin,
            _axes=(s_axis, ti.vecs[0][3], t_axis, ti.vecs[1][3]),
        )
        if dims != (0, 0):
            _apply_lightmap(mesh, lighting, dims, origin)
        out.append(mesh)
    return out


def build_meshes(bsp: BSP) -> list:
    """Build every model's meshes, then reconcile lightmap sizes with the file.

    The extent formula matches the compiler for all but a handful of faces whose
    texture coordinates sit exactly on a 16-unit luxel boundary. The lightmap
    blocks in the lighting lump are contiguous and every face has its own
    offset, so the block size is ground truth; use it to correct those faces.
    """
    faces = []
    for mi in range(len(bsp.models)):
        faces += _model_meshes(bsp, mi)

    lit = [f for f in faces if f.lm_samples is not None]
    lit.sort(key=lambda f: f.lightofs)
    lump_len = bsp.lumps[LUMP_LIGHTING][1]
    lighting = bsp.lump(LUMP_LIGHTING)
    for i, f in enumerate(lit):
        end = lit[i + 1].lightofs if i + 1 < len(lit) else lump_len
        target = (end - f.lightofs) // (f.numstyles * 3)
        w, h = f.lm_dims
        if w * h == target:
            continue
        best = None
        for dw in (-2, -1, 0, 1, 2):
            for dh in (-2, -1, 0, 1, 2):
                if dw == 0 and dh == 0:
                    continue
                cw, ch = w + dw, h + dh
                if cw > 0 and ch > 0 and cw * ch == target:
                    cost = abs(dw) + abs(dh)
                    if best is None or cost < best[0]:
                        best = (cost, cw, ch)
        if best is None:
            continue
        _apply_lightmap(f, lighting, (best[1], best[2]), f._lm_origin)
    return faces


def face_meshes(bsp: BSP, model_index: int = 0) -> list:
    return _model_meshes(bsp, model_index)


def lightmap_byte_sum(faces: list) -> int:
    return sum(f.numstyles * f.lightmap_bytes for f in faces if f.lm_samples is not None)


def verify_lightmap_coverage(bsp: BSP, faces: list) -> tuple:
    lump_len = bsp.lumps[LUMP_LIGHTING][1]
    total = lightmap_byte_sum(faces)
    return total, lump_len, total == lump_len
