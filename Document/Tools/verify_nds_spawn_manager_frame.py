"""Bounded original manager update evidence for N7, not a no-respawn proof.

Executes ARM manager 0x02064FC8 and its real counter reset. Existing-object
updates are recorded delegates; their bodies are intentionally NOT emulated.
No game/Unity source is modified and no ROM bytes are exported.
"""
import argparse
import datetime
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm
from verify_nds_bomb_controller import BombArm, CTRL


class ManagerArm(BombArm):
    def __init__(self, rom):
        Arm.__init__(self, rom, [], 0)
        self.updated = []

    def call(self, address):
        if address == 0x020659F8:
            self.r[15] = address  # Execute the actual reset, not a stub.
        elif address == 0x02064100:
            self.updated.append((self.r[0], self.r[1]))
        else:
            raise AssertionError('Unmodeled call ' + hex(address))


def direct_calls(rom, start, end):
    calls = []
    for pc in range(start, end, 4):
        w = rom.u32(pc)
        if w & 0x0F000000 != 0x0B000000:
            continue
        displacement = w & 0xFFFFFF
        if displacement & 0x800000:
            displacement -= 0x1000000
        calls.append({'pc': hex(pc), 'target': hex(pc + 8 + 4 * displacement)})
    return calls


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rom')
    parser.add_argument('--output', default='Document/Validation/Nds_Spawn_Manager_Frame_2026-11-26.json')
    args = parser.parse_args()
    rom = NdsRom(args.rom)
    # Verify the actual hunting-frame route and typed object virtual calls.
    assert rom.u32(0x02120C70) == 0xEBFD10D4
    assert direct_calls(rom, 0x02064FC8, 0x02065010) == [
        {'pc': '0x2064fd4', 'target': '0x20659f8'},
        {'pc': '0x2064ffc', 'target': '0x2064100'},
    ]
    assert rom.u32(0x0212CE6C) == 0x0210EDFC
    assert rom.u32(0x0212CF44) == 0x0211097C
    # Resolve the ordinary-hunt object's indirect update through its producer.
    assert rom.u32(0x0211F168) == 0xE3A01002  # Init selects manager mode2.
    assert direct_calls(rom, 0x0211F16C, 0x0211F170)[0]['target'] == '0x2064ec8'
    assert rom.u32(0x02064EC8) == 0xE580110C  # manager+10C = selected mode.
    assert rom.u32(0x02065254) == 0xE59A110C  # List creator loads that mode.
    assert direct_calls(rom, 0x02065258, 0x0206525C)[0]['target'] == '0x2063cac'
    assert rom.u32(0x02063CB8) == 0xE58466F4  # Constructor stores object type.
    assert direct_calls(rom, 0x02064038, 0x0206403C)[0]['target'] == '0x210ebf8'
    assert rom.u32(0x0206403C) == 0xE5840704  # Hunt parent stored in +704.
    assert rom.u32(0x0210EC54) == 0x0212CE60
    assert rom.u32(0x020641F8) == 0xE591100C
    assert rom.u32(0x020641FC) == 0xE12FFF31
    cases = [([], 'empty'), ([(i, 0) for i in range(32)], 'all-existing'),
             ([(i, i % 2) for i in range(32)], 'mixed-existing-gates')]
    for slot in range(32):
        for marker in (0, 1, 0xFFFFFFFF):
            cases.append(([(slot, marker)], 'single-slot'))
    results = []
    for frame_flag in (0, 1):
        for slots, name in cases:
            machine = ManagerArm(rom)
            for i in range(32):
                machine.write(CTRL + 0xC + i * 4, 0)
            for slot, marker in slots:
                obj = 0x03200000 + slot * 0x1000
                machine.write(CTRL + 0xC + slot * 4, obj)
                machine.write(obj, marker)
            before = [machine.read(CTRL + 0xC + i * 4) for i in range(32)]
            expected = [(0x03200000 + slot * 0x1000, frame_flag)
                        for slot, marker in slots if marker == 0]
            for frame in range(3):
                machine.updated.clear()
                machine.write(CTRL + 0x120, 73)
                machine.r[1] = frame_flag
                machine.execute(0x02064FC8)
                assert machine.updated == expected, (name, slots, machine.updated, expected)
                assert machine.read(CTRL + 0x120) == 0
                assert before == [machine.read(CTRL + 0xC + i * 4) for i in range(32)]
            results.append({'kind': name, 'frameFlag': frame_flag, 'slots': slots,
                            'delegatedSlots': [slot for slot, marker in slots if marker == 0],
                            'frames': 3, 'registryUnchanged': True})
    output = {
        'executedUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'romSha256': rom.sha256, 'passed': True, 'cases': len(results),
        'managerFrames': len(results) * 3, 'results': results,
        'verifiedRoute': [
            'hunt frame 0x02120C70 -> 0x02064FC8',
            'manager loops exactly 32 slots at manager+0xC; null skipped',
            'existing object first word ==0 -> 0x02064100; other value skipped',
            'object type+0x6F4==1 -> object+0x700 vtable+0xC (0x02064138)',
            'object type+0x6F4==2 -> object+0x704 vtable+0xC (0x020641FC)',
            'hunt init0x0211F168 selects mode2 -> manager+10C -> list creator -> object+6F4',
            'type2 constructor0x02064038 calls0x0210EBF8 -> stores parent at object+704',
            'known hunt parent vtable0x0212CE60 slot+0xC=0x0210EDFC',
            'known hunt child vtable0x0212CF38 slot+0xC=0x0211097C',
        ],
        'scope': 'Original fixed-slot manager ARM and counter reset execute. Its existing-object calls are recorded delegates. The virtual routes are static instruction/table observations, not executed callee bodies.',
        'unresolved': [
            'The mode2 +704 parent binding is statically resolved; alternate mode1 +700 is not claimed as ordinary hunt.',
            'Actor/parent FSM and other frame callbacks can mutate existing species/active slots; not ruled out.',
            'Other registration/removal/reactivation writers and computed aliases remain untraced.',
            'Capture, map exit, game-hour change and long running hardware gameplay are not simulated by these controlled slot fixtures.',
        ],
        'verdict': 'N7 remains UNVERIFIED. This manager itself has no empty-slot replenishment branch; the entire hunt has not been proven to lack respawn.',
    }
    destination = Path(args.output)
    destination.write_text(json.dumps(output, indent=2) + '\n', encoding='utf-8')
    print(f'PASS {len(results)} manager layouts / {len(results)*3} ARM frames; N7 remains UNVERIFIED.')


if __name__ == '__main__':
    main()
