import pathlib, sys, struct, hashlib, argparse, zipfile
parser = argparse.ArgumentParser(description="Read-only YDIK movement multipliers audit; no ROM data is exported.")
parser.add_argument("rom", type=pathlib.Path)
parser.add_argument("--dependencies", type=pathlib.Path)
args = parser.parse_args()
if args.dependencies:
    sys.path.insert(0, str(args.dependencies))
import ndspy.rom
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM, UC_HOOK_CODE
from unicorn.arm_const import UC_ARM_REG_SP, UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R4, UC_ARM_REG_R5, UC_ARM_REG_PC, UC_ARM_REG_LR
if zipfile.is_zipfile(args.rom):
    with zipfile.ZipFile(args.rom) as archive:
        candidates = [name for name in archive.namelist() if name.lower().endswith(".nds")]
        if len(candidates) != 1:
            raise SystemExit("Expected one NDS file in archive.")
        raw = archive.read(candidates[0])
else:
    raw = args.rom.read_bytes()
expected_hash = "2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234"
actual_hash = hashlib.sha256(raw).hexdigest()
if actual_hash != expected_hash:
    raise SystemExit("Unsupported ROM hash; these addresses are YDIK only.")
rom = ndspy.rom.NintendoDSRom(raw)
sections = [(s.ramAddress, bytes(s.data)) for s in rom.loadArm9().sections]
overlay = rom.loadArm9Overlays()[0]
sections.append((overlay.ramAddress, bytes(overlay.data)))
def emulator():
    u = Uc(UC_ARCH_ARM, UC_MODE_ARM)
    u.mem_map(0x02000000, 0x400000)
    for address, data in sections:
        if 0x02000000 <= address and address + len(data) <= 0x02400000:
            u.mem_write(address, data)
    return u
def put(u, address, value):
    u.mem_write(address, struct.pack("<I", value & 0xffffffff))
def get(u, address):
    return struct.unpack("<i", u.mem_read(address, 4))[0]

# Execute the original normalized-vector scaling and addition, stopping before
# terrain collision. Normal state modifiers at parent +0x10C/+0x334 are zero.
count = 0
for base in (2048, 4096, 6144):
    for mode in (0, 1, 2, 3):
        for resistance in (0, 1):
            u = emulator()
            actor, parent, visual, stack = 0x02300000, 0x02301000, 0x02302000, 0x023fe000
            put(u, actor + 0x30, parent)
            put(u, actor + 0x40, visual)
            put(u, actor + 0x44, base)
            put(u, actor + 0x58, resistance)
            put(u, actor + 0x60, 4096)
            u.reg_write(UC_ARM_REG_SP, stack)
            u.reg_write(UC_ARM_REG_R4, actor)
            u.reg_write(UC_ARM_REG_R5, mode)
            u.emu_start(0x0211149c, 0x021115fc, count=10000)
            if u.reg_read(UC_ARM_REG_PC) != 0x021115fc:
                raise AssertionError("Movement instruction budget exhausted")
            movement = get(u, stack + 0x3c)
            expected = 3 * 4096 if mode == 2 else base * (2 if mode in (1, 3) else 1) // (2 if resistance else 1)
            assert movement == expected, (base, mode, resistance, movement, expected)
            count += 1
print("ROM SHA-256:", actual_hash)
print("PASS:", count, "native movement arithmetic cases.")
print("Mode 0: base speed; modes 1/3: base x2; resistance flag halves these displacements.")
print("Mode 2: fixed 3 reference units/update, independent of base speed and resistance flag.")

# Capture the mode requested by the escape-state update. Only movement is
# intercepted here; the dispatch branch runs as original ARM instructions.
for pulled, expected_mode in ((0, 3), (1, 2)):
    u = emulator()
    actor, stack = 0x02300000, 0x023fe000
    put(u, actor + 0x84, pulled)
    modes = []
    def hook(cpu, address, size, user):
        if address == 0x02110e54:
            modes.append(cpu.reg_read(UC_ARM_REG_R1))
            cpu.reg_write(UC_ARM_REG_PC, cpu.reg_read(UC_ARM_REG_LR))
    u.hook_add(UC_HOOK_CODE, hook)
    u.reg_write(UC_ARM_REG_SP, stack)
    u.reg_write(UC_ARM_REG_R0, actor)
    u.emu_start(0x02114994, 0x021149bc, count=1000)
    assert u.reg_read(UC_ARM_REG_PC) == 0x021149bc
    assert modes == [expected_mode], (pulled, modes)
print("PASS: 2 escape-state dispatch cases: unpulled -> mode 3; pulled -> mode 2.")
print("Scope: function-level ARM checks, not full gameplay, terrain traversal or species-stat extraction.")

