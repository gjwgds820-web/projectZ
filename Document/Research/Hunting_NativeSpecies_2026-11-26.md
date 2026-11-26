# Native species profiles and presentation substitution — 2026-11-26

Role: programmer. This records implementation evidence and remaining limits; it is not a final parity score.

## Data path

`NOAH_HuntingSpecies.xlsx` → real `DataTable/xlcsToJson/Build/JSONConverter.exe` → `DataTable/Json/NOAH_HuntingSpecies.xlsx.json` → `Client/Assets/ProjectZ/Resources/Tables/NOAH_HuntingSpecies.json`.

All **142 species IDs occurring in the 128 original encounter tables** are represented. The original species ID, ASCII internal name, resource key, numeric stage, capacity cost, HP growth band, speed float, individual-trait distribution, trait speed affinities, attribute bit mask, capture rank and all 13 resistance bytes are preserved. This is the complete native encounter-species catalog, not the full non-hunting encyclopedia (egg/debug/non-encounter records are excluded).

Source image SHA-256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`. Species base `0x020C0894`, stride 132. No original ROM payload, sprites, models, music or scripts are exported to the repository.

| Field | Source | Runtime interpretation |
|---|---|---|
| Species ID/name | Row index / +0x00 string pointer | `nds_NNN`, original name and `[NDS #id]` in label/log |
| Stage | +0x0C u32 | Original numerical stage 1–5 |
| Attribute | +0x18 u32 | Bit mask: 0,1,2,4,8,16,32,64,128 |
| Capacity | +0x1D u8 | Exact species cost: 12,14,16,18,20,24,32 |
| Speed | +0x2C float32, +0x48/+0x4C trait affinity | Q12 round((speed − 0.3) × affinity × 4096) |
| HP band | +0x30 u16; growth table 0x020C9528 | Base + 10 × (stream183 raw % slots) |
| Reactions | +0x70..+0x7D | Capture rank, rope resistance, then gun/bomb/families through magnet |

## Individual initialization

`0x02061648..0x02061724` uses raw stream181. Distribution classes 1/2/3 have rare overrides; classes 0 and 4 use raw % 8. Each individual obtains a fresh trait.

`0x02061794..0x0206181C`: HP base is growth[band]; slots = ((growth[min(band+1,24)] − base) / 2) / 10, with integer divisions. HP is base + 10 × (stream183 raw % slots). Each additional same-species encounter gets a new individual initialization, not a reference to the previous animal's authored stats.

`0x02110B7C..0x02110E20`: subtraction is **speed − 0.3**, not multiplication by 0.3. Primary trait multiplier is the stored floating value 1.4299999475479126, secondary multiplier 2, otherwise 1. Q12 rounding is applied before conversion to ProjectZ world units. World scale uses the rope's native-pixel conversion and 60 native ticks/s.

`0x02110514..0x021105D4` reads actual species cost +0x1D. `HuntingCaptureTarget.Configure` now replaces the generic stage fallback with this exact cost; legacy authored fixtures still use their old fallback.

## Native initial population

`NdsNativePopulation` implements the regular-hunt branch at `0x0211DD18..0x0211DFF4`:

- Build native weighted tickets from the selected map/season EncounterEntry rows.
- Draw stream180 raw % ticket count.
- Retry already-used ticket indices during the first 100 attempts; species IDs themselves may repeat through different weighted tickets.
- Species 0x13 requires stream178 raw % 10 == 7 for its base spawn and can never create an additional copy.
- Other accepted species may create one same-species additional individual when stream178 raw % 3 == 0 and created count is below the current target. This expands the target by one.
- Original used-index literal is `[-1,0,...,0]`; extra slots do not write an index. The implementation preserves that detail.

The shared native RNG goes from the local plan into the actual prepared actors. Read-only BuildPlan calls do not change the running session RNG. Console output displays source ID, substituted model, native ticket weight/count, raw rolls, retry number, individual HP/trait/Q12 speed and memory. Weight/count is not mislabeled as final probability because modulo, retry and rare-species gating affect the final distribution.

## Presentation scope and remaining limits

`VisualPrefabKey` cycles deterministically through the 15 existing models to provide visible actors for all 142 source profiles. This is **only a model substitution**, not a claim that ZURUMON is a rabbit or that any animal prefab is the original creature. The existing model's size, collider clearance, animation binding and initial land/sea placement are presentation choices. Original species rules and labels come exclusively from native data. Original models, maps, animation, habitat placement and species-specific art are not reproduced by this change.

Regional ecology pressure starts at zero for each entered hunt; the existing native pressure adjustment formula is retained, but persistent ecology is not implemented. Original tutorial/released-pet special branches and full-game RNG call ordering are outside the implemented regular-hunt path. The lack of time-based replacement spawning is not newly asserted as a proven NDS rule; see the separate lifecycle investigation.

## Verification

- Actual JSONConverter execution and exact row/string/byte comparisons: `HuntingSpecies_Table_Validation.json`.
- `verify_nds_species_profiles.py` executes original ARM branch/integer instructions with a limited interpreter and modeled softfloat/division ABI: **515 trait + 1545 HP + 1136 velocity = 3196 numeric vectors**. All passed. This is function-level evidence, not hardware emulation or an original-game playthrough.
- `HuntingNativeSpeciesValidation.Validate()` checks the oracle vectors against production C#, all 142 profiles through actual `HuntingCaptureTarget.Configure`, all original encounter IDs and 4096 native population draws. Unity execution/result belongs in `HuntingNativeSpecies_Unity_Validation.json`; do not treat creation of the validator as execution.
- Seasonal actual scene BuildPlan validator checks same-species/new-individual extras and protects live actor count, time and RNG reference. Legacy fixture branch keeps its separate reference-equality expectation.


## Fourth revision: eating animation timing

The species workbook now includes `FoodFirstFrameTicks`, `FoodSecondFrameTicks`, `MarkedFoodFirstFrameTicks`, `MarkedFoodSecondFrameTicks`, `FoodFrameCount` and `MarkedFoodFrameCount`. These are numeric metadata decoded from normal NANR sequence14 and marked sequence24, via `Document/Tools/extract_nds_food_timing.py`. No animation asset is copied.

`NdsHunting_FoodTiming.json` preserves all216 non-egg/non-debug species. The hunting workbook joins its142 encounter IDs. Standard two-frame durations are25/31; species93 and131 use31/31 unmarked and31/37 marked. The out-of-encounter species191 has a single marked frame31; frameCount1 and secondFrameTicks0 preserve the absence of a bite frame for future catalog expansion. Per-frame values describe animation updates; the feeding FSM update order and the marked-state selection are independently verified by the movement/gear implementation.

The real converter was rerun after adding all six columns. The profile validator compares all142 rows against the numeric original-animation evidence and checks the values reaching `HuntingCaptureTarget.Configure`.

The rope integration fixture also preserves both markers immediately after redrawing. It rotates only the starting index of its existing closed polygon to a clear screen location, because a fixed right-side start intersected the already-marked Fox and correctly invoked a retouch/pull gesture. Editor.log identified the Fox overstretch inside Draw at the old line328, before the later Rabbit-only snap assertion. No production rope behavior was changed to repair this fixture.


Marked eating uses the persistent rope mark (`Target.IsBound`), matching original actor parent+0x118. Event35 sets it at0x0210F6D8 and rope event20 clears it at0x021143D4..0x021143F4. It is distinct from an active grip, generic escape/capture-attempt state, and HP-zero readiness.

Field equipment receives the hunt's native RNG only in `CommitPreparedSession`, after successful population preparation. The matching CaptureInput is resolved by its exact wildlife-area reference, keeping disposable session fixtures isolated. Assignment does not consume draws; the first field action advances the shared stream. Failed preparation and read-only plan inspection retain the live equipment reference, and the seeded plan validator also checks all217 live stream cursors remain unchanged.


Map-entry light enablement is also committed as a snapshot of the selected supported native variant. `Nds_Lure_Map_Flag_2026-11-26.json` executes the original overlay12 branch for all17 original day/night rows. Its32 supported variant IDs prove the even/odd classification; the duplicated special variant32 remains unsupported. This flag does not follow the current clock or Inspector changes during a hunt. The species/seasonal/departure validators compare all32 original flags, preserve failed-preparation snapshots, and test post-commit hour/variant changes without mutating the live flag.
