"""Extract numeric encounter/clock evidence from the supplied YDIK ROM.

No ROM payload or graphical assets are exported. Static table and instruction
checks do not claim a full emulator playthrough or native RNG frequency.
"""
import argparse
import collections
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom

p = argparse.ArgumentParser()
p.add_argument("rom", type=Path)
p.add_argument("--output", type=Path, required=True)
args = p.parse_args()
image = NdsRom(args.rom)

def cstring(address):
    result = bytearray()
    for i in range(128):
        value = image.u8(address+i)
        if value == 0:
            return result.decode("ascii")
        result.append(value)
    raise ValueError("Unterminated map resource string")

clock_constants = [image.u32(0x020c7f6c+i*4) for i in range(5)]
assert clock_constants == [4, 8, 24, 60, 400]
# Verify the decisive raw ARM instructions, in addition to readable LLVM output.
instructions = {
    0x0211daf4: 0xe0802104,  # table index = season + map * 4
    0x0211a268: 0xe3a01016,  # closing hour 22
    0x0211a278: 0xe0803184,  # deadline = current minutes + 60 * 8
    0x0211a27c: 0xe1530001,  # compare to 22 * 60
    0x0211a280: 0x81a03001,  # unsigned greater => clamp
    0x0211a294: 0xe5823018,  # store hunt deadline
}
for address, expected in instructions.items():
    actual = image.u32(address)
    assert actual == expected, (hex(address), hex(actual), hex(expected))

records = []
high_bit_entries = 0
for index in range(128):
    address = image.u32(0x020cba20 + index*4)
    population = image.u16(address)
    count = image.u16(address+2)
    assert population in (6, 8, 10, 12) and 0 < count < 100
    entries = []
    for i in range(count):
        packed = image.u16(address+4+i*2)
        high_bit_entries += bool(packed & 0x8000)
        entries.append({"speciesId": packed & 0xfff, "baseWeight": (packed >> 12) & 7,
                        "rawPacked": packed})
    map_id, season = divmod(index, 4)
    map_record = 0x020c9fbc + map_id*88
    records.append({"tableIndex": index, "mapVariantId": map_id,
                    "regionPairIndex": map_id//2, "seasonIndex": season,
                    "mapResource": cstring(image.u32(map_record+4)),
                    "recordAddress": hex(address), "basePopulation": population,
                    "entries": entries})

result = {
    "romSha256": image.sha256,
    "evidenceKind": "static table extraction and verified ARM instruction words; not full emulation",
    "clock": {"seasonsPerYear": 4, "daysPerSeason": 8, "hoursPerDay": 24,
              "minutesPerHour": 60, "nativeClockInterval": 400,
              "clockIntervalUnitStatus": "Raw timer conversion traced separately; help rounds day to 10 minutes",
              "seasonExpression": "floor(totalGameMinutes / 11520) % 4",
              "dayWithinSeasonExpression": "floor(totalGameMinutes / 1440) % 8"},
    "huntDeadline": {"expression": "min(departureMinuteOfDay + 480, 1320)",
                     "initializer": "0x0211a238", "endCheck": "0x0211a6bc"},
    "encounters": {"selector": "mapVariantId * 4 + seasonIndex", "pointerTable": "0x020cba20",
                   "populationFrequency": dict(sorted(collections.Counter(r["basePopulation"] for r in records).items())),
                   "variantMeaning": "Map variants pair by floor(id/2); exact variant labels need gate-selection trace",
                   "weightAdjustment": "max(baseWeight - (regionalSpeciesPressureByte >> 1), 0)",
                   "weightFunction": "0x0211eea4", "rows": records},
    "limits": ["Species-to-ProjectZ-animal mapping is not present in the ROM.",
               "Stored base weights are modified by runtime regional ecology before drawing.",
               "No full emulator, RNG-distribution measurement, or elapsed-time replenishment trace was run."]
}
args.output.parent.mkdir(parents=True, exist_ok=True)
args.output.write_text(json.dumps(result, indent=2, ensure_ascii=False)+"\n", encoding="utf-8")
print("ROM SHA-256:", image.sha256)
print("PASS: clock constants and 6 decisive ARM instruction words checked.")
print("PASS: 128 encounter rows extracted; population frequencies:", result["encounters"]["populationFrequency"])
print("PASS: first map four season counts:", [r["basePopulation"] for r in records[:4]])
print("Packed entries with bit15 set:", high_bit_entries)
for map_id in range(32):
    rows = records[map_id*4:map_id*4+4]
    print("MAP", map_id, rows[0]["mapResource"], "counts", [r["basePopulation"] for r in rows])
print("Saved:", args.output.resolve())
