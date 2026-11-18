import struct, sys, json

PATH = sys.argv[1] if len(sys.argv) > 1 else '/home/truenas_admin/.hermes/cache/scratch/hlmodels/scientist.mdl'
b = open(PATH, 'rb').read()
print('size', len(b))

def i32(o): return struct.unpack_from('<i', b, o)[0]
def f32(o): return struct.unpack_from('<f', b, o)[0]
def u16(o): return struct.unpack_from('<H', b, o)[0]

ident, version = struct.unpack_from('<ii', b, 0)
name = b[8:72].split(b'\0')[0].decode('latin1')
length = i32(72)
print('ident', ident.to_bytes(4, 'little'), 'version', version, 'name', name, 'length', length)

o = 136
flags = i32(o); o += 4
numbones = i32(o); boneindex = i32(o+4)
numbonecontrollers = i32(o+8); bonecontrollerindex = i32(o+12)
numhitboxes = i32(o+16); hitboxindex = i32(o+20)
numseq = i32(o+24); seqindex = i32(o+28)
numseqgroups = i32(o+32); seqgroupindex = i32(o+36)
numtextures = i32(o+40); textureindex = i32(o+44); texturedataindex = i32(o+48)
numskinref = i32(o+52); numskinfamilies = i32(o+56); skinindex = i32(o+60)
numbodyparts = i32(o+64); bodypartindex = i32(o+68)
numattachments = i32(o+72); attachmentindex = i32(o+76)
print('flags', flags, 'bones', numbones, 'seq', numseq, 'textures', numtextures,
      'skinref', numskinref, 'skinfamilies', numskinfamilies, 'bodyparts', numbodyparts,
      'hitboxes', numhitboxes, 'attachments', numattachments)

# bones: 8 + 32 + 4 + 4 + 24 + 24 + 24 = 120
print('--- bones ---')
for i in range(min(numbones, 8)):
    bo = boneindex + i * 112
    bn = b[bo:bo+32].split(b'\0')[0].decode('latin1')
    parent = i32(bo + 32)
    bflags = i32(bo + 36)
    ctrl = struct.unpack_from('<6i', b, bo + 40)
    value = struct.unpack_from('<6f', b, bo + 64)
    print(f'  [{i}] {bn!r} parent={parent} flags={bflags} ctrl={ctrl} value={[round(v,3) for v in value]}')

# sequences: label32, fps4, flags4, activity4, actweight4, numevents4, eventindex4,
# numframes4, numpivots4, pivotindex4, motiontype4, motionbone4, linearmovement12,
# automoveposindex4, automoveangleindex4, bbmin12, bbmax12, numblends4, animindex4,
# blendtype8, blendstart8, blendend8, blendparent4, seqgroup4, entrynode4, exitnode4,
# nodeflags4, nextseq4 = 32+4*8+12+4*2+12+12+4+4+8+8+8+4+4+4+4+4+4 = 120? compute
SEQ = 176
print('seqdesc size guess', SEQ)
print('--- sequences ---')
for i in range(numseq):
    so = seqindex + i * SEQ
    label = b[so:so+32].split(b'\0')[0].decode('latin1')
    fps = f32(so+32); sflags = i32(so+36); act = i32(so+40); actw = i32(so+44)
    nev = i32(so+48); evidx = i32(so+52)
    nframes = i32(so+56); npiv = i32(so+60); pividx = i32(so+64)
    mtype = i32(so+68); mbone = i32(so+72)
    lm = struct.unpack_from('<3f', b, so+76)
    amp = i32(so+88); aai = i32(so+92)
    bbmin = struct.unpack_from('<3f', b, so+96); bbmax = struct.unpack_from('<3f', b, so+108)
    nblends = i32(so+120); animindex = i32(so+124)
    bt = struct.unpack_from('<2i', b, so+128); bs = struct.unpack_from('<2f', b, so+136)
    be = struct.unpack_from('<2f', b, so+144); bparent = i32(so+152)
    seqgroup = i32(so+156); entry = i32(so+160); exit_ = i32(so+164)
    nf = i32(so+168); nxt = i32(so+172)
    print(f'  [{i}] {label!r} fps={fps} frames={nframes} blends={nblends} act={act} '
          f'animindex={animindex} group={seqgroup} lm=({lm[0]:.2f},{lm[1]:.2f},{lm[2]:.2f})')
