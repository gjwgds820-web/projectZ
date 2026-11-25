"""Verify the supplied YDIK rope-trail lifetime from NANR data and ARM anchors.

Standard library only. Uses nds_static.py's ROM hash guard and FNT/FAT reader.
This is static evidence, not execution of ARM code or a full Nintendo DS emulator.
Only interpreted durations, addresses and hashes are written; no ROM payload.
"""
import argparse
import hashlib
import json
from pathlib import Path
import struct

from nds_static import NdsRom


CODE_RANGES = (
    (0x0202D4C4, 0x0202D5D8, "e14691253245b4bfe7407218da7859117ccd6e9b46c3f8737aa549aef4e70e21", "animation end: modes other than 2/4 stop"),
    (0x0202D61C, 0x0202D7D0, "810931de1f8b88db128abce64ee9aafed2aa03594f868c61bdb7268919b02920", "animation advance and duration >= comparison"),
    (0x0202D814, 0x0202D8DC, "9ba7886e0e3e18c82186fcfbd9b8938b89876fd86f6d4ba6be5358448639034e", "controller initialization and zero-time reset"),
    (0x02117820, 0x021178B8, "592f67960300a3f1a3fc66fe78e2e00277c3ac7b46dbe8c4befaa0445595bb3d", "rope-trail update and sample invalidation"),
    (0x02066084, 0x020661AC, "980548a035dfbefed917933a7aab73d330fd4405213bd706c6a8ac97ec5d74ea", "gear type to resource name"),
    (0x0211D724, 0x0211D8FC, "e46cfbfc41abae9a1680de62b16c492703bea60e2acb591d3b877d4e9880f8b8", "selected gear resource loading"),
    (0x0211F004, 0x0211F0FC, "9a5946c92186b3bfc9161590ccfaea0062ed95774988e018fbdfd35304c83a1a", "sprite binding by gear type"),
)

