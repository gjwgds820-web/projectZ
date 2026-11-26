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

## Fourth-iteration common order and brace verification

Poison, HP recovery and fullness now advance together in60Hz common steps. A30FPS render frame containing two native updates cannot move a recovery across poison activation/expiry. `NdsRefugeRuntimeValidation.CommonOrdering` uses recovery counter360 with (a) active poison counter599/duration600 and (b) pending poison delay2, and verifies the two ticks under30/60/120/144FPS partitions. The common fractional carry is part of the hidden snapshot.

`Document/Tools/verify_nds_native_brace.py` executes original brace handler0x02114274..4330 and the actual original seed/raw/scaled RNG functions. Six seeded600-frame runs plus one70-frame coupled run produce3,670 native brace snapshots. Seed5's ordinary tension triggers on tick16: roll80=0, roll60=24, initialized54 then decremented53. With subsequent strong tension the timer becomes0 on tick69; tick70 has no brace and permits forced movement.

`HuntingNativeBraceValidation.ValidatePlay` reads this oracle and checks actual Target methods without forcing the brace timer. Its combined fixture draws a real loop, retouches the marked animal, compares every durability/capacity tick with the already ARM-verified rope arithmetic, checks extra wear exactly1 during each braced strong tick, no forced displacement while bracing, and3-pixel displacement on the first subsequent unbraced tick. A separate actual Agent.Tick displacement check verifies event0x13 halves fleeing. Unity PASS is reported only by the root run result.


## Additional boundary integration, fourth review

The native common update now runs before field/actor FSM processing. Hidden time consumption returns only the unused part of the incoming frame, allowing a reveal on the first native update of a30FPS frame and one common update on its second update. Existing common/poison/fatigue fractional carry is retained. `NdsRefugeRuntimeValidation` now checks32 poison-onset/expiry/recovery order combinations (30/60/120/144FPS, first/second poison transition, first/second361 recovery) and32 reveal-remainder combinations (same frame rates,0 or1/300-second pre-hide carry, HP0/readiness450→500/active poison/pending activation). These are executable Unity fixtures, not recorded PASS results until the lead runs the compiled build.

`HuntingWildlifeArea` is the production60Hz owner at execution order−40, after input−50. Each native tick advances registered field gear, then a stable snapshot of registered actors. `Agent.Update` and the corresponding Gear fallback must skip when this area driver is active. `HuntingRoamingValidation` checks exact60 updates across30/60/120/144FPS, lack of child-Update double advancement, paused fractional phase, and disabled-area fallback with disposable actors. Live field gear is detached/restored for that fixture; actual field/gun event priority is covered by the gear programmer's separate integration checks.

Light attraction no longer wakes natural state4 sleep. `ApplySupportLure(sourceCenter,seconds,true)` chooses each offset with native scaled200−100 once, and refreshing the same attachment does not reroll its goal. The integer-coordinate arrival condition is strictly squared distance<25 (0x02111EFC). Walk state2 arrival enters state19 (0x0211344C); fast state3 arrival instead returns idle1 (0x02113794..137E8). State19 consumes raw178%8+3 for its180..600-tick duration and raw178%3 for action13/14/28 (0x02116858). ProjectZ currently presents the available Idle animation for those action variants; the original action IDs remain recorded for inspection, not represented as three matching original animations. After rest, idle1 still waits for scaled32767%50==0, consumes the mode roll, then selects the next light-relative destination (0x02112CB4..12DD0). Matching-kind cleanup and independent Field-owned attachment flags are separate from the current locomotion owner. The supplied source center and all destination/path geometry remain the documented3D map adaptation. Mixed light/decoy event precedence belongs to the shared actor event integration, not this isolated light lifecycle test.

The former0.45-second post-reveal movement wait was removed. The return-tick fixture now asserts wait==0 for all seven native stages; subsequent idle departure uses only the existing native%50 decision. Food/light/decoy mixed attachment resumption remains a separate, explicitly unresolved integration item; independent lifecycle tests do not prove that combination.


## Final source-ended and normal-wire boundaries

Light attraction uses a sticky actor flag independently of tool lifetime. `SetNativeLightSourceActive(false)` preserves the current walk and state19 rest, including a final event56 emitted on the tool's expiry tick. At the next idle destination gate, the actor clears attachment when global light lifetime is zero or integer squared distance from its saved source exceeds128^2; equality128 remains attached. Reinstallation before that gate reactivates global source lifetime without replacing the saved anchor. The generic short-lived lure timer never expires a light attachment. Added production-Agent fixtures cover final-pulse attachment, source-ended walk/rest, next idle gate, source restart, and128/129 range boundaries. The independent food/light/decoy mixed-owner resumption gap remains unresolved by these changes.

