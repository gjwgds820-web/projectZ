# Equipment round 7: integration changes and validation status

Programmer report. Round 6 actual Unity: 25/26 groups passed. Round 7 is not yet accepted; source freeze and the new Unity run are still pending.

## Normal-wire fixture correction

The failed assertion assumed every native normalization yields an ideal unit direction. Original SDK execution proves that the integer reciprocal can truncate to zero for large triple-cross vectors (for example, wire length128 / offset8). The runtime already matches the original oracle and must not be changed to Vector3.normalized.

The actual moving-actor fixture now uses the authored native Alpha length64, checks contact rejects the movement candidate without teleporting, and checks FastWalk selection. A separate independently confirmed original ARM vector A=(0,0), B=(0,64), candidate=(-8,32) is fed through the production Field-to-Agent callback. Current=(-9,32) must produce destination=(-41,32), exactly32 native pixels away.

## Bomb state15 and deferred outcomes

- Field event53 queues the actor reaction before HP damage, matching original entry physics then damage. Ordinary bomb damage uses resistance family2; mine damage uses family7. Reaction physics uses family2 for both.
- The actor state15 accepts only event53 reentry. Events46/55/58 are consumed and ignored during this reaction. Controller status58 at update264 is not proof of an immediately applied sleep/stun effect.
- Reaction completion calls the original-type outcome using separate BombSleep/BombStun APIs. HP0 does not suppress outcome selection. Mine and normal bomb default to idle. Sleep uses fatigue80%; stun enters state17 with raw178%10+20 seconds.
- Flash uses its separate HP-independent blind API. A range-accepted event58 outside reaction clears gun stop and resolves to idle/status.
- New FieldEffects checks distinguish controller event58 from actor reaction completion and verify HP0 Blast/Sleep/Stun outcomes without inventing collection readiness.

## HP and native READY flag

Original damage0x0210F968 changes HP+4E8 only. The 20-case original ReadyBoundary execution confirms HP0 idle and bomb completion do not set READY+4F8; Hand sends visual event33, not collection22.

Target.NativeReadyFlag is now independent of the legacy IsExhausted depletion/recovery diagnostic. IsReadyForCollection checks only NativeReadyFlag or completed trap hold. Target.EnterNativeReadyState is called only by actual state11 entry0x02115428; trap center retains its separate readiness at0x02116138. State8 HP0 enters state10's15-update counter before state11. Actor/common execution order and exact entry tick belong to the movement integration and its original trace fixture.

Recover does not directly clear READY. When recovery reaches half HP in the parent common update, READY stays true for that update. The following state11 transition invokes Target.ExitNativeReadyState and returns idle. Bomb completion is explicitly a no-op for readiness.

## Enclosure/touch integration

Target.QueueNativeEnclosure delegates to Agent.QueueNativeEnclosure(Action). Accepted event35 receipt executes Bind and RopeCapture.AcceptNativeEnclosureMark, then enters the original7-update reaction6. Input reservation and actual rope marking are distinct.

During actor states6/7, Target.TickRopeResistance preserves the existing brace flag, counter and multiplier, without drawing new brace RNG or decrementing its counter. Rope-controller HP damage and durability processing continue separately. Actual candidate movement is rejected by the Agent reaction gate. Existing source ownership/loop registration remains unchanged.

## Pending acceptance

1. Finish Agent state10/11 and parent-counter integration; update legacy immediate-HP0 collection fixtures to actual transitions.
2. Compile the frozen combined sources.
3. Run FieldStates, BombTimeline, new BombReaction/Touch and the complete Unity suite against the same source snapshot.
4. Retain original ARM evidence and production integration results as distinct evidence. No score or Unity PASS is claimed from this source memo.

## State10/11 field-event boundary addendum

Original state10 0x02114BB8..0x02114CB8 accepts53/55/58 while its parent timer is positive. Timer expiry takes precedence and enters11. Original state11 0x02114E7C..0x02114F48 also accepts53/55/58 before testing the half-HP recovery threshold.

Target.CanReceiveNativeBombEffects therefore bypasses the generic READY rejection for these three field-event codes only, while still rejecting hidden/collected/trap-owned targets. Gun, food and enclosure guards are unchanged. Range checks run before the accepted transition calls CancelNativeGunOutcome (or BeginNativeBombReaction), which cancels the state10 timer and exits state11 READY. A resisted status effect still transitions to idle; an out-of-range event does not clear the readiness state.

FieldEffects now exercises12 production cases: actual flee8 HP0 ->10 / wait to11, then production queued53/55/58, each in and out of range. The status cases use resistance3 to verify READY exit is tied to an accepted transition, not successful status probability. Exact timer-expiry/parent-recovery ordering is covered separately by the Agent integration fixture.
