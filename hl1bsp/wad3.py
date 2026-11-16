"""WAD3 (Half-Life / Quake 2 family) texture archive reader and writer."""

from __future__ import annotations

import struct
from dataclasses import dataclass
from pathlib import Path

from .bsp import Miptex, _mip_chain_size

PALETTE = bytes(int((i * 7 + j * 13) % 256) for i in range(256) for j in range(3))


def _mip_chain(pixels: bytes, width: int, height: int) -> bytes:
    out = [pixels]
    w, h = width, height
    src = pixels
    for _ in range(3):
        w = max(w // 2, 1)
        h = max(h // 2, 1)
        nxt = bytearray(w * h)
        for y in range(h):
            for x in range(w):
                nxt[y * w + x] = src[(y * 2) * (w * 2) + x * 2]
        src = bytes(nxt)
        out.append(src)
    return b"".join(out)


def make_miptex(name: str, width: int, height: int, pixels: bytes) -> bytes:
    header = name.encode("latin1")[:16].ljust(16, b"\0")
    chain = _mip_chain(pixels, width, height)
    offsets = []
    acc = 40
    w, h = width, height
    for _ in range(4):
        offsets.append(acc)
        acc += w * h
        w = max(w // 2, 1)
        h = max(h // 2, 1)
    body = struct.pack("<II", width, height) + struct.pack("<4I", *offsets)
    return header + body + chain + struct.pack("<H", 256) + PALETTE


def write_wad3(path, textures: dict) -> None:
    lumps = [(name, make_miptex(name, w, h, px)) for name, (w, h, px) in textures.items()]
    data = b"".join(blob for _, blob in lumps)
    header = b"WAD3" + struct.pack("<ii", len(lumps), 12 + len(data))
    directory = b""
    offset = 12
    for name, blob in lumps:
        directory += struct.pack("<iiiBBH", offset, len(blob), len(blob), 0x44, 0, 0)
        directory += name.encode("latin1")[:16].ljust(16, b"\0")
        offset += len(blob)
    Path(path).write_bytes(header + data + directory)


@dataclass
class WadLump:
    name: str
    miptex: Miptex


class Wad3:
    def __init__(self, data: bytes):
        self.data = data
        if len(data) < 12:
            raise ValueError("file too small for a WAD3 header")
        magic = data[0:4]
        if magic not in (b"WAD3", b"WAD2"):
            raise ValueError(f"not a WAD3 file (magic {magic!r})")
        self.magic = magic.decode("ascii")
        self.numlumps, self.infotableofs = struct.unpack_from("<ii", data, 4)
        if self.numlumps < 0 or self.infotableofs < 0:
            raise ValueError("bad WAD3 directory")
        if self.infotableofs + self.numlumps * 32 > len(data):
            raise ValueError("WAD3 directory out of range")
        self._dir = []
        for i in range(self.numlumps):
            o = self.infotableofs + i * 32
            pos, disksize, uncompressed, typ, compression = struct.unpack_from(
                "<iiiBB", data, o
            )
            name = data[o + 16 : o + 32].split(b"\0")[0].decode("latin1")
            self._dir.append((pos, disksize, chr(typ), compression, name))

    @classmethod
    def load(cls, path) -> "Wad3":
        return cls(Path(path).read_bytes())

    @property
    def lumps(self) -> list:
        return [entry[4] for entry in self._dir]

    def miptex(self, name: str) -> Miptex:
        target = name.lower()
        for pos, disksize, typ, compression, lump_name in self._dir:
            if lump_name.lower() != target:
                continue
            if compression != 0:
                raise ValueError(f"compressed lump {lump_name} is not supported")
            base = pos
            tex_name = self.data[base : base + 16].split(b"\0")[0].decode("latin1")
            w, h = struct.unpack_from("<II", self.data, base + 16)
            mips = struct.unpack_from("<4I", self.data, base + 24)
            p0 = base + mips[0]
            indices = self.data[p0 : p0 + w * h]
            pal_off = p0 + _mip_chain_size(w, h)
            (palsize,) = struct.unpack_from("<H", self.data, pal_off)
            pal = self.data[pal_off + 2 : pal_off + 2 + palsize * 3]
            return Miptex(tex_name, w, h, indices, pal)
        raise KeyError(f"texture {name!r} not in WAD")

    def textures(self) -> dict:
        out = {}
        for entry in self._dir:
            out[entry[4]] = self.miptex(entry[4])
        return out