Normal wire response is perpendicular repulsion, not incoming-angle reflection. Original0x021117B0 calls contact with the proposed movement position; cases1/2/3 return before the candidate commit at0x02111A6C. Original0x021118AC computes current position plus the native response direction times32 as a destination, without teleporting. State8 and HP0 preserve their existing state; other eligible states enter fast3. The Agent now calls the Field contact hook immediately before movement commit, preserves a temporary retreat destination until reached, and resumes its prior escape/idle routing afterward. Immune magnet/spark transitions use immediate idle while still rejecting that proposed movement. Physical map/animal avoidance remains the3D path adapter. Normal goal movement, state8/HP0 preservation, immediate idle and zero-direction completion are tested in Roaming; FieldEffects covers real moving Normal/Magnet/Spark contact and rejected candidate positions. Exact direction and state-branch evidence is the separate NdsWireResponse original-ARM oracle. The direct-rope state11 manager/grip-release consequence is not independently established; adding the candidate contact gate does not prove that full interaction.


## Actual Unity fourth-run follow-up

The fourth integration run (runtime MVID prefix53b012c8, editorcd217d5c) passed the new native hidden-state counters/relocation and seeded brace/extra-wear groups. The older `WildlifeRefugeValidation` failed because it advanced0.1seconds with only0.05seconds left hidden while still expecting fatigue to remain frozen for the whole render frame. Runtime correctly resumed the remaining0.05seconds. That fixture now ends exactly at the reveal boundary, checks frozen fatigue and exact selected position, then verifies+3 fatigue for three additional visible native updates. The previous6-world-unit position allowance was tightened to0.001world units, and the occupied-cell retry assertion also measures at the reveal boundary. This is a fixture expectation correction; the passing common-update runtime was not changed. Re-execution is required before calling the revised legacy fixture PASS.


## Iteration 7: original parent/child order supersedes earlier isolated-common assumptions

The original full parent wrapper 0x0210EDFC and child wrapper 0x0211097C were executed with the original generic FSM 0x020435A8. `NdsCommonOrder_2026-11-26.json` records 20 controlled scenarios, 50 frames and 211 checks. The verified order is child transition/exit/entry, exactly one update of the resulting child state, poison/HP/hunger common logic, parent timer/shake common 0x0210F288, then parent FSM. Earlier descriptions in this work of common-before-FSM or capture readiness being synonymous with HP zero are superseded by this evidence. Navigation/rendering/RNG-dependent outcome dependencies in that wrapper oracle are explicitly controlled; it is not full hardware emulation.

Agent.Tick now divides elapsed time into 60 Hz native updates (the Area runner continues to invoke one such step per field/actor cycle). Each visible update completes common and parent counters in a finally block, including reaction states. Hidden updates skip common; subsequent native updates in the same render frame resume normally. Poison-vs-recovery order inside common remains unchanged.

Native states6/7 now receive actual queued rope events35/16. Marker35 is committed at receipt, then logical state6 persists through seven end-of-tick shake updates. On the next tick it transitions once to8 and executes Update8; it does not immediately re-run state8's HP-zero transition. State7 uses species speed*2 with exact native Q12 normalization, no normal-walk poison/drowsiness divisor, strict integer-coordinate distanceSquared<25 arrival, and one fatigue decrement per retreat update. Rope-controller HP/wear continue while actor6/7 reject forced displacement and new brace-event RNG/countdown; prior brace flags are retained.

Native state15 uses independently verified NdsBombReaction integer physics. Only accepted event53 can re-enter; events46/55/58 are consumed without effect while reacting. A re-entry preserves height. Phase4 completion runs the resulting idle/stun update in the same native tick, while a new idle random transition waits until the next tick. Bomb follow-up sleep/stun effects apply even at HP0. HP0 in ordinary idle or after bomb completion does not manufacture READY.

READY is now an explicit Target flag set by actual state11 entry and cleared by state11 exit. State8 observes HP0 on its next transition and enters10 with timer15; the same frame's parent phase decrements it to14. The fifteenth frame is still10 with timer0; frame16 enters11. A same-frame common HP recovery does not cancel the saved11 transition. State11 keeps READY during the recovery tick and checks HP>=5*floor(maxHP/10) on the next transition.

