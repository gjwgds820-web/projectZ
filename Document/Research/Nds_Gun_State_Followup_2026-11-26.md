# NDS gun event46 state and follow-up audit (2026-11-26)

Role: programmer. Original ROM was supplied by the user and read locally; no ROM bytes are distributed.

- ROM SHA256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.
- Reproduction: Python `-I -S Document/Tools/verify_nds_gun_states.py <user-ROM>`.
- Machine report: `Document/Validation/NdsGunStates_2026-11-26.json`.
- Production integration regression: `HuntingNativeGunStateValidation.ValidatePlay()` (Unity Play required). Passing the Python audit does not imply that the Unity fixture has passed.

## What is directly verified

The limited ARM interpreter executes the original common gun helper `0x02111CBC..0x02111EF0` for 8,100 combinations: three power codes, three resistance multipliers, three effects, four status classes, five controlled raw RNG values, five prior accumulated settings, and three previous pending outcomes. External resistance lookup, random draws, and event predicates are supplied as explicit controlled inputs. Original instructions perform the status choice and arithmetic; expected outcomes are separately calculated by the test. Inputs/results and addresses are exported, never ROM bytes.

The state table `0x0212CF48` has 20 states and32bytes per state. Its four8byte slots are transition, entry, exit, update. Each transition's native address and entry boundary is checked. Each accepted event46 payload branch is executed and calls the original common helper. Absence of the common-helper call in rejected handlers is a static bounded scan; it is not a claim to have emulated every rejected handler's other events.

State9's complete transition is additionally executed with a pending event46 for positive and zero remaining timer. The original queue setter `0x02043424..0x020434D0` is also executed for64three-event sequences using codes46/53/55/58; larger codes replace the slot and equal codes retain their first payload at the common priority128. The generic transition function `0x02043388..0x020433D4` is executed with state9→state9; observed virtual calls are old exit `(9,2)` followed by new entry `(9,1)`. The state9 entry, native parent timer setter, and30original decrement instructions are then executed to establish the repeated-hit example.

## State dispatch matrix

| Native states | Meaning | Event46 |
|---|---|---|
|1,2,3|Idle, walk, fast walk|Accept, then state9|
|4,5|Natural rest, eat|Accept, then state9|
|8|Flee including positive-HP rope-marked/actively dragged animal|Accept, then state9; mark persists|
|9|Existing shot stop|Accept only while timer positive; accumulator increases and entry restarts countdown|
|13|Magnet-wire hold|Accept, leave held state for state9|
|17|Stun|Accept, leave prior stun for state9|
|18,19|Light approach/dwell|Accept, then state9|
|0,6,7|Initial and short reaction phases|No gun common-helper dispatch in their handlers|
|10,11,12|HP0 transition, HP0 READY, collected|No gun common-helper dispatch|
|14,15,16|Spark shock, bomb reaction, trap approach/held|No gun common-helper dispatch|

**Semantic correction:** State11 is HP0 READY, not the general positive-HP rope-pull state. `0x02115400` sets parent`+0x4F8=1`; active positive-HP rope dragging belongs to state8 with the grip flag`+0x84`. Thus rejecting all rope-bound or dragged animals would be incorrect.

Parent`+0x118` is a persistent rope mark set by event35, separate from READY`+0x4F8`. Common gun handling does not clear that mark. A marked animal's deferred gun status must not be canceled simply because a rope mark remains.

Hidden visibility is a parent gate and collected/inactive availability is a ProjectZ adapter guard. Their guard tests are intentionally listed separately from native state dispatch equivalence. ProjectZ does not represent all original short visual reaction states as distinct states.

## Stop countdown and replacement contract

- State data`+0x1B4` is the accumulated **setting**, not remaining duration.
- Power0/1 adds60×multiplier; power2 adds120×multiplier; setting caps900.
- Parent`+0x11C` is the separate countdown, decremented at`0x0210F54C..554`.
- State9 entry`0x02114B60..B78` copies the full accumulated setting into the parent timer.
- Same-state transition still exits/re-enters, so first60 →30ticks pass → second60 gives **120ticks remaining**, not90.
- Expiry`0x02114A14..2C` clears the accumulator and selects saved follow-up. This check occurs before the event46 check. A simultaneous event46 at that exact original dispatch loses to expiry.

Every accepted hit replaces pending state`+0x54`:

|Effect|Follow-up|Other changes|
|Normal|state3 fast walk|Two scaled32767 draws, each `%256-128`, create a nearby destination immediately|
|Sleep|state1 idle even if resisted|Class0/1 sets fatigue to`8*floor(max/10)`; class2 draws stream178 and applies on even; class3 does not change fatigue|
|Stun|state17 if accepted, otherwise state1|Class0/1 accepts; class2 stream179 even accepts; class3 resists|

The stun duration draw occurs when state17 starts, using stream178 `%10+20`seconds; it is not drawn at impact. Sleep and stun are not unioned across hits: later normal or resisted sleep can replace a queued stun. Guns do not directly reduce capture HP.

## Production corrections and regression coverage

Agent now separates accumulated stop and remaining integer60Hz countdown, restarts full accumulation on re-hit, and caps at900ticks. A hit cancels the prior pending outcome and active stun/magnet hold; Gear removes the magnet's per-animal registry entry. Normal gun follow-up uses an ordinary fast-walk destination rather than refuge-seeking capture escape. Marked animals retain the mark and can receive their deferred status. The GunKit owner added Spark/trap-approach guards while keeping positive-HP rope marks eligible.

The area now schedules input (execution order-50) before a60Hz field-controller/actor runner (order-40). Actual `Fire` queues event46 into the actor slot, as do field broadcasts. Actor native ticks decrement the stop counter before dispatch; an expiry consumes the pending event without applying it. Range checks occur inside the winning callback, so a high event outside its range still masks a lower gun event. Direct internal `ApplyHit` remains available for dispatcher/unit fixtures; gameplay uses queued `Fire`.

New Unity fixture calls actual `HuntingGunKit.ApplyHit` on disposable actors in normal/rest/stun/magnet/rope-marked/dragged/light/Spark/trap-approach/trap-held/HP0/hidden/collected states. It checks no HP damage, pending preservation and no native RNG use on rejection, retained rope marks, deferred stun,30/60/120/144FPS stop boundaries,60→30→120 reset and900cap, all status classes with seeded actual native generators, and later-hit outcome replacement. It also calls actual `Fire`, verifies pending half-tick input, checks simultaneous expiry/second-shot suppression and next-tick re-entry, and verifies first equal payload/highest event retention. End-to-end out-of-range field collision is covered by the field programmer's fixture. The existing Gun Effects fixture owned by the gear programmer also calls actual `Fire` for shared-trigger deduplication and cartridge behavior.

## Limits that remain explicit

- This is bounded original instruction execution and production regression, not Nintendo DS hardware or a complete original gameplay execution.
- Higher-priority event combinations in all20states are not exhaustively emulated.
- The queued dispatch replaces the former immediate-input timing difference. Actual Unity validation must still be run after all runner/Gear edits are compiled; the Python result alone does not prove that integration. Input is sampled once per rendered frame, while actor events are processed at60Hz.
- Original2D integer destination coordinates are converted to the3D navigation plane. Original collision/map/render behavior is outside this audit.
- Three-dimensional route failure, timing of animations, and absent short reaction states must not be silently counted as original frame-perfect equivalence.
