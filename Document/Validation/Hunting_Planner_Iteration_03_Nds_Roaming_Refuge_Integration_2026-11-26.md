# NDS roaming and refuge integration — 2026-11-26

Role: programmer. This document records implementation evidence, not a planner score or an assertion that the whole game matches original hardware.

## Evidence boundary

Supplied YDIK SHA256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

- `Document/Tools/verify_nds_roaming.py` executes original ARM instructions for stream initialization/draws, scaled wrapper, idle gate/slow flag/destination branch, food-speed threshold, fast-fatigue threshold. It also compares the original 360 quantized trig entries with the mathematical reconstruction. 9,353 native cases passed.
- `Document/Tools/validate_nds_roaming.py` compiles the actual pure runtime classes and checks the exported native vectors: 9,725 assertions passed. See `Document/Validation/NdsRoaming_Standalone_Validation.txt` for production hashes.
- `Document/Tools/RefugeNativeAudit.py`: 17,233 original timer/common-update assertions and 360 native relocation cases. The JSON includes all relocation inputs/results.
- `Document/Tools/validate_nds_refuge.py`: actual `NdsRefugeSelection` versus those 360 vectors, including input/overflow guards: 1,094 assertions passed.
- Unity fixtures: `HuntingRoamingValidation.ValidatePlay`, `WildlifeRefugeValidation.ValidatePlay`, `NdsRefugeRuntimeValidation.ValidatePlay`. Actual execution belongs to the root test runner; a source file alone is not evidence of a Unity PASS.

## Roaming implementation

| Native source | Implemented rule |
|---|---|
| 0x02042668 / 0x020426D4 | 217 independent stream offsets/cursors and original 103-value cycle; shared per-hunt RNG injected by spawner |
| 0x0210EB84 | raw stream0 parity chooses178/179; `raw*(limit-1)/102`. This differs from uniform `Random.Next(limit)` |
| 0x02112CB4..2D14 | Idle tick gate `Scaled(32767)%50==0`; slow flag `Scaled(32767)%5!=0` |
| 0x021130A0..BC | Fast state only when slow flag is zero and drowsy flag is zero; social follow clears slow flag |
| 0x02112DD8..3098 | Next scaled `%3` chooses64-pixel circular goal / same-attribute social scan /32-pixel circular goal |
| 0x02112E9C..300C | Stable actor-slot iteration, exclude self/hidden, exact attribute equality (+0x18), distance<96; follow on scaled%3==0 with scaled300 lifetime; else raw179 magnitude/sign jitter |
| 0x02111EFC / 0x021111F4 | Follow lifetime expires; invalid/hidden peer cancels follow |
| 0x02112C30..48 | Food approach fast when fullness<=maximum/4, otherwise walk |
| 0x02113738..70 / 0x0211383C..60 | Fast state ends at>=9*floor(max/10); fast updates decrement fatigue1 instead of normal increment |
| 0x02111564..A0 | Mode0 drowsy OR poison divides movement by3 once; mode1/3 bypass; rope forced-mode code remains separately tested |

Normal circular destinations reconstruct Nitro's angle quantization and original fixedpoint cosine/sine values without copying the original executable. 3D X/Z axes replace native X/Y. World scale uses the existing rope native-pixel calibration.

### Deliberate 3D adaptations

Safe navigation, tree clearance, obstacle avoidance, acceleration and visual turning remain the ProjectZ hex-map adapter. A circular goal must resolve to a safe reachable route; it is not blindly applied through obstacles. A followed peer's route is refreshed every0.2 seconds using this safe path planner, whereas the original continuously steers a fixedpoint heading towards the peer. Therefore the native selection decisions and numeric speed/fatigue rules are verified separately from the path shape. Exact hardware frame scheduling and whole-game global RNG call order have not been claimed.

## Hidden-cell mapping

The native selector0x02114578 scans a rectangular tile grid for flag0x80, using two direct stream179 draws. It is now isolated as `NdsRefugeSelection.TrySelect`.

The current3D map declares an explicit substitute for flag0x80: the hex containing an active, valid authored RefugeZone HidePoint. The grid bounds are min/max axial q and r over all safe navigation nodes, including expanded sea. Origin=(minQ,minR), column=q-minQ, row=r-minR. Width=maxQ-minQ+1; height=maxR-minR+1. Nonexistent/unsafe cells remain unflagged. Zones on the same hex share a single boolean flag. Invalid/inactive/wrong-Area zones are filtered by existing zone resolution. Enumeration order cannot change the boolean grid.

