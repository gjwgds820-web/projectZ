# NDS mine controller (2026-11-26)

Role: programmer. This is independent original-code evidence, not a planner score or Unity acceptance result.
ROM SHA256 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

## Verified implementation

Production `NdsMineController.cs` executes all ten slots in ascending order with one shared unsigned16 counter. The controller retains spent mine slots through all explosion particle animation updates, releasing only when the native state8 test finds all28 particle slots inactive. Removal at the damage broadcast is incorrect and has been replaced in this pure controller.

`verify_nds_mine_controller.py` executes the complete original FSM at `0x02127FDC..0x021285CC` for **36 scenarios / 25,200 frames**: both mine types, simultaneous/staggered triggers, new placements during an existing explosion, ten occupied slots, invalid/duplicate contacts, reuse attempts and30 seeded random schedules. It independently executes the original SDK once-animation routine for **474 assertions**, using durations from both original mine NANR files. `validate_nds_mine.py` compiles the actual production controller and compares **306,750 assertions**, including every frame's shared counter, all slot states, active count, placement/contact results and damage/release frame/slot.

Placement and trigger flags in this complete-FSM oracle follow inspected creation/contact functions; they are not represented as full original game input. Companion `verify_nds_mine_release.py` directly executes original allocation and release branches for221 additional boundary vectors. Graphics movement/audio and particle position RNG callbacks are supplied modeled values; the full global RNG schedule and original GPU output are not established. Original SDK animation progress is separately checked, then used as a numeric renderer model. No ROM/art payload is copied to the repository.

## Native source contract

- Controller pool+0x30, activeCount+0x34, shared counter+0x10. Ten slots, stride248, state+0xF4.
- Creation `0x021285F4..2896C`: reject no stock/full pool, first state1 slot becomes2, count increments, shared counter resets0, particle animations initialize, stock decrements. Wrapper `0x02127E40` runs placement FSM before the slot update, so newly placed state2 can become3 in that wrapper update.
- Contact `0x021289C8`: scans ascending slots, tests only state3, uses strict AABB edges, and changes the **first** hit to4. Caller must not trigger a spent slot or every overlapping mine.
- State2 becomes3, main sprite visible, shared counter0. State3 waits indefinitely for contact.
- State4 becomes6, hides main sprite, activates particle groupA0, sets effects visible, resets counter0.
- State6 increments the shared counter. If the unsigned16 result is nonzero, it resets0, enters7, and emits event53 with payload kind2. Thus isolated contact takes two subsequent controller updates to emit damage.
- State7 activates groupA at counter%5, groupB at counter%3, and the first inactive groupC slot while its emitter remains enabled. It retires completed particles, increments the shared counter and enters8 when counter>40, resetting0.
- State8 retires completed particles and releases only after all5+3+20 particle slots are inactive. Count decrements then. There is **no event58** status follow-up for mines.

NANR resources `common/e002_hunt_smallmine.nanr` and `hugemine.nanr` have identical metadata: sequence0 loop[15,15]; sequence1 once[15]; sequences2/3/4 once[5,5,6,6,7,7], each36 active animation updates. Only the first10 groupC slots spawn, although the completion check covers20. GroupA/B reactivation does not reset their completed animation; groupC activation resets it. C0's completion disables further emission. These details, and the shared counter, prevent replacing cleanup with a fixed per-mine TTL.

## Observed timelines

In these traces, placement occurs before update1. Contact is requested after update1 and before update2.

| Schedule | Damage updates | Slot release updates |
| --- | --- | --- |
| Single small or large mine | slot0:3 | slot0:55 |
| Two mines contacted together | slot0:3, slot1:3 | slot0:55, slot1:65 |
| Slot1 contacted10updates later | slot0:3, slot1:13 | slot0:50, slot1:75 |
| Ten simultaneous contacts | all slots:3 | slot0:44, slot5:48, slot6:53, slots3/4:59, slot2:60, slot1:61, slot8:62, slot9:82, slot7:123 |

A single mine is therefore released on its54th controller update after contact, **52updates after damage**. That single-mine value must not be used as a per-item timer: simultaneous slots change the lifetime and release order.

## API and integration requirements

`TryPlace(subtype)` returns first free slot or-1; caller validates map/stock first. `TryTrigger(slot)` accepts only an armed state3 slot. `Tick(Action<int,int,int>)` reports `(slot,eventCode,subtype)`: code53 for the native damage event, code0 for an observed pool-release transition. Code0 is an integration notification, not an original broadcast. The helper retains the selected subtype for the caller's placed-item association.

`GetState`, `IsArmed`, `IsActive`, `GetSubtype`, `Counter`, `ActiveCount` expose state without advancing time. `Clear` resets pool/counter without refunding stock. Native coordinates, strict contact geometry, mine-first decoy collision, per-actor event priority and visual marker hiding belong to FieldGear integration. In states6..8 the main mine sprite is hidden, but its pool record must remain until release. Actual Unity FieldGear timeline/capacity tests remain required separately.
