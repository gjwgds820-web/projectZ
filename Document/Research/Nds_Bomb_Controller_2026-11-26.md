# NDS bomb controller — 2026-11-26

Role: programmer / native function investigation and implementation. This document does not assign a planner score.

ROM SHA-256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`. The supplied ROM is read in place. No original art or ROM payload is copied into the project.

## Evidence and limits

- `Document/Tools/verify_nds_bomb_controller.py` executes **the complete original bomb controller FSM** at `0x021249F8..0x0212519C`, with its native slot loop, shared unsigned16 counter, branches, particle-state selection and effect broadcasts.
- It also executes the original SDK animation update/end functions (`0x0202D61C`, `0x0202D4C4`) for **948 assertions**, confirming that the once animations stop on their 36th active update. Frame durations come directly from the four bomb NANR files. Global fade arithmetic (`0x02042F0C..0x02042F5C`) executes **780 input vectors**.
- **29 scenarios / 26,100 original-controller frames** include ordinary and flash single shots, simultaneous placements, staggered placements, ten occupied slots and 20 deterministic random schedules. Exported data contains numeric inputs/results only.
- `Document/Tools/validate_nds_bomb.py` compiles the actual production `NdsBombController.cs` and compares every emitted effect, placement result, slot state, shared counter, active count and fade value: **366,434 assertions PASS**.
- Function-level evidence is not hardware emulation or a complete original-game playthrough. Visual particle angle/velocity RNG callbacks are supplied a fixed value because their positions do not control the FSM. Animation selection/reset is observed; numeric once-animation progress is modeled using the separately executed SDK boundaries. Audio, original sprites and GPU rendering are not reproduced. Full-game global RNG order remains a separate limit.
- Production `FieldGear` integration and actual Unity execution must be checked separately. Creation and standalone validation of the helper is not proof that the scene calls it correctly.

## Exact controller contract

The controller owns **ten slots**, stride252, with state at slot+`0xF4` and subtype at +`0xF8`. All slots share **one unsigned16 counter** at controller+`0x10`. A successful placement chooses the first state1 slot, sets state2, resets the shared counter to0 and decrements saved inventory after setup. Full capacity or no stock returns before mutation (`0x021251C8..0212522C`, `0x02125528..25534`). Saved stock resides at player+`0xA74 + selectedSubtype*2`.

All slots are processed in ascending index order. A newly placed bomb therefore changes the timing of bombs already present. These are not independent per-item fuses.

| State | Update behavior |
| --- | --- |
| 1 | Free slot |
| 2 | Enter3, reset shared counter0 |
| 3 | Increment; counter>240 enters4, selects animation1, resets0 |
| 4 | Increment; counter>5 enters5 and resets0. Ordinary types activate first burst sprite. Flash instead sets counter5 and hides burst sprites. |
| 5 | Increment; counter>5 resets0. Ordinary types enter6 and broadcast **event53**. Flash enters8. |
| 6 | Activate/retire visual particles, increment shared counter. Counter>40 enters7 and resets0. Counter==10 broadcasts **event58**. |
| 7 | Retire completed particles. Return slot1 only when all 5+3+20 particle slots are inactive. |
| 8 | Set global fade target1600, step200; enter9. Existing fade current value is preserved. |
| 9 | Wait until fade current==target; enter10, reset counter0, broadcast **event55**. |
| 10 | Increment; counter>4 resets brightness immediately to0 and returns slot1. |

The original frame wrapper (`0x0212485C..249F0`) calls the FSM first and then updates active sprite animations. The outer frame loop calls the global fade routine after gameplay callbacks (`0x02042C64..2CC8`). Production uses the same numeric order at60 native updates per second.

## Damage and status are separate events

- Event53 at `0x02124B88..4BC4`: ordinary explosion damage, payload kind1, radius96 in the animal receiver; enters damage state15.
- Event58 at `0x02124F34..4F7C`: subsequent status-only event, radius96, direct status helper; this is where Sleep/Stun bomb status is applied. It must not deal the initial HP damage again.
- Event55 at `0x021250C8..25120`: flash status-only, radius256, no ordinary HP damage.

Pending event delivery rejects equal/lower event codes (`0x02043424`, independently covered by the existing event-dispatch oracle). A production adapter must not apply every overlapping same-tick explosion as independent damage merely because every slot emits an event.

## Particle completion is gameplay-relevant

All four original files `common/e002_hunt_bom_{nomal,sleep,stun,flash}.nanr` contain animation2/3/4 with durations `[5,5,6,6,7,7]`, playmode1 (once): **36 active updates**. This is numeric metadata, not exported animation artwork.

The controller allocates5 burst sprites (animation3),3 secondary sprites (animation4),20 fragments (animation2). State6 activates burst indices1..4 when counter%5==0; secondary indices0..2 when counter%3==0. It only uses fragment indices0..9 for creation, one per update, until fragment0 has completed. That completion clears the emitter flag. Burst/secondary activations do not reset their finished animation; fragments do reset on activation. The existing first burst sprite was activated during state4.

These states continue to occupy the installation pool after damage. Immediate removal at explosion time incorrectly frees inventory capacity early.

## Proven timelines

Updates count from the first controller update after placement; initial game brightness is0.

| Placement schedule | Effects | All slots free |
| --- | --- | --- |
| One ordinary/Sleep/Stun at0 | damage53 at254; status58 at264 |306 |
| One Flash at0 | flash55 at258 |263 |
| Two ordinary at0 | slot0 damage128/status133; slot1 damage401/status411 |453 |
| Ordinary at0 and100 | slot0 damage228/status233; slot1 damage501/status511 |553 |
| Two Flash at0 | slot0 flash135; slot1 flash388 |393 |

Flash reaches1600 from0 after eight global fade updates. `0x02042FE0(0,3)` on final release is an **instant brightness reset**, not a gradual fade-out.

## Production API

`NdsBombController.TryPlace(subtype0..3)` returns native slot index or-1. Surface, equipment and inventory checks belong to the caller and must happen first. `Tick(Action<int slot,int eventCode,int subtype>)` advances exactly one native update and emits53/58/55; event0 denotes released slot. `ActiveCount`, `Counter`, `GetState`, `IsActive`, `BrightnessHundredths` expose real state. `Clear()` ends a hunt without restoring spent inventory.

The actual FieldGear adapter owns world-space position mapping,60Hz time carry, damage/status dispatch and visuals. The helper owns native slot capacity and numeric lifetime; an additional per-item guessed TTL must not remove bombs early.
