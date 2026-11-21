import struct, glob, sys

for path in sorted(glob.glob('/root/.hermes/cache/scratch/hlroot/valve/*.wad')):
    d = open(path, 'rb').read()
    if d[:4] != b'WAD3':
        print(path, 'not WAD3', d[:4])
        continue
    n, = struct.unpack_from('<i', d, 4)
    dir_ofs, = struct.unpack_from('<i', d, 8)
    bad = []
    zero_pal = []
    nonpow = []
    total = 0
    for i in range(n):
        o = dir_ofs + i * 32
        if o + 32 > len(d):
            break
        pos, = struct.unpack_from('<i', d, o)
        compression = d[o + 12]
        name = d[o + 16:o + 32].split(b'\0')[0].decode('latin1')
        if compression != 0 or pos < 0 or pos + 24 > len(d):
            bad.append((name, compression, pos))
            continue
        w, h = struct.unpack_from('<II', d, pos + 16)
        m0, = struct.unpack_from('<I', d, pos + 24)
        p0 = pos + m0
        pal = p0 + (w * h) + (w // 2 * h // 2) + (w // 4 * h // 4) + (w // 8 * h // 8)
        if pal + 2 > len(d):
            bad.append((name, 'palrange', pal))
            continue
        psz, = struct.unpack_from('<H', d, pal)
        total += 1
        if psz == 0:
            zero_pal.append(name)
        if w & (w - 1) or h & (h - 1):
            nonpow.append((name, w, h))
    print('%-14s textures=%-5d bad=%-3d zeroPal=%-3d nonPow=%d' % (path.split('/')[-1], total, len(bad), len(zero_pal), len(nonpow)))
    if bad[:4]:
        print('   bad:', bad[:4])
    if zero_pal[:6]:
        print('   zeroPal:', zero_pal[:6])
    if nonpow[:6]:
        print('   nonPow:', nonpow[:6])
