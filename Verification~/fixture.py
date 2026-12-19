"""Create a synthetic HSD fixture. No game data is used.

Pass a path to the reference hsd_convert shared library to regenerate the
corresponding little-endian Z64H fixture. Only needed when changing this file.
"""
import base64
import ctypes as C
from pathlib import Path
import struct
import sys

data = bytearray()
slots = []


def block(size, alignment=4):
    data.extend(bytes(-len(data) % alignment))
    at = len(data)
    data.extend(bytes(size))
    return at


def put(address, fmt, *values):
    struct.pack_into('>' + fmt, data, address, *values)


def link(field, target):
    slots.append(field)
    put(field, 'I', target)


root = block(64)
child = block(64)
link(root + 8, child)
for joint in (root, child):
    put(joint + 32, '3f', 1, 1, 1)
put(child + 44, 'f', 2)
scene, models, model = block(16), block(8), block(16)
link(scene, models)
link(models, model)
link(model, root)  # offset zero is a valid relocated pointer
draw, poly, env = block(16), block(24), block(24)
link(child + 16, draw)
link(draw + 12, poly)
link(poly + 4, env)
attrs = block(24 * 5)
points, uv = block(24), block(16)
for i, (xyz, st) in enumerate([((0, 0, 0), (0, 0)), ((2, 0, 0), (2, 0)),
                              ((0, 2, 0), (0, 2)), ((2, 2, 0), (2, 2))]):
    put(points + i * 6, '3h', *xyz)
    put(uv + i * 4, '2h', *st)
for i, fields in enumerate([(0, 1, 0, 0, 0, 0), (9, 2, 1, 3, 1, 6),
                            (10, 1, 0, 1, 0, 0), (13, 3, 1, 3, 1, 4)]):
    put(attrs + 24*i, '4IBxH', *fields)
link(attrs + 24 + 20, points)
link(attrs + 72 + 20, uv)
put(attrs + 96, 'I', 255)
for obj, cmd, count in [(poly, 0x90, 3), (env, 0x98, 4)]:
    display = block(32, 32)
    link(obj + 8, attrs)
    put(obj + 12, 'HH', 0 if obj == poly else 0x2000, 1)
    link(obj + 16, display)
    put(display, 'BH', cmd, count)
    for i in range(count):
        put(display + 3 + i * 7, '5BH', 0, i, 0, 0, 64, i)
palette, weights = block(8), block(24)
link(env + 20, palette)
link(palette, weights)
link(weights, root)
put(weights + 4, 'f', .25)
link(weights + 8, child)
put(weights + 12, 'f', .75)
for bone, tx in [(root, 0), (child, -2)]:
    bind = block(48)
    link(bone + 56, bind)
    put(bind, '12f', 1, 0, 0, tx, 0, 1, 0, 0, 0, 0, 1, 0)
mat, tex, image, pixels = block(24), block(92), block(24), block(32, 32)
link(draw + 8, mat)
link(mat + 8, tex)
link(tex + 76, image)
link(image, pixels)
put(image + 4, 'HHI', 2, 2, 4)
put(pixels, 'HH', 0xf800, 0x07e0)
put(pixels + 8, 'HH', 0x001f, 0xffff)
table, tree, anim, aobj, tx, rz = block(8), block(20), block(20), block(16), block(20), block(20)
link(model + 4, table)
link(table, tree)
link(tree, anim)
link(anim + 8, aobj)
put(aobj, 'If', 0x20000000, 6)
link(aobj + 8, tx)
link(tx, rz)
for descriptor, channel, fmt, blob in [
        (tx, 5, 0x21, struct.pack('<BhBh', 0x12, 4, 6, 16)),
        (rz, 3, 0, struct.pack('<BfBf', 0x12, 0, 6, 1.57079632679))]:
    put(descriptor + 4, 'IfBB', len(blob), 0, channel, fmt)
    raw = block(len(blob))
    link(descriptor + 16, raw)
    data[raw:raw + len(blob)] = blob
block(0, 32)
names = b'scene_data\0mtp_0_joint\0'
body = data + struct.pack('>%dI' % len(slots), *sorted(slots))
body += struct.pack('>4I', scene, 0, child, 11) + names
gc = struct.pack('>5I12x', 32 + len(body), len(data), len(slots), 2, 0) + body


class Conversion(C.Structure):
    _fields_ = [('out', C.c_void_p), ('size', C.c_size_t), ('issues', C.c_void_p)] + [
        (x, C.c_int) for x in ('count', 'before', 'after', 'unexplained', 'unreachable', 'dead', 'fatal')]


def converted(path):
    lib = C.CDLL(str(Path(path).resolve()))
    result = Conversion()
    lib.hsd_convert(gc, C.c_size_t(len(gc)), C.byref(result))
    try:
        assert result.out and not result.fatal and not result.count
        return C.string_at(result.out, result.size)
    finally:
        lib.hsd_result_free(C.byref(result))


if __name__ == '__main__':
    if len(sys.argv) == 1:
        print(base64.b64encode(gc).decode())
    else:
        fixture = Path(__file__).resolve().parents[1] / 'Tests/Editor/Synthetic.cs'
        lines = ['// Generated from Verification~/fixture.py. A triangle and a weighted strip.',
                 'namespace MusafirEx.ZoidsVSIII2Unity.Tests', '{', '    internal static class Synthetic', '    {']
        for name, blob in [('GameCube', gc), ('ZoidsPC', converted(sys.argv[1]))]:
            encoded = base64.b64encode(blob).decode()
            lines.append('        internal const string ' + name + ' =')
            for i in range(0, len(encoded), 96):
                lines.append('            "' + encoded[i:i+96] + '"' + (' +' if i + 96 < len(encoded) else ';'))
        fixture.write_text('\n'.join(lines + ['    }', '}', '']), encoding='ascii')
