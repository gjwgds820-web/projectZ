"""Original eating-state interruption boundaries, fixture RAM and actual ARM code.
No ROM or visual assets are copied. Does not execute the global game scheduler.
"""
import argparse, hashlib, json, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_food_animation import AnimationMachine


def run_case(rom, frame, latch, event, remaining, fullness, active, position):
    m = AnimationMachine(rom)
    actor, parent, species, stats, food, sprite, sequence, frames = range(0x03010000, 0x03018000, 0x1000)
    for offset, value in ((0x18, event), (0x30, parent), (0x34, stats), (0x38, species), (0x40, sprite), (0xA4, food)):
        m.store(actor + offset, value)
    m.store(actor + 0xE, latch, 1)
    m.store(sprite + 0x70, frames + frame * 8)
    m.store(sprite + 0x8C, sequence)
    m.store(sequence + 0xC, frames)
    m.store(species + 0xC, 3)
    m.store(species + 0x1C, 20, 1)
    m.store(stats + 8, fullness)
    m.store(food + 0xD4, remaining)
    m.store(food + 0xD8, active)
    # Native world positions: deliberately change actor position only; food remains at zero.
    m.store(sprite + 0x24, position * 4096)
    m.store(sprite + 0x28, -position * 4096)
    m.store(food + 0x24, 0)
    m.store(food + 0x28, 0)
    state = m.call(0x02113B94, actor)
    bite = frame == 1 and latch == 0
    consumes = bite and active != 0
    expected_remaining = remaining - 1 if consumes else remaining
    expected_fullness = fullness + 1 if consumes else fullness
    early_idle = bite and (active == 0 or remaining <= 1 or expected_fullness >= 20)
    expected_state = 1 if early_idle else 6 if event == 35 else -1
    expected_mark = 1 if expected_state == 6 else 0
    expected_fatigue = 1 if consumes and remaining > 1 else 0
    got = (state, m.load(parent + 0x118), m.load(actor + 0x54),
           m.load(food + 0xD4), m.load(stats + 8), m.load(stats + 12))
    expected = (expected_state, expected_mark, 8 if expected_mark else 0,
                expected_remaining, expected_fullness, expected_fatigue)
    assert got == expected, (frame, latch, event, remaining, fullness, active, position, got, expected)
    before_exit = m.load(actor + 0xA4)
    assert before_exit == food
    m.call(0x02113F2C, actor)
    assert m.load(actor + 0xA4) == 0
    return m.steps


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--rom', default=r'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds')
    parser.add_argument('--out', default='Document/Validation/Nds_Food_Interruption_2026-11-26.json')
    args = parser.parse_args()
    rom = NdsRom(args.rom)
    cases = instructions = 0
    for frame in (0, 1, 2):
        for latch in (0, 1):
            for event in (0, 35):
                for remaining in (1, 2, 10):
                    for fullness in (0, 19):
                        for active in (0, 1):
                            for position in (0, 4, 5, 6, 100, 10000, -100):
                                instructions += run_case(rom, frame, latch, event, remaining, fullness, active, position)
                                cases += 1
    data = {
        'Status': 'PASS', 'Cases': cases, 'OriginalArmInstructions': instructions,
        'RomSha256': hashlib.sha256(Path(args.rom).read_bytes()).hexdigest(),
        'Entry': '0x02113B94', 'Exit': '0x02113F2C',
        'Rules': [
            'Event35 interrupts eating via state6 with nextState8, sets persistent mark, and state5 exit clears food pointer.',
            'No position recheck occurs within the actual state5 transition handler.',
            'A first frame1 bite precedes event35; partial non-full bite then enters reaction6.',
            'Final portion, already inactive food, or reaching fullness on that bite return idle1 before event35 is processed.',
            'Same-frame interrupted partial bite still consumes food and increments fatigue.'
        ],
        'Scope': 'Actual full state5 transition and exit; SDK frame-index, event test, mark setter, child event queuing execute original instructions. Fixture RAM supplies frame, food and actor fields. Not whole-game scheduler, input queue lifetime, Unity integration, or direct reproduction of an arbitrary external teleport.'
    }
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({'Status': data['Status'], 'Cases': cases, 'OriginalArmInstructions': instructions, 'Output': str(out)}))

if __name__ == '__main__':
    main()