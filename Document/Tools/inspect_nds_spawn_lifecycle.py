"""Conservative, read-only call/reference inventory for YDIK spawn lifecycle.

This is static evidence, NOT proof that no hidden respawn path exists. It does
not execute the game, resolve indirect calls, or analyze reuse of existing slots.
"""
import argparse
import datetime
import json
from pathlib import Path
import struct
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rom')
    parser.add_argument('--output', default='Document/Validation/Nds_Spawn_Lifecycle_2026-11-26.json')
    args = parser.parse_args()
    rom = NdsRom(args.rom)
    targets = {
        0x0211D3F8: 'hunting map initialization with encounter selection',
        0x0211F120: 'pre-loop hunting initialization',
        0x02065190: 'instantiate creature list',
        0x02063AAC: 'construct creature object',
        0x02063B7C: 'initialize creature from record',
    }
    references = {hex(t): {'meaning': name, 'branches': [], 'literals': []} for t, name in targets.items()}
    initializer_incoming = []
    for section in rom.sections:
        for offset in range(0, len(section.data) - 3, 4):
            address = section.address + offset
            word = struct.unpack_from('<I', section.data, offset)[0]
            entry = {'section': section.name, 'address': hex(address)}
            if word in targets:
                references[hex(word)]['literals'].append(entry)
            if (word >> 25) & 7 != 5 or word >> 28 == 15:
                continue
            delta = word & 0xffffff
            if delta & 0x800000:
                delta -= 0x1000000
            target = address + 8 + delta * 4
            if target in targets:
                references[hex(target)]['branches'].append(dict(entry, link=bool(word & (1 << 24))))
            if section.name in ('arm9', 'overlay0') and 0x0211D3F8 <= target < 0x0211E394:
                if not (section.name == 'overlay0' and 0x0211D3F8 <= address < 0x0211E394):
                    initializer_incoming.append(dict(entry, target=hex(target)))

    assert initializer_incoming == [{'section':'overlay0','address':'0x211f180','target':'0x211d3f8'}]
    assert references['0x211f120']['branches'] == [{'section':'overlay0','address':'0x2121198','link':True}]
    assert not references['0x211d3f8']['literals'] and not references['0x211f120']['literals']
    ordinary = [entry['address'] for entry in references['0x2065190']['branches'] if entry['section'] == 'overlay0']
    assert ordinary == ['0x211dac0', '0x211e00c', '0x211e114']
    # Initialization is ordered before the main loop. These guards check exact
    # calls in the supplied binary rather than relying on symbolic naming.
    assert rom.u32(0x02121198) == 0xebfff7e0
    assert rom.u32(0x021211a8) == 0xebfc86ad
    result = {
        'executedUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'romSha256': rom.sha256,
        'scannedSections': [s.name for s in rom.sections],
        'skippedCompressedOverlays': [i for i, flags in rom.overlay_flags.items() if flags >> 24 & 1],
        'references': references,
        'incomingBranchesToWholeHuntingInitializer': initializer_incoming,
        'finding': 'The observed ordinary-hunt list construction is in pre-loop initialization. No timer-driven construction call was found in the ordinary hunting overlay.',
        'verdict': 'Unverified for a universal no-respawn claim; no new respawn rule authorized by this evidence.',
        'limitations': [
            'ARM aligned branch/literal patterns are not full control-flow analysis; data can resemble instructions.',
            'Existing creature slot reuse, data mutations, indirect/computed calls, and other modes are not exhaustively resolved.',
            'Physical device/full-emulator normal-hunt timeline not executed.',
            'Temporary hide/reappearance of the same creature is distinct from replacing a captured creature.',
        ],
    }
    out = Path(args.output)
    out.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    print('PASS static lifecycle inventory; timer-driven respawn absence remains unverified.')
    print(out.resolve())


if __name__ == '__main__':
    main()