New actual Unity fixture: HuntingNativeReactionOrderValidation.ValidatePlay, six parent/child boundary cases at30/60/120/144FPS. Additional real pointer touch/retreat, bomb reaction event/phase and bomb-controller-to-actor tests are owned by the corresponding integration fixtures. Managed compilation passed before final snapshot; actual Unity execution is reported separately by the root integration report.

Remaining scope boundaries: 3D surface/collision sampling is an adapter, reaction presentation reuses available animation poses, and mixed food/light/decoy ownership resumption remains separately unverified. The source-ended Light correction alone does not close that mixed-owner gap.


State10/11 field-event correction in the same iteration: direct original instructions 0x02114BDC..0x02114CA8 permit53/58/55 while state10 timer remains positive; timer-zero saved-state transition wins first. Original0x02114E7C..0x02114F48 handles those same three events before state11's HP-half exit. The Agent dispatches only these codes in10/11. A range-rejected callback leaves timer/READY intact; accepted state transitions invoke the existing outcome reset and leave READY. General food/mark/gun guards are not relaxed. HuntingNativeReactionOrderValidation adds72 accepted/rejected/range/expiry scenarios across30/60/120/144FPS; the gear-owned fixture separately uses actual deployed tools and resistance outcomes.


## Iteration 8: scheduler compatibility and full event-matrix cross-check

Production fixes are distinguished from fixture assumptions. Zero-duration Agent.Tick now synchronizes the already-assigned natural-rest pose but advances no timer, RNG, movement or transition. The Area runner calls a native single-step API directly, avoiding a second float-time accumulator. Direct elapsed-time calls snap values already within1e-6 of an integer native tick, avoiding accumulated1f/60f roundoff. The older hide-approach fixture now observes arrival one native tick at a time: a50ms render frame can legitimately consume remaining hidden ticks after arrival and cannot be compared to an untouched full hide delay.

The original actor-event matrix is Document/Validation/NdsActorEventMatrix_2026-11-26.json, with its completed/delegated execution limits in Document/Research/Nds_Actor_Event_Matrix_2026-11-26.md. Cross-check corrections: state9 accepts35 before expiry; state14 keeps a logical state after its parent counter reaches0, checks expiry-to17 first, then HP0-to10, before any event. State8 HP0 precedes gun/bomb processing. Already-marked state8 ignores35; state9 can accept35 while retaining existing brace data. State4 mark35 ends rest without the reaction fatigue cap; successful gun/field helpers apply70% cap after their effect (Sleep80% then70%).

Rope-controller HP/wear remain separate from actor commands. Direct forced displacement runs only for native8/11; allowed17 reactions in1/13/14/17/18/19 queue a state6(saved8) transition. Event19 in those states also queues that reaction. State8 positiveHP alone advances brace RNG/countdown; other states preserve prior brace metadata. Entry-time event queues retain native highest-code arbitration.

Food final/absent bite completion now marks an early-return update before the actor event phase. That update consumes its pending event and executes idle update only; it does not reroll an idle transition. Ordinary idle destination selection also precedes the selected walk/fast update: the seeded first fast decision now decrements fatigue on that very tick. Natural-rest expiry executes the new idle update after resetting fatigue, without another transition in the same update.

Actual regression additions include seed3 fast selection at tick26, seed1 walk selection at49, rest expiry andzero-time pose sync, plus gun/field/touch-owner fixtures for9/14/4/5 and repeated marks. Managed runtime and Editor compilation passed after these changes; final Unity execution belongs to the root report.

Remaining explicit matrix boundary: state8 events18/20 and their saved-state10 transitions have not yet been fully connected to the production rope controller's generation/release ordering. They are not claimed complete by the17/19 correction. Mixed support/food ownership, rendering adapters and the other previously listed limits remain separately assessed.


## Iteration 9: status expiry and rope recovery integration (verification pending)

The status-expiry evidence now executes the original full parent/child wrappers, not only an isolated transition. `NdsStatusExpiryOrder_2026-11-26.json` records 32 controlled scenarios and 72 passing assertions: state17/19 counters1/2 with no event, gun46, ignored support54/56, and field55/58 accepted/rejected by range. An accepted event is processed while the old state is still17/19; otherwise counter1 expiry enters idle1 and executes its fatigue+1 update. The state17 visual-animation call and field helper outcomes are disclosed controlled dependencies. These traces do not stand in for the separately owned actual Unity input regression.

The Agent now postpones the old stun counter decrement until after event dispatch, and uses an entry revision so a newly entered stun keeps its full counter. Support54/56 are consumed without effect in state17. Light19 expiry runs the new idle update and delays any new idle random transition until the next native tick.

