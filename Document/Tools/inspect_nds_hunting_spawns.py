"""Read YDIK spawn tables and run selected native ARM hunting branches.

Requires ndspy 4.2.0 and unicorn 2.1.4. Supply the user's .nds file.
No ROM bytes are exported. This is a function-level check, not a DS playthrough.
"""
import argparse
import collections
import hashlib
import pathlib
import struct
import sys

p = argparse.ArgumentParser()
p.add_argument('rom', type=pathlib.Path)
p.add_argument('--dependencies', type=pathlib.Path)
args = p.parse_args()
if args.dependencies:
    sys.path.insert(0, str(args.dependencies))
import ndspy.rom
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM, UC_HOOK_CODE
from unicorn.arm_const import *

data = args.rom.read_bytes()
digest = hashlib.sha256(data).hexdigest()
assert digest == '2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'
rom = ndspy.rom.NintendoDSRom(data)
sections = [(s.ramAddress, bytes(s.data)) for s in rom.loadArm9().sections]
ov = rom.loadArm9Overlays()[0]
sections.append((ov.ramAddress, bytes(ov.data)))
u = Uc(UC_ARCH_ARM, UC_MODE_ARM)
u.mem_map(0x02000000, 0x400000)
u.mem_map(0x01ff8000, 0x8000)
u.mem_map(0x027e0000, 0x2000)
for address, payload in sections:
    u.mem_write(address, payload)
def get(a):
    return struct.unpack('<I', u.mem_read(a, 4))[0]
def put(a, value):
    u.mem_write(a, struct.pack('<I', value & 0xffffffff))

counts = []
for index in range(128):
    entry = get(0x020cba20 + index * 4)
    count, species_entries = struct.unpack('<HH', u.mem_read(entry, 4))
    assert count in (6, 8, 10, 12) and 0 < species_entries < 100
    counts.append(count)
print('ROM SHA-256:', digest)
print('PASS: 128 normal encounter records; base population frequencies:', dict(sorted(collections.Counter(counts).items())))
print('First region, four condition indices:', counts[:4])

# Run the actual duplicate-spawn decision. Stub RNG output, creation/copy side
# effects and counters outside the population logic. These samples are test
# inputs, not a claim that real gameplay draws independently/uniformly.
rng_sample = 0
MON, RECORD, GAME, CATCHES = 0x02310000, 0x02312000, 0x02314000, 0x02316000
def hook(machine, address, size, user):
    if address == 0x02042668:
        machine.reg_write(UC_ARM_REG_R0, rng_sample)
    elif address == 0x0211e900:
        machine.reg_write(UC_ARM_REG_R0, 0x02318000)
    elif address in (0x0206159c, 0x0211e9ac, 0x020620d8, 0x02063a9c):
        pass
    elif address == 0x02065c98:
        machine.reg_write(UC_ARM_REG_R0, MON)
    else:
        return
    machine.reg_write(UC_ARM_REG_PC, machine.reg_read(UC_ARM_REG_LR))
u.hook_add(UC_HOOK_CODE, hook)
checks = 0
for maximum in (6, 8, 10, 12):
    for already in (1, maximum - 1, maximum):
        for species in (0, 0x13):
            for rng_sample in range(103):
                put(0x0212e1a4 + 0x68, maximum)
                put(0x0212e1a4 + 0x108, 0x02320000)
                u.mem_write(0x02301000, struct.pack('<H', species))
                u.reg_write(UC_ARM_REG_R5, 0x02301000)
                u.reg_write(UC_ARM_REG_R6, already)
                u.reg_write(UC_ARM_REG_R9, 0)
                u.reg_write(UC_ARM_REG_SP, 0x023fe000)
                u.emu_start(0x0211df28, 0x0211dfe0, count=1000)
                assert u.reg_read(UC_ARM_REG_PC) == 0x0211dfe0
                extra = int(rng_sample % 3 == 0 and already < maximum and species != 0x13)
                assert get(0x0212e1a4 + 0x68) == maximum + extra
                assert u.reg_read(UC_ARM_REG_R6) == already + extra
                checks += 1
print('PASS:', checks, 'native duplicate-spawn branch cases: RNG % 3 == 0, remaining base slots, species != 0x13; both population limit and created count increment.')

# Native capture-result copy: the selected creature is appended to the catch
# list. The original hunting population target is not replenished here.
record = bytearray((i * 7) % 256 for i in range(0x1c8))
# The native field-wise assignment skips structure alignment padding.
for offset in (0x3e, 0x3f, 0x45, 0x196, 0x197):
    record[offset] = 0
record = bytes(record)
u.mem_write(RECORD, record)
put(MON + 0x110, RECORD)
put(0x020ff008, GAME)
put(GAME + 0x20, CATCHES)
put(GAME + 0x24, 3)
put(0x0212e1a4 + 0x68, 12)
u.reg_write(UC_ARM_REG_R5, 0x0231a000)
u.reg_write(UC_ARM_REG_SP, 0x023fe000)
u.emu_start(0x0211a9fc, 0x0211ae0c, count=10000)
assert u.reg_read(UC_ARM_REG_PC) == 0x0211ae0c
assert get(GAME + 0x24) == 4
copied = bytes(u.mem_read(CATCHES + 3 * 0x1c8, 0x1c8))
assert copied == record, [(hex(i), a, b) for i, (a, b) in enumerate(zip(record, copied)) if a != b]
assert get(0x0212e1a4 + 0x68) == 12
print('PASS: native capture completion appends one record to catch inventory; no replacement creature creation in this path.')
print('Limit: no full emulator playthrough, elapsed-time replenishment trace or release/tutorial exception sweep.')
