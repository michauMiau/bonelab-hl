import struct, glob
from collections import Counter

for path in sorted(glob.glob('/root/.hermes/cache/scratch/hlroot/valve/*.wad')):
    d = open(path, 'rb').read()
    tag = d[:4]
    if tag not in (b'WAD2', b'WAD3'):
        print(path, 'tag', tag)
        continue
    n, = struct.unpack_from('<i', d, 4)
    info, = struct.unpack_from('<i', d, 8)
    pal_sizes = Counter()
    odd = []
    for i in range(n):
        o = info + i * 32
        if o + 32 > len(d):
            break
        pos, = struct.unpack_from('<i', d, o)
        comp = d[o + 13]
        name = d[o + 16:o + 32].split(b'\0')[0].decode('latin1')
        if comp != 0 or pos < 0 or pos + 24 > len(d):
            odd.append((name, 'hdr', comp, pos))
            continue
        w, h = struct.unpack_from('<II', d, pos + 16)
        if w == 0 or h == 0 or w > 4096 or h > 4096:
            odd.append((name, 'dim', w, h))
            continue
        m0, = struct.unpack_from('<I', d, pos + 24)
        p0 = pos + m0
        chain = w * h + (w // 2) * (h // 2) + (w // 4) * (h // 4) + (w // 8) * (h // 8)
        pal = p0 + chain
        if pal + 2 > len(d):
            odd.append((name, 'palrange', pal))
            continue
        psz, = struct.unpack_from('<H', d, pal)
        pal_sizes[psz] += 1
        if psz != 256:
            odd.append((name, 'pal', psz, w, h, m0))
    print('%-14s tag=%s n=%-5d pal=%s' % (path.split('/')[-1], tag.decode(), n, dict(pal_sizes)))
    for x in odd[:8]:
        print('    ', x)