State10 is shared recovery rather than a synonym for impending READY. Accepted release18 in8 saves8 at positive HP or11 at HP0; accepted break20 retains the existing saved state. The original waiting-controller entry resets rope durability/capacity/maximum, while its fractional carry is reset only by the next retouch. Target/controller ownership of those resets is separate from actor recovery. State10 preserves the15-tick parent timer, runs its Q12 inertia update on entry, rejects17/18/19/20/35/37/46, and retains existing53/55/58 priority. Returning to8 resets brace metadata as original entry2114874 does; retaining brace during6/10 does not imply retaining it after8 re-entry.

`NdsRopeRecoil` has an independent original-instruction/SDK comparison for38 vectors and608 snapshots, including the strict30-pixel threshold and blocked-position velocity halving. The producer of stored actor+6C/+70, which is subtracted from current position by recovery entry, is still being investigated. The current Unity movement-origin bookkeeping is explicitly a3D adapter until that producer is established; it is not claimed as original previous-frame behavior. The original global actor/controller loop order is also under separate investigation before the production scheduler and actual pointer fixture are finalized. The preceding iteration8 M4/HidingReturn/Navigation PASS does not certify these new recovery changes.


### Iteration 9 follow-up: stored origin and global phases

The subsequent original watch `Nds_Recoil_Origin_Watch_2026-11-26.json` covers60 scenarios/1020 frames with parent, actual movement and SDK calls, with three initializer writes as a positive control. Covered paths make no writes to actor+6C/+70/+74 after initialization. Static inspection independently agrees within its stated range. The speculative previous-frame position adapter has therefore been removed. Production retains native stored planar coordinates initialized to0; recovery entry subtracts those stored coordinates from the current Q12 position. This is bounded evidence for the covered gameplay paths, not a proof that no unobserved code can ever write them. The existing world/native planar coordinate conversion remains the3D map adapter.

The global manager trace places actors before rope/tool controllers. Area now advances each actor's food transition phase, its native actor update and food SDK animation phase, then invokes the loadout-order controller coordinator. Rope18/20/17/19/37 generated by that post-actor controller are received by the next actor update. Field controller family order is supplied by the same loadout coordinator. This supersedes the earlier field/controller-before-actor scheduler description. Food animation is not placed in the post-actor field-controller bucket.

Full state8 cross-check also corrects the earlier HP0-before-brace assertion: new35 marking can return first, then19 sets the movement flag and updates brace,17 sets the drag flag,18/20 may enter recovery, and only then does ordinaryHP0 select10. Actual forced17 displacement is the selected state8 update and must not occur after HP0 selected10. State11 sets the17 drag flag before its other queries but applies forced movement only if its HP-half transition leaves it in11. Entering8 clears its prior brace flag/counter. An unmarked8 is not itself a reason to clear them mid-transition.

`HuntingNativeReactionOrderValidation` adds16 actual recoil adapter scenarios across30/60/120/144FPS, initialized-zero or explicitly supplied nonzero stored coordinates, and an actual animal blocker on the entry step. It checks rejected position with velocity halving, subsequent unblocked Q12 motion, unchanged stored coordinates, and saved11 entry on the16th tick. Explicit nonzero setup tests adapter inputs; it does not assert a gameplay producer for those values. The independent helper oracle validates the arithmetic, while this fixture validates real collision/surface/clock integration. Actual Unity PASS remains pending the root run.


### Final phase identity correction in iteration9

The native manager contains two distinct rope controllers. Selected type4 at+E0 (`0x02118418/0x02118424`) is the grip FSM before actors; loadout type1 at+74 (`0x021174B4`) is the drawing controller after actors. The earlier paragraph grouping all rope processing after actors is superseded by this identity trace. Area therefore invokes selected grip input first, each actor's food/actor/SDK phases, then loadout drawing/field controllers, then Hand (`+54/0x02116F68`, manager0x02120E40). Grip17/18/19/20/37 can be received in the same native frame; drawing35 is received by the following actor update. The independent selected Bomb/type7 pre-update behavior remains with the global-phase audit and is not inferred from numeric loop order alone.

Support-arrival transition was also moved before the selected-state fatigue update: normal light walk2 arrival enters19 without an extra walk-fatigue tick, while fast3 arrival enters idle1 and applies its one idle increment. A newly entered movement state records an entry flag so its arrival transition is not chained in the same tick; the marker clears at the end of that native update. Decoy destination override remains in the movement update after arrival transition, as the original helper does. Actual movement state reporting now includes a selected food/support destination before the first displacement, preventing its idle-only61-tick food decision from advancing during approach.
