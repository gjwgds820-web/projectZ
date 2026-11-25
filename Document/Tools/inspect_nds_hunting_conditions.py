"""Read-only YDIK ARM inspection for hunting table selectors and time rules.

Supply the user's own ROM. Uses the shared standard-library/installed LLVM helper.
This prints focused disassembly/data references; it is not a full DS emulator.
"""
import argparse
import hashlib
import pathlib
import struct
import sys
import re

p = argparse.ArgumentParser()
p.add_argument("rom", type=pathlib.Path)
p.add_argument("--dependencies", type=pathlib.Path, help="Reserved for compatibility; no dependencies required")
p.add_argument("--disasm", action="append", default=[], help="START:END, hexadecimal addresses")
p.add_argument("--xref", action="append", default=[], help="Exact ARM branch/call target")
p.add_argument("--literal", action="append", default=[], help="Exact aligned 32-bit literal value")
p.add_argument("--words", action="append", default=[], help="START:COUNT")
p.add_argument("--all-overlays", action="store_true", help="Include all uncompressed overlays in branch/literal pattern searches")
p.add_argument("--overlay", type=int, default=0, help="Overlay used for disassembly and data reads")
args = p.parse_args()
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
from nds_static import NdsRom
rom = NdsRom(args.rom)
sections = [(s.address, s.data) for s in (rom.arm9, rom.overlays[args.overlay])]
search_sections = rom.sections if args.all_overlays else [rom.arm9, rom.overlays[args.overlay]]
print("ROM SHA-256:", rom.sha256)

def read(address, length):
    for base, data in reversed(sections):
        if base <= address and address + length <= base + len(data):
            return data[address-base:address-base+length]
    raise ValueError("Address not mapped: " + hex(address))

def word(address):
    return struct.unpack("<I", read(address, 4))[0]

for interval in args.disasm:
    start, end = [int(x, 0) for x in interval.split(":")]
    if args.overlay != 0:
        # The shared helper selects overlay0 by default; temporarily select the requested overlay.
        previous = rom.overlays.get(0)
        rom.overlays[0] = rom.overlays[args.overlay]
    for line in rom.disassemble(start, end).splitlines():
        if "ldr" in line and "[pc," in line:
            match = re.search(r"@ (0x[0-9a-f]+)", line)
            if match:
                try:
                    line += " ; literal=" + hex(word(int(match.group(1), 0)))
                except ValueError:
                    pass
        print(line)
    if args.overlay != 0:
        rom.overlays[0] = previous

for target_text in args.xref:
    target = int(target_text, 0)
    for section in search_sections:
        base, data = section.address, section.data
        for offset in range(0, len(data)-3, 4):
            instruction = struct.unpack_from("<I", data, offset)[0]
            if (instruction >> 25) & 7 != 5:
                continue
            displacement = instruction & 0xffffff
            if displacement & 0x800000:
                displacement -= 0x1000000
            address = base + offset
            if address + 8 + displacement * 4 == target:
                print("BRANCH_PATTERN", section.name, hex(address), "->", hex(target), "word=" + hex(instruction))

for target_text in args.literal:
    target = int(target_text, 0)
    for section in search_sections:
        base, data = section.address, section.data
        for offset in range(0, len(data)-3, 4):
            if struct.unpack_from("<I", data, offset)[0] == target:
                print("LITERAL", section.name, hex(base+offset), "=", hex(target))

for request in args.words:
    start_text, count_text = request.split(":")
    start, count = int(start_text, 0), int(count_text, 0)
    for i in range(count):
        print("WORD", hex(start+i*4), hex(word(start+i*4)))