# Small decoded instruction anchors supplement the whole-function hashes.
# These are assertions on the original code, not an implementation of its tick loop.
INSTRUCTIONS = {
    0x020660C4: 0xE5901004,  # selected tier at gear+4
    0x020660C8: 0xE3A00028,  # 40 bytes per rope table row
    0x020660CC: 0xE0020091,
    0x020660D0: 0xE59F00B0,
    0x020660D4: 0xE7900002,  # table[row] points to resource name
    0x02066188: 0x020C8DCC,  # rope table base
    0x0202D840: 0xE3A00A01,  # speed = 4096 (1.0 in fx32)
    0x0202D844: 0xE5840014,  # controller+0x14 = speed
    0x02117844: 0xE28A90A0,  # r9 = sample base + 0xA0
    0x02117850: 0xE3A06A01,  # tick increment = 4096
    0x02117868: 0xE1A01006,
    0x0211786C: 0xEBFCBD8A,  # call sprite advance
    0x02117874: 0xE1A0100B,  # renderer's advance flag = zero
    0x0211787C: 0xEB002652,
    0x02117880: 0xE599000C,  # load sample base+0xAC
    0x02117884: 0xE3500000,
    0x02117888: 0x1A000003,  # skip invalidation while active != 0
    0x0211788C: 0xE58A5104,  # sample identifier = -1
    0x02046EAC: 0xE2800070,  # sprite+0x70 = animation controller
    0x02046EB0: 0xEBFFA009,
    0x0202EEE4: 0xEBFFF9CC,  # call generic animation advance
    0x0202D684: 0xE1D000B4,  # frame duration is uint16 at frame+4
    0x0202D68C: 0xE0410600,  # subtract frame duration << 12
    0x0202D6B0: 0x12800008,  # advance to the next 8-byte frame record
    0x0202D6E4: 0xE1D110B0,  # sequence frame count
    0x0202D6E8: 0xE0821181,
    0x0202D6EC: 0xE1500001,
    0x0202D720: 0xEBFFFF67,  # sequence end handler
    0x0202D7AC: 0xE1D000B4,
    0x0202D7B0: 0xE1510600,  # compare elapsed fixed point >= duration << 12
    0x0202D7B8: 0xAA000000,
    0x0202D588: 0x05900008,  # default playback mode from sequence+8
    0x0202D58C: 0xE3500002,
    0x0202D590: 0x13500004,
    0x0202D594: 0x13A00000,  # mode 1: zero active flag
    0x0202D598: 0x1584000C,
    0x0202D8C0: 0xE5801010,  # reset elapsed time to zero
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sequence_evidence(data, index):
    require(data[:4] == b"RNAN" and data[0x10:0x14] == b"KNBA", "Unexpected NANR layout")
    payload = 0x18
    count, total_frames, sequence_offset, frame_offset, content_offset = struct.unpack_from("<HHIII", data, payload)
    require(count == 7 and total_frames == 34 and index < count, "Unexpected rope animation bank")
    at = payload + sequence_offset + index * 16
    frames, first_frame, kind, playback, offset = struct.unpack_from("<HHIII", data, at)
    duration_offsets = [payload + frame_offset + offset + i * 8 + 4 for i in range(frames)]
    require(all(0 <= d <= len(data) - 2 for d in duration_offsets), "Frame record outside resource")
    durations = [struct.unpack_from("<H", data, d)[0] for d in duration_offsets]
    require((frames, first_frame, kind, playback) == (10, 0, 0x10000, 1), "Unexpected rope sequence configuration")
    require(durations == [2] * 10, "Rope sequence is no longer ten two-tick frames")
    return dict(index=index, sequenceFileOffset=hex(at), frameDurationFileOffsets=[hex(d) for d in duration_offsets],
                frameCount=frames, firstFrame=first_frame, playbackMode=playback, frameDurations=durations,
                totalTicks=sum(durations), expiresOnAdvance=20)


def verify(filename):
    rom = NdsRom(filename)
    code = []
    for start, end, expected, meaning in CODE_RANGES:
        actual = hashlib.sha256(rom.read(start, end - start)).hexdigest()
        require(actual == expected, "Code range changed: " + hex(start))
        code.append(dict(start=hex(start), endExclusive=hex(end), sha256=actual, meaning=meaning))
    for address, expected in INSTRUCTIONS.items():
        require(rom.u32(address) == expected, "Instruction anchor changed: " + hex(address))

    variants = ("nomalrope", "hardrope", "digirope")
    gear_rows = []
    for tier in range(12):
        address = 0x020C8DCC + tier * 40
        name = rom.read(rom.u32(address), 80).split(b"\0", 1)[0].decode("ascii")
        require(name == "e002_hunt_" + variants[tier % 3], "Unexpected rope resource mapping")
        gear_rows.append(dict(tier=tier, tableAddress=hex(address), resource=name))

    resources = []
    for variant in variants:
        path = "common/e002_hunt_" + variant + ".nanr"
        file_id = rom.file_paths[path]
        start, end = struct.unpack_from("<II", rom.raw, rom.fat_offset + file_id * 8)
        data = rom.file_by_id(file_id)
        resources.append(dict(path=path, fileId=file_id, romFileStart=hex(start), romFileEndExclusive=hex(end),
                              sha256=hashlib.sha256(data).hexdigest(), sequences=[sequence_evidence(data, i) for i in (0, 1)]))
    return dict(romSha256=rom.sha256, scope="Static NANR parsing plus ARM instruction/function fingerprints; ARM code was not executed.",
                conclusion="Both rope-trail animation sequences expire on the 20th advance from zero animation time.",
                durationNativeUpdates=20, speedFx32=4096, advanceFx32=4096,
                timingLimit="This proves update count, not wall-clock frequency or full-game input/update ordering.",
                sampleLayout=dict(spriteOffset="0x30", animationControllerOffsetInSprite="0x70", activeFlagOffsetInController="0xC",
                                  activeFlagOffsetInSample="0xAC", sampleStride=216, maximumSamples=20),
                checkCounts=dict(ropeTierMappings=12, resourceSequences=6, instructionAnchors=len(INSTRUCTIONS), functionFingerprints=len(code)),
                gearRows=gear_rows, resources=resources, codeEvidence=code,
                instructionAnchorAddresses=[hex(a) for a in INSTRUCTIONS])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    result = verify(args.rom)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print("PASS: 12 rope resource mappings, 6 sequences, 37 instruction anchors and 7 function fingerprints.")
    print("Static lifetime: 20 native updates; no native-code execution or wall-clock claim.")
    print("Report:", args.output)


if __name__ == "__main__":
    main()
