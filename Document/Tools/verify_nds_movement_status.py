"""Execute the supplied YDIK movement arithmetic using a limited ARM ISA subset.

Only 0x0211149C..0x021115EC executes. Terrain, actor AI, rendering and real
hardware are outside scope. No ROM bytes are exported and no packages needed.
"""
import argparse
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm, MASK, signed

START, STOP = 0x0211149C, 0x021115EC
ACTOR, PARENT, VISUAL, STACK = 0x03000000, 0x03001000, 0x03002000, 0x03010000


class MovementArm(Arm):
    def __init__(self, rom, base, mode, resistance, drowsy, poison, x, y):
        super().__init__(rom, [], 0)
        self.r[4], self.r[5], self.r[13], self.r[15] = ACTOR, mode, STACK, START
        for offset, value in ((0x30, PARENT), (0x40, VISUAL), (0x44, base),
                              (0x58, resistance), (0x60, x), (0x64, y), (0x68, 0)):
            self.write(ACTOR + offset, value)
        self.write(PARENT + 0x10C, drowsy)
        self.write(PARENT + 0x334, poison)

    def read(self, address):
        if address in self.mem:
            return self.mem[address]
        if 0x02000000 <= address < 0x02400000:
            return self.rom.u32(address)
        return 0

    def run_movement(self):
        steps = 0
        while self.r[15] != STOP:
            pc = self.r[15]
            if not START <= pc < STOP:
                raise AssertionError('Unexpected control flow: ' + hex(pc))
            word = self.rom.u32(pc)
            self.r[15] = pc + 4
            steps += 1
            if steps > 100:
                raise AssertionError('Instruction budget exceeded')
            if not self.cond(word >> 28):
                continue
            if word & 0x0E000000 == 0x0A000000:
                assert not word & (1 << 24), 'No calls modeled in this range'
                offset = word & 0xFFFFFF
                if offset & 0x800000:
                    offset -= 1 << 24
                self.r[15] = pc + 8 + offset * 4
            elif word & 0x0F8000F0 == 0x00800090:
                # UMULL / SMULL: long multiplication, optional accumulation.
                lo, hi = (word >> 12) & 15, (word >> 16) & 15
                a, b = self.r[word & 15], self.r[(word >> 8) & 15]
                if word & (1 << 22):
                    a, b = signed(a), signed(b)
                value = a * b
                if word & (1 << 21):
                    value += (self.r[hi] << 32) | self.r[lo]
                self.r[lo], self.r[hi] = value & MASK, (value >> 32) & MASK
                assert not word & (1 << 20), 'Multiply flags not modeled'
            elif word & 0x0FC000F0 == 0x00000090:
                # MUL / MLA: low 32-bit product, optional accumulation.
                dest = (word >> 16) & 15
                value = self.r[word & 15] * self.r[(word >> 8) & 15]
                if word & (1 << 21):
                    value += self.r[(word >> 12) & 15]
                self.r[dest] = value & MASK
                assert not word & (1 << 20), 'Multiply flags not modeled'
            elif word & 0x0C000000 == 0x04000000:
                assert not word & (1 << 25) and not word & (1 << 22)
                assert word & (1 << 24) and not word & (1 << 21)
                rn, rd, offset = (word >> 16) & 15, (word >> 12) & 15, word & 4095
                address = (self.reg(rn, pc) + (offset if word & (1 << 23) else -offset)) & MASK
                if word & (1 << 20):
                    self.r[rd] = self.read(address)
                else:
                    self.write(address, self.r[rd])
            elif word & 0x0C000000 == 0:
                operation = (word >> 21) & 15
                a, b = self.reg((word >> 16) & 15, pc), self.operand(word, pc)
                if operation in (2, 10):
                    value = (a - b) & MASK
                elif operation == 4:
                    value = (a + b) & MASK
                elif operation == 5:
                    value = (a + b + int(self.c)) & MASK
                elif operation == 12:
                    value = a | b
                elif operation == 13:
                    value = b
                else:
                    raise AssertionError('Unexpected ALU opcode at ' + hex(pc))
                if operation == 10 or word & (1 << 20):
                    assert operation in (2, 4, 10), 'Unexpected flags opcode'
                    self.flags(a, b, value, operation != 4)
                if operation != 10:
                    self.r[(word >> 12) & 15] = value
            else:
                raise AssertionError('Unknown opcode at ' + hex(pc))
        return signed(self.read(STACK + 0x48)), signed(self.read(STACK + 0x4C))


def divide_toward_zero(value, divisor):
    return (-1 if value < 0 else 1) * (abs(value) // divisor)


def expected_component(value, base, mode, resistance, drowsy, poison):
    if mode == 2:
        return value * 3
    movement = (value * base + 2048) >> 12
    if mode in (1, 3):
        movement *= 2
    elif drowsy == 1 or poison != 0:
        movement = divide_toward_zero(movement, 3)
    if resistance == 1:
        movement = divide_toward_zero(movement, 2)
    return movement


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rom')
    args = parser.parse_args()
    rom = NdsRom(args.rom)
    assert rom.u32(0x02111ABC) == 0x55555556
    cases = 0
    for base in (1, 3, 2048, 4096, 6144, 8191):
        for mode in range(4):
            for resistance in (0, 1, 2):
                for drowsy in (0, 1, 2):
                    for poison in (0, 1, 2):
                        for x, y in ((4096, -4096), (1, -1), (8191, -8191), (0, 0), (3001, -2011)):
                            observed = MovementArm(rom, base, mode, resistance, drowsy, poison, x, y).run_movement()
                            expected = tuple(expected_component(v, base, mode, resistance, drowsy, poison) for v in (x, y))
                            assert observed == expected, (base, mode, resistance, drowsy, poison, x, y, observed, expected)
                            cases += 1
    print('ROM SHA-256:', rom.sha256)
    print('PASS:', cases, 'movement-status cases executed from original instructions using a limited ARM interpreter.')
    print('Mode 0: drowsy == 1 OR poison != 0 divides by 3 toward zero; resistance == 1 then divides by 2.')
    print('Modes 1/3: base x2, ignoring drowsy/poison; resistance == 1 still halves.')
    print('Mode 2: direction x3, ignoring base, resistance and drowsy/poison.')
    print('Scope: fixed-point arithmetic and status branches only. No terrain, AI, Unity or full hardware execution.')


if __name__ == '__main__':
    main()
