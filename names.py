import struct, sys

raw = open(sys.argv[1], 'rb').read()
def lump(i):
    ofs, ln = struct.unpack_from('<ii', raw, 4 + i * 8)
    return raw[ofs:ofs + ln]

mi = lump(2)
count, = struct.unpack_from('<i', mi, 0)
names = []
for i in range(count):
    off, = struct.unpack_from('<i', mi, 4 + i * 4)
    if off < 0 or off + 16 > len(mi):
        names.append('?')
        continue
    names.append(mi[off:off + 16].split(b'\0')[0].decode('latin1'))

print('miptex count', count)
for kw in ('lad', 'sky', 'decal', 'blast', 'burn', 'hole', 'blue', '{'):
    hits = [n for n in names if kw in n.lower()]
    print('%-6s -> %d %s' % (kw, len(hits), hits[:12]))
