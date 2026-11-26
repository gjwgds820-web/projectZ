"""Bounded dynamic watch of INNER+6C/+70/+74 through original manager/parent.

This verifies observed writes in controlled native execution. It cannot prove
that no unexecuted code path ever changes the stored vector.
"""
import datetime
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import verify_nds_support_lure as support
from verify_nds_common_order import CommonArm, NdsRom, INNER, PARENT, VIS
from native_enclosure_oracle import signed

MANAGER = 0x03020000


class WatchArm(CommonArm):
    def __init__(self, rom, state, hp=100):
        self.watch_enabled = False
        self.origin_writes = []
        self.motion_writes = []
        self.called = set()
        super().__init__(rom, state, hp)

    def write(self, address, value):
        if self.watch_enabled:
            entry = dict(frame=self.frame, pc=hex(self.r[15] - 4),
                         address=hex(address), value=signed(value))
            if INNER + 0x6C <= address < INNER + 0x78:
                self.origin_writes.append(entry)
            elif address in (INNER + 0x60, INNER + 0x64, INNER + 0x68,
                              VIS + 0x24, VIS + 0x28, VIS + 0x2C):
                self.motion_writes.append(entry)
        return super().write(address, value)

    def call(self, address):
        self.called.add(address)
        if address in (0x02110E54, 0x02064B38, 0x02087468, 0x02112044,
                       0x0211246C, 0x0211249C, 0x020659F8, 0x02064100,
                       0x0210EDFC, 0x02002740, 0x0200284C, 0x020027B8):
            self.r[15] = address
        elif address == 0x0207BE18:
            self.r[0] = 0  # Controlled terrain category: ordinary ground.
        elif address in (0x0207BD50, 0x0207BD58):
            self.r[0] = 256  # Controlled map dimensions, not original map data.
        elif address == 0x02046E9C:
            pass  # Sprite presentation callback; original state code still runs.
        else:
            super().call(address)

    def stored(self):
        return [signed(self.read(INNER + offset)) for offset in (0x6C, 0x70, 0x74)]

    def position(self):
        return [signed(self.read(VIS + offset)) for offset in (0x24, 0x28, 0x2C)]


def main():
    rom = NdsRom(sys.argv[1])
    positive = WatchArm(rom, 1)
    positive.r[4] = INNER
    positive.r[1] = 0
    positive.watch_enabled = True
    old = support.CTRL
    support.CTRL = INNER
    try:
        positive.execute(0x0211083C, 0x02110848)
    finally:
        support.CTRL = old
    assert [w['pc'] for w in positive.origin_writes] == ['0x211083c', '0x2110840', '0x2110844']
    cases = []
    definitions = [(state, -1) for state in (1, 2, 3, 4, 6, 8, 9, 10, 11, 15, 17, 18, 19)]
    definitions += [(8, 18), (8, 20)]
    for route in ('parent', 'manager'):
        for initial in ([0, 0, 0], [13 * 4096, -7 * 4096, 2 * 4096]):
            for state, event in definitions:
                machine = WatchArm(rom, state)
                for offset, value in zip((0x6C, 0x70, 0x74), initial):
                    machine.write(INNER + offset, value)
                machine.write(VIS + 0x24, 100 * 4096)
                machine.write(VIS + 0x28, 100 * 4096)
                machine.write(INNER + 0x48, 120 * 4096)
                machine.write(INNER + 0x4C, 110 * 4096)
                if state in (9, 10):
                    machine.write(PARENT + 0x11C, 15)
                if state == 15:
                    machine.write(INNER + 12, 20 | (4 << 16))
                if event >= 0:
                    machine.write(PARENT + 0x18, event)
                machine.write(MANAGER + 0xC, VIS)
                machine.write(VIS, 0)
                machine.write(VIS + 0x6F4, 2)
                machine.write(VIS + 0x704, PARENT)
                machine.write(PARENT, 0x0212CE60)
                machine.watch_enabled = True
                frames = []
                for frame in range(1, 18):
                    machine.frame = frame
                    before = machine.position()
                    machine.r[1] = 1
                    try:
                        machine.invoke(0x02064FC8 if route == 'manager' else 0x0210EDFC,
                                       MANAGER if route == 'manager' else PARENT)
                    except Exception:
                        print('STOP', route, state, event, initial, frame)
                        raise
                    frames.append(dict(frame=frame, state=machine.read(INNER + 8) & 255,
                                       before=before, after=machine.position(),
                                       stored=machine.stored()))
                    assert machine.stored() == initial
                assert not machine.origin_writes
                if state in (2, 3, 8):
                    assert any(f['before'] != f['after'] for f in frames), (route, state, event)
                    assert 0x02110E54 in machine.called or event >= 0
                if route == 'manager':
                    assert {0x02064100, 0x0210EDFC, 0x0211097C} <= machine.called
                cases.append(dict(route=route, initialState=state, event=event,
                                  initialStored=initial, frames=frames,
                                  originWrites=machine.origin_writes,
                                  motionWriteCount=len(machine.motion_writes),
                                  motionWritePcs=sorted({w['pc'] for w in machine.motion_writes}),
                                  called=sorted(hex(a) for a in machine.called)))
    result = dict(
        executedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        romSha256=rom.sha256, passed=True, caseCount=len(cases),
        frameCount=sum(len(case['frames']) for case in cases),
        positiveControl=positive.origin_writes, cases=cases,
        watched='INNER=parent+0x73C; INNER+0x6C/+0x70/+0x74',
        executedOriginal=['manager0x02064FC8 and object0x02064100 mode2 vtable dispatch',
                          'parent0x0210EDFC, child0x0211097C and generic FSM',
                          'state callbacks covered by the listed fixtures',
                          'movement0x02110E54 and helpers0x02112044/0x0211246C/0x0211249C',
                          'SDK vector arithmetic and ordinary common updates'],
        controlled=['terrain query0x0207BE18 returns0; map dimension getters return256',
                    'sprite/audio/effect callbacks and RNG/outcome inputs inherited from CommonArm',
                    'one mode2 existing object with presentation/visibility flags initialized by this fixture',
                    'initial actor states, stored vector, positions, goals and pending release/break events'],
        conclusion='No watched writes occur in these completed native manager/parent frames, although actual positions and movement vectors change. The original initializer zero stores are detected by a positive control. This supports an untouched-initial-zero interpretation in the covered paths; it does not establish an exhaustive no-other-writer proof.',
        remaining='Other states/events, alternate parent modes, unusual renderer/visibility branches, out-of-map and social interactions, other runtime mutation/alias paths and real hardware gameplay remain outside this bounded watch.')
    destination = Path('Document/Validation/Nds_Recoil_Origin_Watch_2026-11-26.json')
    destination.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    print(f'PASS {len(cases)} completed cases / {result["frameCount"]} native frames; 0 watched writes, positive initializer writes=3.')


if __name__ == '__main__':
    main()
