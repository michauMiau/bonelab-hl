import struct, sys

raw = open(sys.argv[1], 'rb').read()
ofs, ln = struct.unpack_from('<ii', raw, 4 + 2 * 8)
mi = raw[ofs:ofs + ln]
count, = struct.unpack_from('<i', mi, 0)
print('declared', count)
for i in range(count):
    o, = struct.unpack_from('<i', mi, 4 + i * 4)
    if o < 0 or o + 24 > len(mi):
        print(i, 'bad offset', o)
        continue
    name = mi[o:o + 16].split(b'\0')[0].decode('latin1')
    if not name.lower().startswith('{ladder') and not name.lower().startswith('{grate'):
        continue
    w, h = struct.unpack_from('<II', mi, o + 16)
    mips = struct.unpack_from('<IIII', mi, o + 24)
    print('%-14s w=%d h=%d mips=%s' % (name, w, h, list(mips)))
    m0 = mips[0]
    if m0 == 0 or o + m0 + w * h > len(mi):
        print('   -> external (no embedded data)')
        continue
    p0 = o + m0
    idx = mi[p0:p0 + w * h]
    z = sum(1 for v in idx if v == 255)
    print('   -> embedded indices present, idx255=%d/%d first16=%s' % (z, len(idx), list(idx[:16])))
