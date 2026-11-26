# Equipment round8: actor-event boundaries

Programmer source report. Round7 actual Unity passed FieldStates, BombReaction and GunStates; the complete suite was21/29. This round remains unaccepted until the new frozen sources are compiled and executed together.

## State4 natural rest

The original actor matrix executes the gun or field helper before clamping fatigue to70% of maximum for accepted46/53/55/58. GunKit snapshots state4 before hit and clamps after its helper, preserving Sleep80% ->70%. Field handlers do the same only after range acceptance. Out-of-range field events leave natural rest/fatigue unchanged. Mark35's separate no-clamp exit is implemented by the Agent owner.

Evidence: NdsActorEventMatrix_2026-11-26.json and Nds_Actor_Event_Matrix_2026-11-26.md. The five original rest cases include fatigue900/max1000, gun Sleep800 then clamp700, and unchanged900 for mark35.

## State5 bite-before-event ordering

Food ownership now advances its original animation clock before deciding whether the queued actor event can be queried. A final bite, or a fresh frame1 seeing an inactive food source, returns idle first and consumes the queued event without applying it. Food inactivity/fullness do not cancel state5 on frame0 or an already-latched frame1.

A source depleted by one animal retains the other animals' inactive meal references until their individual next fresh frame1. It is already invisible and no longer consumes placement capacity or blocks a new placement. Each waiting eater can still receive permitted events before that boundary. Positive stock is consumed before the fullness comparison, including the original already-full case255 ->256 for a positive one-unit bite. There is no fullness clamp.

Evidence: NdsEatingEventBoundary_2026-11-26.json,192 original ARM cases. Stage0 has zero bite; amount assertions use the additional positive-bite stage1 cases. The producer calls Agent.FinishNativeFoodBeforeEvents, and the actor consumes this marker once during its next native tick. Full Area ordering remains Field then Actor.

## Rope brace and event gates

Only actor state8 with positive HP advances brace RNG/counter. Other states preserve the existing brace flag/counter, so the rope controller continues its ordinary HP and existing strong-wear accounting. A resisting taut/strong-braced rope emits event19 for actor dispatch; it does not force a reaction at producer time. Agent owns the original accepted-state matrix and the shared event-slot priority. State8 HP0 enters its down transition before any new brace draw.

GunKit also explicitly guards the original event46 state set, protecting direct production handler calls as well as the shared actor dispatcher.

## New production integration fixture

Editor/HuntingFieldEventBoundaryValidation.cs, entry Validate():

- SleepGun on natural rest applies80% then70%.
- Field53/55/58 inside/outside range preserves the original rest clamp ordering.
- Production food/actor event46 and53 at final/nonfinal/inactive/full/latched-frame boundaries.
- Already-full freshframe1 still consumes one portion before returning idle.
- Two eaters sharing a source keep separate animation boundaries after its deactivation.

The existing FieldEffects assertions were not weakened. This document is source evidence, not a claim that the new Unity fixture passed. Original ROM execution and production integration results remain separate.
