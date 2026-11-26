# Hunting gear round9 — programmer checkpoint

This records production changes and original evidence, not a Unity acceptance result.

## Original evidence

- `Validation/NdsLureOwnership_2026-11-26.json`: 110 original ARM cases. Native food pointer, light flag, and decoy flag coexist. Food idle selection precedes light destination choice. Movement modes0/1/3 overwrite the current goal with the moving decoy; mode2 does not. Inactive decoy clears only its flag and sets destination to self. State2 arrival checks food before light rest. Food exit clears only the food pointer. Persistent light flag supplies resistance class1 even during food approach/eating.
- Light idle branch02112D28..2DD4: TTL0 or stored source beyond128 clears light and retains the old destination. Exactly idle gate+mode draws occur; no new destination draws. Previously Unity fell through to general roaming and consumed extra RNG.
- `Validation/Nds_Food_Schedule_2026-11-26.json`: independent original manager/actor/SDK execution. Main actor is processed before mainSprite SDK and before viewport culling. Initial state5/frame0/counter0 bites at updates26/82/138. Actual state2->5 entry updates SDK once in that same manager update; entry included as update1 still gives bite26. Offscreen behavior matches.
- Original selected-tool selector values are not loadout-family IDs: selector4 is RopeGrip at global+E0 and selector7 is the pointer controller at global+A8. Neither is Bomb or Gun. These selected input phases precede actor32 slots. The original loadout controller loop runs after actor32 slots. Family1 Rope,2 Gun,3 Wire,4 Food,5 Decoy,6 Light,7 Bomb,8 Mine,9 CaptureTrap. Family list order, not an invented fixed Field->Rope order, must govern post-actor production dispatch.
- Actor8 release18/break20 preserve brace until normal state8 bookkeeping/entry. Event20 clears the mark only when accepted by the actor. State10 ignores20. Rope waiting1 entry restores remaining/capacity/maximum from selected durability; new grip resets rate/carry separately.

## Production changes saved

- Target queue18/20 wrappers; accepted20-only mark release; waiting durability reset; no-resume drag setter; brace arithmetic as actor8 receiver rather than controller producer.
- Field actor food processing and SDK animation separated into `TickNativeFoodActor` and `TickNativeFoodAnimation`. `TickNativeFamily` supports committed loadout dispatch. Each controller broadcasts directly to the existing per-actor highest-code/first-equal pending slot; spatial checks remain deferred to receipt.
- Food latch consumes the previous SDK frame, then SDK advances separately. New meal starts at clock0. Original fresh-frame1 final/inactive/fullness early-return behavior is retained. Food approach identity is stable even if decoy changes the movement goal.
- Independent light/decoy attachment flags survive owner changes. Food/rest/capture interruptions clear active movement ownership without deleting those native flags. Decoy source end is noticed by movement, not eagerly during eating. Light expired/outside branch retains the old goal and draws no replacement coordinates.
- Spark fixture now distinguishes timer0 logical14 from following update17 entry. WildlifeCapture fixture waits through actual native state10 before Hand collection.
- New `HuntingLureOwnershipValidation.Validate()` tests real map movement toward decoy despite a different food approach, persistent light resistance, source-end handling during eating, restoration, and expiry goal/RNG boundaries.

## Verification status and limits

Round8 official Unity evidence remains intact. This checkpoint is round9 work in progress. Managed compile was run during integration and found one Editor-only inaccessible API use in the new fixture; it was corrected to reflection without widening production visibility. Final managed compile and root-owned Unity execution are still required.

Actual Unity navigation is a declared3D adapter, not native screen-pixel collision parity. Controlled original owner cases do not prove unrelated global scheduling. Input placement intents and full loadout-order dispatch are being integrated with root/species/movement owners; this document does not claim they passed yet.

## Placement intent integration

`QueueNativePlacement` and `QueueNativeWireAttempt` retain one pending placement intent per native family. Their completion callbacks update user-facing results only when the committed loadout family processes the intent. Lifecycle clearing explicitly drops pending intents; ordinary tool switching is not assumed to cancel native controller state. Exact placement-entry/update inclusion is being checked against original FSM order before final freeze.

## Final round9 source freeze (before official Unity)

Original placement timing is now resolved. Bomb/Mine generic allocation creates slot state2 before the same family update's slot pass (`21251C8/2125224`, `21285F4/212865C`). Pending placement therefore commits before helper Tick. Light's pulse and TTL are transition1 (`212780C`), and Decoy's preview counter is transition1 (`212B208`); both have no-op updates, so entry commits after the old controller tick. Completed Wire stores counter600/state5 at `2127430..743C` and skips to the next slot; only later updates decrement state5 at `21274C4..74D4`. Production wireTicks counts601 updates until release, including native counter0.

Target, FieldGear, FieldEffectsValidation, FieldEventBoundaryValidation and new LureOwnershipValidation are saved/frozen. WildlifeCaptureValidation ownership was handed back to root after preserving the16-update READY correction. The new route suite also advances actual actor arrival to verify Walk2->LightRest19 consumes no walking fatigue and Fast3->Idle1 consumes the new idle increment. `git diff --check` on owned sources was clean. A mid-integration managed Runtime/Editor compile passed; final snapshot compilation and real Unity results belong to root and are still pending.
