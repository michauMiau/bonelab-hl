"""GoldSrc BSP v30 reader. Layouts follow Valve's utils/common/bspfile.h."""

from __future__ import annotations

import struct
from dataclasses import dataclass, field
from pathlib import Path

HEADER_LUMPS = 15

LUMP_ENTITIES = 0
LUMP_PLANES = 1
LUMP_TEXTURES = 2
LUMP_VERTEXES = 3
LUMP_VISIBILITY = 4
LUMP_NODES = 5
LUMP_TEXINFO = 6
LUMP_FACES = 7
LUMP_LIGHTING = 8
LUMP_CLIPNODES = 9
LUMP_LEAFS = 10
LUMP_MARKSURFACES = 11
LUMP_EDGES = 12
LUMP_SURFEDGES = 13
LUMP_MODELS = 14

LUMP_NAMES = {
    LUMP_ENTITIES: "entities",
    LUMP_PLANES: "planes",
    LUMP_TEXTURES: "textures",
    LUMP_VERTEXES: "vertexes",
    LUMP_VISIBILITY: "visibility",
    LUMP_NODES: "nodes",
    LUMP_TEXINFO: "texinfo",
    LUMP_FACES: "faces",
    LUMP_LIGHTING: "lighting",
    LUMP_CLIPNODES: "clipnodes",
    LUMP_LEAFS: "leafs",
    LUMP_MARKSURFACES: "marksurfaces",
    LUMP_EDGES: "edges",
    LUMP_SURFEDGES: "surfedges",
    LUMP_MODELS: "models",
}

TEX_SPECIAL = 1
NO_LIGHTMAP_STYLE = 255
MAXLIGHTMAPS = 4


class BSPErrOR(Exception):
    pass


