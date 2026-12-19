"""Rebuild the small Unity Package Manager sample from synthetic inputs only."""
import base64
from pathlib import Path
import re
import struct


def build():
    root = Path(__file__).resolve().parents[1]
    sample = root / 'Samples~/ReaderCheck'
    sample.mkdir(parents=True, exist_ok=True)
    source = (root / 'Tests/Editor/Synthetic.cs').read_text()
    for name, ext in [('GameCube', 'zvsdat'), ('ZoidsPC', 'zvsbank')]:
        section = source.split('string ' + name + ' =')[1].split(';')[0]
        data = base64.b64decode(''.join(re.findall(r'"([^"]+)"', section)))
        (sample / ('Triangle.' + ext)).write_bytes(data)
    voice = struct.pack('>3I', 2, 12, 0) + struct.pack('>BbH4b', 1, 2, 29, 1, 2, 3, -1) + bytes(8)
    (sample / 'Pilot.zvssc').write_bytes(voice)
    mission = bytearray(0x3300)
    struct.pack_into('>I', mission, 0x2ad4, 42)
    for slot, kind, model, x, z in [(0, 1, 3, -15, 9), (1, 3, 8, 15, -9)]:
        unit = 0x12c + slot * 0x24c
        struct.pack_into('>I', mission, unit + 32, kind)
        struct.pack_into('>iiiB3xI', mission, unit + 0xb0, x, 0, z, 1, model)
    struct.pack_into('>B3xI', mission, 0x2c6c, 1, 8)
    struct.pack_into('>4i', mission, 0x2c6c + 0x58, 20, -12, 300, 2)
    (sample / 'Mission.zvsmg').write_bytes(mission)


if __name__ == '__main__':
    build()