Two raw draws define independent starting column and row. The selector scans wrapped rows with the same wrapped starting column on each row, and chooses the first flagged cell. For source `0<x<width && 0<y<height`, it rejects boundary rows/columns and the source's entire row/column. Source at last index remains in this native interior-source branch. Outside source uses the native alternate branch. No candidate leaves the position unchanged. Selected cell maps to its existing safe navigation surface center; this is the explicit hex-space adaptation of native `(8*x,8*y)`.

`EnterHidden` records `LastHideEntryPoint`, hides renderers/disables colliders, and only then moves the hidden actor to the selected surface. Thus the path into cover can still be tested independently of invisible relocation. Reveal restores the original renderer/collider flags. An occupied selected cell remains hidden and retries after0.5 seconds; it never substitutes a neighbouring hex. The small-blocker regression verifies the exact same surface point before and after occupancy clears.

## Hidden common-update gate

0x0210EE48..74 skips common child updates while actor+0x4F0=0. The hidden timer0x0210FF24 sets visibility only when incremented counter>threshold. Common updates consequently resume on the following frame, not the reveal frame.

Stages1..6 have thresholds200/400/800/1600/2400/3200; stage0/invalid0. Return deadline is `(threshold+1)/60`. Calendar hour does not control this timer or force sleep. Sleep remains native per-individual fatigue.

The original hide entry does not clear poison. `EnterHidden` now preserves poison duration, pending delay and partial damage interval through the existing cleanup. During hidden ticks HP, recovery carry, fullness, hunger carry, fatigue and poison remain frozen. A blocked destination remains invisible while a safe reveal is retried.

## Additional food/status corrections coordinated with equipment programmer

Food interest samples direct raw178%100 at the61st tick, keeps a successful interest flag through later failures, and clears it above half fullness. Hidden/captured/immobilized/resting actors do not advance the decision. FieldGear owns active item selection, portions and bite timing.

Poison food uses raw179%100 with native100/50/0 resistance thresholds and scaled duration. Paralysis food rejects class3 without adding a speculative50% class2 coin. Its120-tick delay ends in state17, which draws direct raw178%10+20 seconds at entry. Poison duration similarly draws scaled50 only when its240-tick pending delay expires. Rest duration consumes the shared native scaled20 wrapper.

## Remaining evidence limits

The 3D adapter is intentional and must be judged explicitly by the planner. Social heading micro-steering, exact animation eating-phase timing and complete emulator screen/input behavior are not proven by the standalone rules tests. The final score must use actual Unity results and the fixed rubric rather than assigning credit from this document alone.

## Escape-entry gate follow-up

Original escape handler `0x02114220`: the `actor+0x118` capture marker branch at `0x02114228..74` handles event0x23 but does not categorically prohibit later hiding when the marker is already set. `0x02114424..60` requires positive `actor+0x4E8` HP. `0x02114568` calls `0x02111F64`, which accepts out-of-bounds coordinates or the native special tile types15/143 after masking0x20, before relocation and the hide request. Hide entry calls `0x0210F6D8(actor,0)` to clear the visual capture marker. This does not prove every field of the original rope structure matches the ProjectZ release object.

ProjectZ maps authored cave/forest/deep-sea HidePoints to these escape-capable locations. HP0/exhausted agents return before movement/hide entry; threatened agents must actually walk to the HidePoint. A bound positive-HP animal releases its rope as Escaped when entering cover. Native tile topology is not being claimed for the independently authored hex map.

Social collision correction: a selected peer is an occupied 3D surface. The route destination now stops at the combined actor body radii plus0.17 world clearance; reaching the peer's root would invalidate the collision-safe route. Capture/refuge transitions clear the previous social pointer, preventing it from resuming after hidden return. The actual-Agent fixture checks approach displacement, non-overlap and pointer cleanup.

## Poison final native tick model

`NdsWildlifePoison` replaces the provisional float timers. Pending and active poison are independent; another meat application may schedule240 ticks while existing poison continues. On delay expiration, the scaled50 duration draw happens, counter becomes0 then increments to1 on the same native tick. Damage occurs at multiples of180; expiry is strictly counter>duration, and expiry skips damage. Direct original ARM versus compiled production comparison covers206 duration vectors and8,280 timeline frames, with50,135 assertions passed (`NdsPoison_Standalone_Validation.txt`). The Agent performs poison before HP recovery, preserves the entire state object/fractional carry while hidden, and uses a dedicated raw HP subtraction API to avoid an invented flee reaction to each poison damage tick.

Spark starts30 native ticks of shock, then draws raw178%10+20 seconds at state17 entry; paralysis food similarly draws only after120 pending ticks. CaptureTrap movement uses1 native pixel per update (state16 normalized Q12 vector at0x0211607C..D4), and marks collection readiness only after strict squared distance<4 native pixels. Safe3D path/collision handling remains explicit.
