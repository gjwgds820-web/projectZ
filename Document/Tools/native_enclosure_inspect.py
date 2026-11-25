"""Read-only inspection of native YDIK enclosure instructions; exports no ROM bytes."""
import argparse
import hashlib
import pathlib
import struct
import sys

p = argparse.ArgumentParser()
p.add_argument('--rom', type=pathlib.Path, required=True)
p.add_argument('--dependencies', type=pathlib.Path, required=True)
p.add_argument('--start', type=lambda x: int(x, 0), default=0x021178fc)
p.add_argument('--end', type=lambda x: int(x, 0), default=0x02117c68)
p.add_argument('--words', action='store_true')
a = p.parse_args()
sys.path.insert(0, str(a.dependencies))
import ndspy.rom
from capstone import Cs, CS_ARCH_ARM, CS_MODE_ARM
raw = a.rom.read_bytes()
assert hashlib.sha256(raw).hexdigest() == '2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'
rom = ndspy.rom.NintendoDSRom(raw)
sections = [(s.ramAddress, bytes(s.data)) for s in rom.loadArm9().sections]
ov = rom.loadArm9Overlays()[0]
sections.append((ov.ramAddress, bytes(ov.data)))
def read(address, length):
    for base, data in reversed(sections):
        if base <= address and address + length <= base + len(data):
            return data[address-base:address-base+length]
    raise ValueError('Unmapped ROM-backed address ' + hex(address))
payload = read(a.start, a.end-a.start)
if a.words:
    for i in range(0, len(payload)-3, 4):
        print(f'{a.start+i:08x}: {struct.unpack_from("<I",payload,i)[0]:08x}')
else:
    md = Cs(CS_ARCH_ARM, CS_MODE_ARM)
    md.skipdata = True
    for ins in md.disasm(payload, a.start):
        print(f'{ins.address:08x}: {ins.mnemonic:9s} {ins.op_str}')