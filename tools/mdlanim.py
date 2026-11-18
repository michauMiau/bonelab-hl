import struct, math, sys

P = '/home/truenas_admin/.hermes/cache/scratch/hlmodels/scientist.mdl'
b = open(P, 'rb').read()
g = lambda o: struct.unpack_from('<i', b, o)[0]
f = lambda o: struct.unpack_from('<f', b, o)[0]

numbones = g(140); boneindex = g(144)
numseq = g(164); seqindex = g(168)

bones = []
for i in range(numbones):
    o = boneindex + i * 112
    name = b[o:o+32].split(b'\0')[0].decode('latin1')
    parent = g(o + 32)
    value = struct.unpack_from('<6f', b, o + 64)
    scale = struct.unpack_from('<6f', b, o + 88)
    bones.append((name, parent, value, scale))

SEQ = 176
def seq(i):
    o = seqindex + i * SEQ
    label = b[o:o+32].split(b'\0')[0].decode('latin1')
    fps = f(o + 32); flags = g(o + 36); act = g(o + 40)
    nframes = g(o + 56); nblends = g(o + 120); animindex = g(o + 124)
    return dict(label=label, fps=fps, flags=flags, act=act, nframes=nframes,
                nblends=nblends, animindex=animindex)

def anim_values(panim, off, frame, scale, default):
    """mirror GoldSrc StudioCalcBonePosition for one channel"""
    if off == 0:
        return default
    p = panim + off
    k = frame
    raw = struct.unpack_from('<H', b, p)[0]
    valid = raw & 0xFF
    total = (raw >> 8) & 0xFF
    if total < valid:
        k = 0
    while total <= k:
        k -= total
        p += (valid + 1) * 2
        raw = struct.unpack_from('<H', b, p)[0]
        valid = raw & 0xFF
        total = (raw >> 8) & 0xFF
        if total < valid:
            k = 0
    def val(idx):
        return struct.unpack_from('<h', b, p + idx * 2)[0]
    if valid > k:
        if valid > k + 1:
            v = val(k + 1) * (1 - s) + s * val(k + 2)
        else:
            v = val(k + 1)
    else:
        if total <= k + 1:
            v = val(valid) * (1 - s) + s * val(valid + 2)
        else:
            v = val(valid)
    return default + v * scale

s = 0.0
for si in [0, 13, 7]:
    q = seq(si)
    print(f"seq {si} {q['label']!r} fps={q['fps']} frames={q['nframes']} blends={q['nblends']}")
    nfr = q['nframes']
    for frame in [0, nfr // 2, nfr - 1]:
        s = 0.0
        out = []
        for bi in range(min(numbones, 6)):
            panim = q['animindex'] + bi * 12
            offs = struct.unpack_from('<6H', b, panim)
            name, parent, value, scale = bones[bi]
            pos = [anim_values(panim, offs[j], frame, scale[j], value[j]) for j in range(3)]
            rot = [anim_values(panim, offs[j+3], frame, scale[j+3], value[j+3]) for j in range(3)]
            out.append((name, [round(x, 3) for x in pos], [round(x, 3) for x in rot]))
        print(f"  frame {frame}: " + " | ".join(f"{n} p={p} r={r}" for n, p, r in out))
