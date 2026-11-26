# NDS mine, capture trap and wire follow-up — 2026-11-26

Role: programmer / original-code investigation. This document supports the planner's fixed F3/F4 requirements; it does not assign a score.

Source: user-supplied YDIK ROM, SHA-256 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`. ARM9 and overlay0 are inspected in place. No ROM or assets have been copied to this repository. Runtime files were not modified by this investigation.

Verification: `Document/Tools/verify_nds_trap_wire_native.py`, run with offline Python `-I -S`, passes **56 exact instruction guards**, all 3 capture-controller state table entries, 6 wire lengths, mine/magnet/spark arrays and **4 native sprite contact rectangles**. Output: `Document/Validation/Nds_Trap_Wire_Native_2026-11-26.json`. These are static source guards, **not native ARM execution or a Unity gameplay test**.

## Confirmed mine flow

| Rule | Original evidence |
| --- | --- |
| Pool size 10, slot stride 248 | `0x02127C50..27C64`; allocator rejects count >=10 at `0x02128610..28618` |
| Stock decrements after successful placement | `0x02128960..2896C`; full pool returns before decrement |
| No armed TTL | state3 dispatch at `0x02128018` goes directly to the update tail `0x021285B0` |
| Strict rectangular contact | `0x021289C8..28A54`: animal X/Y point is strictly inside mine sprite halfwidth/halfheight; edge contact is excluded |
| Dimensions come from sprite metadata | `0x02127DF8..27E24`: `0x02047260` / `0x0204722C` results divided by 2 |
| Contact starts state4 | `0x02128A30..28A34` |
| First update after contact starts state6 and resets a shared u16 counter | `0x0212806C..280A4` |
| Next state6 update sends event53, kind2 | `0x021280AC..28110`: increment counter; if !=0, set state7 and broadcast |
| Damage reaches every eligible actor in the explosion area | event53 receiver calls `0x021121A0` with radius96 and enters state15; damage handler `0x02115FAC..1601C` uses kind2 |
| Mine resistance | `GetResistance(index7)` at `0x02115FB4..15FBC`, table index `max(0, resistance-1)` |
| Damage | normal `[50,30,10]`, huge `[70,40,10]`; `floor(maxHP/100)*percent`, table `0x020C93F7 + subtype*20` |

A single mine thus has a **2-controller-update contact-to-damage sequence**. It must not deal instant damage only to the first animal. The counter belongs to the shared controller, so simultaneous slot ordering should remain explicit. The explosion's render particles may continue after the damaging event; exact pool reclamation is not yet transcribed into the executable guard.

The generic catalog bytes mine+4=`15/45`, mine+6=`32/64` are **not established as TTL or contact diameter**. Using those values for those purposes would be an unsupported inference.

## Confirmed capture-trap / DigiPrison flow

A capture controller represents **one installable trap**. Initializer `0x02128BD4` allocates 2 render objects for CaptureTrap and 4 for DigiPrison. These are sprite parts, **not 2/4 installable trap slots**.

The state table at `0x0212DEE8` is:

| State | Transition | Entry | Behavior |
| --- | --- | --- | --- |
| 0 inactive | `0x02128E38` | `0x0212906C` | Only this transition handles event26 placement and stock |
| 1 installed | `0x02129090` | `0x02129098` | Transition always returns -1; further placements ignored |
| 2 holding | `0x021290D0` | `0x02129124` | Visual update then -1; no countdown or additional placement |

- Installation first validates stock and map (`0x02128E38..28EC4`), then decrements stock (`0x02128EC8..28EDC`). Stock is a saved u16 at player+`0xA80 + subtype*2`.
- Contact `0x02128DA8..28E24` uses strict rectangle bounds based on the trap's sprite dimensions. It does not add the animal's body radius.
- First contact stores the animal ID at controller+`0x4C`, enters trap state2, and returns -2. Other contacts return that stored ID rather than claiming another target.
- Animal helper `0x0211249C..12520` enters **state16** and records trapped flag+`0x1D0` on the -2 result.
- State16 entry `0x02116180..161E4` records the trap center as the target. Transition `0x02116058..1617C` advances toward that center by exactly **1 native pixel per update** (60 px/s at 60 Hz): vector difference at `0x0211609C`, Q12 unit normalization at `0x021160C4`, direct vector addition at `0x021160D4`, without another speed multiplier. Once integer distance squared is **<4**, it stops, sets **creature+0x4F8=1**, and waits for event22. HP is not checked in this readiness path.
- The previously identified hand controller `0x0211706C..17108` handles animal touch event105. If the touched creature has +`0x4F8!=0`, it sends **event22**; otherwise it sends event33 (disturbance).
- State16 receiving event22 returns **state12** (`0x0211615C..16170`). State12 entry `0x0211553C..15604` performs collection. If trapped flag+`0x1D0` is nonzero, it calls `0x02128E28`, which moves the trap controller back to state0. Thus **collecting the animal consumes/removes that installed trap**.

Confirmed sequence: **enter trap -> move to its center -> Hand-ready regardless of HP -> Hand touch -> collect and remove trap**.

No automatic 60-second expiry or arbitrary hold timeout appears in this controller/state16 flow. No stock is consumed when trying to place while state1/2 is already active. Simultaneous multiple trap types are a ProjectZ loadout adaptation: the original controller stores one selected subtype.

## Confirmed wire flow and further differences

- Two slots, 36 bytes per slot; active state=5. All types share the controller's selected subtype.
- Max lengths: `[64,128,64,128,64,128]` native pixels, table `0x020C949C + subtype*24`. Minimum validity is **length² >1024**, i.e. strictly >32 (`0x02127334..27338`).
- On valid placement, slot counter starts at600 (`0x02127430`), active update subtracts1 and removes only when negative (`0x021274C4..274D4`): **601 active updates**, not 600.
- Stock is saved u16 player+`0xA58 + subtype*2`, decremented when state4 becomes installed (`0x02127440..27468`).
- When both slots are active, a new stroke-start event removes the older slot immediately, using the inverse of controller+`0x38` (`0x02126E70..26EA0`). Cancellation/invalid endpoints do not restore that old wire. Transactional replacement only after a new valid wire is a ProjectZ behavior difference.
- Collision `0x02126C4C..26D44` checks active-slot bounds against the animal's 2D width/height, then tests line intersection against its horizontal baseline segment via `0x02065F50`. Magnet subtypes2/3 halve width and height before this test. A 3D point-to-line radius test is not the native algorithm.

### Magnet effect: 27 is not a release timeout

`0x021120E8..1211C` reads resistance index12, loads `[27,0,0]`, multiplies by60, and stores +`0x1B8`. Movement response `0x02111910..1197C` sends raw resistance0/1/2 with HP>0 to **state13**, while raw3 is immune.

State13 transition `0x02115620` compares its timer to +`0x1B8`, but exceeding it only resets the timer and toggles sprite+`0x6DC` (`0x0211563C..15658`). It does **not release** the actor. Normal release is at `0x02115804..1581C`: `0x02126C1C` returns -1 only when **no active wire remains**, then state1 is selected. Other tool events may interrupt state13 earlier. Therefore raw resistance2 is still held despite its table byte being0, and a fixed 27-second timed freeze is not an equivalent rule.

### Spark effect includes reaction and stun

`0x02112120..12184` uses resistance index10 and percentages `[20,10,0]` with `floor(maxHP/100)*percent`; it returns result3 even for zero damage. Movement response `0x02111988..11A18` sends raw resistance0/1/2 with HP>0 to **state14**, while raw3 is immune.

State14 entry `0x02115A68` sets a30-update shake counter through `0x0210F5BC`, selects animation6 and an effect sprite. The counter is decremented once by `0x0210F54C..0F554`; when zero, `0x02115864..15884` selects state17. State17 entry `0x021163B0..163E8` sets **(raw RNG178 %10 +20)*60**, giving20..29 seconds of stun. Transition `0x0211638C..163A4` decrements this counter and returns state1 at zero. Other tool/HP events can interrupt the state.

A per-animal/per-wire permanent 'already triggered' hash set has no direct native counterpart in this collision/helper path. Exact repeat contact scheduling needs the complete movement-state integration, not a guessed cooldown.

## Native contact rectangles resolved from sprite metadata

The controllers cache unscaled sprite dimensions from `0x02047260` (width) and `0x0204722C` (height), then halve them. Those getters resolve the current NCER cell with `0x0202D1E8` and subtract signed bbox max/min extents. Asset initialization explicitly selects animation0 at `0x02046D1C`. Its NANR first frame references NCER cell0 for all four assets below.

| Original asset stem | Cell0 bbox minX/minY/maxX/maxY | Full W/H | Cached halfW/halfH |
| --- | --- | --- | --- |
| `e002_hunt_smallmine` | -15, -9, 17, 7 | 32, 16 | **16, 8** |
| `e002_hunt_hugemine` | -15, -13, 17, 11 | 32, 24 | **16, 12** |
| `e002_hunt_digicach` | -15, -15, 17, 9 | 32, 24 | **16, 12** |
| `e002_hunt_digiprison` | -23, -15, 33, 17 | 56, 32 | **28, 16** |

The logical contact rectangle is centered on the object's native X/Y coordinate using the cached halves; the asymmetric original sprite bbox is not carried into the contact offset. Edge contact is rejected. For normal nonnegative native map coordinates this is `abs(dx)<halfWidth && abs(dy)<halfHeight`. Capture uses unsigned bound comparisons; mines use signed comparisons, so out-of-map negative coordinates need deliberate handling if reproducing integer edge behavior.

The verifier parses only the supplied ROM's NANR/NCER metadata in memory and records numeric bounds. It does not extract or redistribute art files. Confirmed dimensions should replace the arbitrary body-radius contact test, with the 3D planar coordinate adaptation documented separately.
## Scope left unresolved

1. The 3D-to-native coordinate mapping for the now-confirmed sprite contact rectangles.
2. Complete simultaneous tool-event ordering, wire destruction/replacement effects, sprite timing and pool reclamation.
3. Original loadout-wide inventory data; a blanket initial stock5 is an authored starting configuration, not ROM evidence.
4. Mine+4/+6 and trap catalog bytes not used by the traced controller paths.
5. Original ARM boundary execution and real Unity player-input tests. The static guard passing does not satisfy these independently.

Runtime ownership remains with the main gear programmer. Findings were sent to the team lead and gear programmer as they were confirmed.
## Mine capacity is retained through explosion cleanup

Further investigation resolves a previously open F4 difference: event53 does **not** immediately return the mine placement slot. `0x02127FDC` scans ten slots in index order. State4 performs contact setup and advances to6; the following state6 update (`0x021280AC`) advances to7 and broadcasts event53 kind2. State7 emits and updates particles, then moves to8 after the shared counter exceeds40. State8 `0x02128494..285AC` clears finished render entries and waits until all five first-group sprites, three second-group sprites and twenty particle entries are inactive. Only then does it set slot phase1 (free) and decrement controller+0x34 active count.

Placement `0x021285F4` requires stock>0, active count<10, and a phase1 slot. It chooses the first free index, increments active count, sets phase2, resets the shared u16 counter at controller+0x10, initializes effects, and decrements stock (`0x02128960..2896C`). The update wrapper `0x02127E40` handles outer events before slot updates, so successful placement then arms phase2->3 in that same wrapper. A full pool continues to reject placement after damage until a slot finishes cleanup. Several simultaneous exploding slots, and new placement while another is exploding, interact through that shared counter.

Contact helper `0x021289C8` scans only phase3 slots and accepts strict centered AABB bounds. It changes the first hit to4 and returns1; edge contact and later slots are skipped. Phase5 is a no-op in the observed slot jump table and no entry path has been established.

Both smallmine and hugemine NANR metadata agree: sequence0 `[15,15]` loop; sequence1 `[15]` one-shot; sequences2/3/4 `[5,5,6,6,7,7]` one-shot. These are numeric animation metadata only. The original SDK/render order, emission schedule and shared counter determine actual reuse time; a guessed constant cleanup duration is not supported.

`verify_nds_mine_release.py` independently executes the original state8 cleanup and allocation gate for **180 cleanup + 41 allocation cases**. Output: `Document/Validation/Nds_Mine_Release_2026-11-26.json`. Particle-completion bits are fixture inputs in this limited oracle, so it establishes release/allocation conditions but not elapsed lifetime. The bomb/controller programmer owns the subsequent complete mine FSM + SDK timing oracle and production helper; see their separately reported result before claiming F4 parity.