def _mip_chain_size(width: int, height: int) -> int:
    total = 0
    w, h = width, height
    for _ in range(4):
        total += w * h
        w = max(w // 2, 1)
        h = max(h // 2, 1)
    return total


@dataclass
class Miptex:
    name: str
    width: int
    height: int
    indices: bytes
    palette: bytes

    def rgb(self) -> bytes:
        if not self.palette:
            return bytes(len(self.indices) * 3)
        out = bytearray(len(self.indices) * 3)
        for i, idx in enumerate(self.indices):
            out[i * 3 : i * 3 + 3] = self.palette[idx * 3 : idx * 3 + 3]
        return bytes(out)


@dataclass
class Face:
    planenum: int
    side: int
    firstedge: int
    numedges: int
    texinfo: int
    styles: list
    lightofs: int

    @property
    def lit(self) -> bool:
        return self.lightofs != -1

    @property
    def numstyles(self) -> int:
        return sum(1 for s in self.styles if s != NO_LIGHTMAP_STYLE)


@dataclass
class TexInfo:
    vecs: list
    miptex: int
    flags: int


@dataclass
class Model:
    mins: list
    maxs: list
    origin: list
    headnode: list
    visleafs: int
    firstface: int
    numfaces: int


@dataclass
class Entity:
    keys: dict = field(default_factory=dict)
    origin: tuple | None = None


def _quoted(text: str, i: int):
    j = text.index('"', i + 1)
    return text[i + 1 : j], j + 1


def _read_entities(text: str) -> list:
    entities = []
    cur = None
    i = 0
    n = len(text)
    while i < n:
        ch = text[i]
        if ch == "{":
            cur = Entity()
            i += 1
        elif ch == "}":
            if cur is not None:
                entities.append(cur)
                cur = None
            i += 1
        elif ch == '"':
            key, i = _quoted(text, i)
            while i < n and text[i] in " \t\r\n":
                i += 1
            if i < n and text[i] == '"':
                val, i = _quoted(text, i)
            else:
                val = ""
            if cur is not None:
                cur.keys[key] = val
        else:
            i += 1
    for e in entities:
        if "origin" in e.keys:
            e.origin = tuple(float(v) for v in e.keys["origin"].split())
    return entities


class BSP:
    def __init__(self, data: bytes):
        if len(data) < 4 + HEADER_LUMPS * 8:
            raise BSPErrOR("file too small for a BSP header")
        self.data = data
        self.version = struct.unpack_from("<i", data, 0)[0]
        if self.version != 30:
            raise BSPErrOR(f"unsupported BSP version {self.version}, expected 30")
        self.lumps = []
        for i in range(HEADER_LUMPS):
            ofs, ln = struct.unpack_from("<ii", data, 4 + i * 8)
            self.lumps.append((ofs, ln))
        self._validate_lumps()

    @classmethod
    def load(cls, path) -> "BSP":
        return cls(Path(path).read_bytes())

    def _validate_lumps(self):
        size = len(self.data)
        for i, (ofs, ln) in enumerate(self.lumps):
            if ofs < 0 or ln < 0 or ofs + ln > size:
                raise BSPErrOR(f"lump {LUMP_NAMES[i]} out of range: ofs={ofs} len={ln}")

    def lump(self, idx: int) -> bytes:
        ofs, ln = self.lumps[idx]
        return self.data[ofs : ofs + ln]

    def lump_count(self, idx: int, elem: int) -> int:
        ofs, ln = self.lumps[idx]
        if ln % elem:
            raise BSPErrOR(
                f"lump {LUMP_NAMES[idx]} length {ln} not a multiple of {elem}"
            )
        return ln // elem

    @property
    def planes(self) -> list:
        raw = self.lump(LUMP_PLANES)
        out = []
        for o in range(0, len(raw), 20):
            nx, ny, nz, dist, ptype = struct.unpack_from("<ffffi", raw, o)
            out.append(((nx, ny, nz), dist, ptype))
        return out

    @property
    def vertexes(self) -> list:
        raw = self.lump(LUMP_VERTEXES)
        return [
            struct.unpack_from("<fff", raw, o) for o in range(0, len(raw), 12)
        ]

    @property
    def edges(self) -> list:
        raw = self.lump(LUMP_EDGES)
        return [
            struct.unpack_from("<HH", raw, o) for o in range(0, len(raw), 4)
        ]

    @property
    def surfedges(self) -> list:
        raw = self.lump(LUMP_SURFEDGES)
        return [
            struct.unpack_from("<i", raw, o)[0] for o in range(0, len(raw), 4)
        ]

    @property
    def texinfo(self) -> list:
        raw = self.lump(LUMP_TEXINFO)
        out = []
        for o in range(0, len(raw), 40):
            v = struct.unpack_from("<8f", raw, o)
            miptex, flags = struct.unpack_from("<ii", raw, o + 32)
            out.append(TexInfo([v[0:4], v[4:8]], miptex, flags))
        return out

    @property
    def faces(self) -> list:
        raw = self.lump(LUMP_FACES)
        out = []
        for o in range(0, len(raw), 20):
            planenum, side, firstedge, numedges, texinfo = struct.unpack_from(
                "<hhIhh", raw, o
            )
            styles = list(raw[o + 12 : o + 16])
            (lightofs,) = struct.unpack_from("<i", raw, o + 16)
            out.append(
                Face(planenum, side, firstedge, numedges, texinfo, styles, lightofs)
            )
        return out

    @property
    def models(self) -> list:
        raw = self.lump(LUMP_MODELS)
        out = []
        for o in range(0, len(raw), 64):
            vals = struct.unpack_from("<9f7i", raw, o)
            out.append(
                Model(
                    list(vals[0:3]),
                    list(vals[3:6]),
                    list(vals[6:9]),
                    list(vals[9:13]),
                    vals[13],
                    vals[14],
                    vals[15],
                )
            )
        return out

    @property
    def miptexes(self) -> list:
        raw = self.lump(LUMP_TEXTURES)
        if not raw:
            return []
        (nummiptex,) = struct.unpack_from("<i", raw, 0)
        offs = struct.unpack_from(f"<{nummiptex}i", raw, 4)
        out = []
        for off in offs:
            base = off
            name = raw[base : base + 16].split(b"\0")[0].decode("latin1")
            w, h = struct.unpack_from("<II", raw, base + 16)
            mips = struct.unpack_from("<4I", raw, base + 24)
            p0 = base + mips[0]
            indices = raw[p0 : p0 + w * h]
            pal_off = p0 + _mip_chain_size(w, h)
            (palsize,) = struct.unpack_from("<H", raw, pal_off)
            pal = raw[pal_off + 2 : pal_off + 2 + palsize * 3]
            out.append(Miptex(name, w, h, indices, pal))
        return out

    @property
    def entities(self) -> list:
        return _read_entities(self.lump(LUMP_ENTITIES).decode("latin1"))

    def worldspawn(self) -> Entity:
        for e in self.entities:
            if e.keys.get("classname") == "worldspawn":
                return e
        raise BSPErrOR("no worldspawn entity")

    def wad_paths(self) -> list:
        return [p for p in self.worldspawn().keys.get("wad", "").split(";") if p]
