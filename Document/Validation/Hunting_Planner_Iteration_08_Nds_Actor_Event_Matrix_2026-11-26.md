# Native actor event matrix — 2026-11-26

Programmer audit. Original YDIK ROM SHA-256 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`. Runtime and Editor source remained frozen.

## Scope and result

The complete table-derived boundaries of all20 inner transition handlers were scanned for direct event predicates. Q means **a query exists**, not that the effect always succeeds. Every requested event/state also has a bounded controlled execution record. There are528 such records,446 complete handler executions and82 explicitly recorded delegated/unmodeled tails. Those82 tails are not presented as completed emulation. An additional5 original natural-rest fatigue branches passed.

Range acceptance and final field outcome1 are controlled inputs; the real original gun helper executes. The JSON includes exact query/call addresses and observed next states. A next-state change can result from an ordinary timer/HP condition even when the input was ignored; never infer event acceptance from nextState alone.

## Exhaustive static query inventory

| State | Name | 16 | 17 | 19 | 20 | 33 | 35 | 37 | 46 | 53 | 54 | 55 | 56 | 58 |
|---:|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 0 | initial | — | — | — | — | — | — | — | — | — | — | — | — | — |
| 1 | idle | Q | Q | Q | — | — | Q | Q | Q | Q | Q | Q | Q | Q |
| 2 | walk | Q | — | — | — | — | Q | — | Q | Q | Q | Q | Q | Q |
| 3 | fast_walk | Q | — | — | — | — | Q | — | Q | Q | Q | Q | Q | Q |
| 4 | natural_sleep | Q | — | — | — | — | Q | — | Q | Q | — | Q | — | Q |
| 5 | eat | Q | — | — | — | — | Q | — | Q | Q | — | Q | — | Q |
| 6 | reaction | — | — | — | — | — | — | — | — | Q | — | Q | — | Q |
| 7 | reaction_followup | — | — | — | — | — | Q | — | — | Q | — | Q | — | Q |
| 8 | flee_marked_or_dragged | — | Q | Q | Q | — | Q | — | Q | Q | — | Q | — | Q |
| 9 | shot_stop | — | — | — | — | — | Q | — | Q | Q | — | Q | — | Q |
| 10 | hp0_transition | — | — | — | — | — | — | — | — | Q | — | Q | — | Q |
| 11 | hp0_ready | — | Q | — | — | — | — | — | — | Q | — | Q | — | Q |
| 12 | collected | — | — | — | — | — | — | — | — | — | — | — | — | — |
| 13 | magnet_hold | — | Q | Q | — | — | Q | Q | Q | Q | — | Q | — | Q |
| 14 | spark_shock | — | Q | Q | — | — | Q | Q | — | Q | — | Q | — | Q |
| 15 | bomb_reaction | — | — | — | — | — | — | — | — | Q | — | — | — | — |
| 16 | trap_approach_or_held | — | — | — | — | — | — | — | — | — | — | — | — | — |
| 17 | stun | — | Q | Q | — | — | Q | Q | Q | Q | — | Q | — | Q |
| 18 | light_approach | — | Q | Q | — | — | Q | Q | Q | Q | — | Q | — | Q |
| 19 | light_dwell | — | Q | Q | — | — | Q | Q | Q | Q | — | Q | — | Q |

Other queries outside the requested list: state0=4; state2/3/4/5/7 also31 (the observed calls have no tested branch effect); state8 also18; state11 and trap-held16 also22; collected12 also28. Event33 is absent from every inner state. The normal parent handles33 as visual effect4 only.

## Conditional dispatch and early returns

| State / condition | What happens before or after the queried events |
|---|---|
| 1 idle | 35 marks and enters6(saved8). 37/19/17 enter6(saved8).16 delegates to touch helper.46→9.53 with range→15.55/58 with range→final outcome helper.54/56 eligible support predicate→2.56 is skipped if +1A4 is already set. |
| 2/3 walk/fast | 35→6(saved8),16 delegates,46→9,53→15,55/58→outcome;54/56→support behavior. No direct17/19/37 handling in these states. |
| 4 natural rest | Event handling precedes the ushort sleep counter decrement/expiry. Successful16/46/53/55/58 also clamp fatigue to at most `7*(maximum/10)`; the46 clamp runs **after** its gun helper.35 marks/enters6 without that clamp. |
| 5 eat | Animation-frame bite logic runs **before all event queries**. On a new bite frame, absent/inactive food, exhausted food, or reaching fullness can return1 immediately; that update never queries46/53/55/58 etc. Ordinary nonfinal bite updates continue to the event predicates. |
| 6 shake | Shake getter0 returns saved state before any event predicate; while shaking only53/55/58 are queried. |
| 7 strong-touch retreat | 35→mark/6 first;53/55/58 checked before the destination/distance transition logic.46 is never queried. |
| 8 flee / rope | 35→6 is queried only if the persistent mark+118 is0.19 controls pull flag and brace opportunity;17 controls drag/visual;18→10(saved8 or11 according toHP);20 clears mark and enters10. HP0 then saves11/returns10 **before46/53/55/58**. |
| 9 shot stop | **35 is checked before expiry** and enters6 even with parent timer0. Otherwise timer0 returns saved state, clearing accumulated shot setting and swallowing46/53/55/58. Positive timer permits46/53/55/58. |
| 10 HP0 transition | Parent timer0 returns saved state before any event query; positive timer permits53/55/58.46/35 are never queried. |
| 11 READY |17 sets drag/ground flags.53/55/58 checked before22(collection); then HP>=50% returns1. HP0 does not block field reactions in this state.46 is never queried. |
| 12 collected | None of the requested events is queried. |
| 13 magnet |35/37/19/17 can leave via6;46→9;53/55/58 react. Its initial counter toggles direction but does not return before event queries. Some external wire/control cleanup calls remain explicitly unmodeled in this audit. |
| 14 spark | Parent timer0 returns17 **first**. OtherwiseHP0 saves11/returns10 **before every event predicate**. PositiveHP/timer then allows35/37/19/17 and53/55/58.46 is never queried. |
| 15 bomb reaction | Only53 queried, before phase progression. In-range53 re-enters15; all other requested events ignored, including phase4 completion. |
| 16 trap approach/held | No requested events queried. Phase0 approaches and sets READY at arrival; phase1 checks22 only. |
| 17 stun |35/37/19/17,46,53/55/58 checked before ushort stun counter decrement/expiry. Counter1 does **not** suppress those event reactions. |
| 18 light approach |35/37/19/17,46,53/55/58 checked before ordinary approach completion logic. |
| 19 light dwell |35/37/19/17,46,53/55/58 checked before ushort dwell counter decrement/expiry. Counter1 does **not** suppress those event reactions. |

For field reactions,53/58 pass a96-pixel radius parameter to the range helper;55 passes256.55/58 arriving at a permitting state delegate to the final outcome helper. The subtype/resistance/RNG success inside that helper is a separate existing audit; the matrix deliberately does not equate delegation with successful stun/sleep/blindness.

## Checked high-risk cases

- 6/10 expired timer: all13 requested inputs bypassed, saved8 returned in the configured fixture.
- 9 expired timer:35 accepted→6;46/53/55/58 skipped→saved8.
- 14 expired timer: all requested inputs skipped→17. Positive timer withHP0: all skipped→10(saved11).
- 10/11 with active timer/READY:53 returns15;55/58 reach the actual final-helper call, whose fixture returns1.
- 4/17/19 counter1:46/53/55/58 still reached before counter expiry.
- 5 final/absent food bite: all requested inputs skipped→1.
- 4 fatigue900/max1000:35 retains900;Sleep46 first applies800 in original gun helper then clamps700;53/55/58 clamp700 on range success.

## Files

- `Document/Tools/verify_nds_actor_event_matrix.py`
- `Document/Validation/NdsActorEventMatrix_2026-11-26.json`

This audit provides the original contract and exposes omissions; it is not a claim that the production matrix or Unity integration has already passed every row.
