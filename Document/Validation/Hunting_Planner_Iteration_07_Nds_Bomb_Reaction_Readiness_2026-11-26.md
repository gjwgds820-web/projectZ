# NDS state15 bomb reaction and readiness audit — 2026-11-26

Programmer: independent original-instruction comparison. User-owned YDIK ROM SHA-256 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

## Verified state15 contract

Original transition `0x02115B18..0x02115E70` only queries event53. Events46,55,58 cannot change this state. Accepted in-range53 re-enters15, invoking exit then entry; out-of-range53 leaves the current reaction to advance normally. Entry `0x02115E7C..0x02115F30` preserves the current vertical coordinate and ushort counter, resets phase0 and replaces velocities. Entry does not run the transition physics in the same update. Counter is reset when phase0 ends.

| Phase | Original behavior |
|---|---|
| 0 | Signed Q12 ballistic movement, horizontal deceleration, gravity2048, bounce, conditional map reflection; stops on ground |
| 1 | Family2 bomb resistance selects phase2(class0/1), phase3(class2), or phase4(class3) |
| 2 | Counter increments; next phase4 when counter>180 |
| 3 | Counter increments; next phase4 when counter>60 |
| 4 | Calls final outcome helper and exits; a simultaneous46 is ignored |

At exactly coincident actor and explosion center, release occurs186 updates after entry for class0/1,66 for class2,5 for class3. The final phase4 tick still discards46; the following tick uses the new state's event dispatch.

`NdsBombReaction.cs` is compared against98 original instruction scenarios /11,319 frame cases, including two same-state reentries (airborne and phase2 counter preservation),20 phase/event/range cases. The production C# standalone comparison passed125,585 assertions.

The oracle executes original SDK magnitude, normalize, add/sub instructions. Integer DIV/SQRT MMIO is modeled. Map occupancy, event presence, resistance, animation callbacks and final outcome result are controlled. It does not run the hardware game or the original HP-damage portion after entry address15F30. Production collision/render mapping remains a3D adapter.

## HP0 is not the READY flag

`0x0210F968` clamps parent HP+4E8 only. It never writes READY+4F8. State15 and its final outcome helper `0x021121F0` contain no HP0 readiness test. The default final outcome is idle1; normal parent1 and inner idle1 contain no HP0-to-state10 transition. Therefore an unready actor reduced toHP0 by a bomb does not automatically become collectible when its reaction finishes.

The Hand target branch `0x021170E8..0x02117148` sends22 only if READY+4F8 is already set. Otherwise it sends33. Normal parent1 handles33 with visual effect4 through `0x0210F200`; inner idle1 ignores33. A Hand touch does not itself turn that unready HP0 actor into a collectible actor.

The separately established capture/flee state8 HP0 path `0x02114424..0x02114460` saves11 and returns10. State10 uses the fixed parent+11C countdown15. State11 entry writesREADY1. This path must be reached through an appropriate capture-state stimulus. Do not replace the distinct READY flag with HP<=0, and do not manufacture an automatic15-tick timer after bomb completion.

`verify_nds_bomb_ready_boundary.py` executes20 bounded original cases: idle1 and normal parent1 atHP0/1/100 with no event orHand33; Hand22/33 branch; HP clamp; and inner-update common phase overlap. UI target selection, visual dispatch and RNG are controlled fixtures. These tests do not constitute a complete parent/inner simulation; the dedicated full-wrapper common-order audit supplies that stronger order test.

## Update ordering

Original parent `0x0210EDFC` forwards the pending event, runs the child, then calls parent effects/timer updater `0x0210F288`, then runs the parent FSM. Child `0x0211097C` calls the inner FSM first, followed by poison and recovery common counters. Thus poison180 and recovery361 happen after the inner state decision for that update. Actual bounded wrapper execution confirms HP0 recovers50 out of1000 without settingREADY; poison atHP1/29 clamps to0 without settingREADY.

The full-wrapper reviewer is checking exact state9/state10 timer boundaries. Earlier isolated-helper tests did not establish the parent decrement position and must not be treated as evidence for a conflicting whole-frame ordering.

## Actual Unity integration fixture

`HuntingBombReactionValidation.ValidatePlay()` uses a real placed BlastTrap, the Area60Hz runner and real GunKit.Fire. A temporary wire hold is used only before the explosion; the real hit cancels it. No forced sleep is applied. It checks classes1/2/3 across30/60/120/144FPS entry, original vertical phase traces, Fire46 rejection in every reachable phase, RNG preservation, phase4 expiry vs next-tick acceptance. Additional tests use the real FieldGear emitter with injected event timing to exercise airborne53 reentry, highest58 masking53/46 even outside range, and first-equal53 payload retention.

The fixture is authored; an actual Unity PASS must be recorded by the root runner before integration is reported as verified. Deferred Sleep/Stun effects and HP0/READY behavior are covered by separate integration fixtures and must also pass.
