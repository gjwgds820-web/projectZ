# Gear revision3: implementation and evidence

Programmer handoff,2026-11-26. Runtime source is frozen for the root's current Unity20-group run.
Passing this revision's static/managed tests does not certify a95-point score or full NDS parity.

| Production location | Behavior | Native evidence |
|---|---|---|
| HuntingGunKit.cs:94 | Sleep class2 raw178 parity; stun class2 raw179 parity; other classes consume no parity draw | 02111E18/02111EB8 |
| HuntingGunKit.cs:118 | One gun event per struck actor in a trigger, even when several scatter samples overlap | 02043424..020434CC rejects duplicate pending46 |
| HuntingGunKit.cs:160 | Native stun duration is deferred to actual state17 entry | 021163B8..63E8 raw178%10+20 |
| HuntingFieldGear.cs:129 | Contact rectangles from animation0/cell0: small mine16x8, huge/catch16x12, prison28x16; strict edges | 02047260/0204722C getters, source NANR/NCER metadata |
| HuntingFieldGear.cs:142 | Food/mine/bomb capacity10; capture family capacity1; food/mine/capture no arbitrary TTL | 02116B64,02127C50,021249F8,02128B14..291C0 |
| HuntingFieldGear.cs:161 | Explosion radius96, flash256; exact edge excluded; Flash HP damage0 | 021121A0..21EC; event53 damage-state15 versus event55 direct21F0 |
| HuntingFieldGear.cs:224 | A third wire gesture removes the opposite/oldest active slot immediately; cancellation does not restore it | 02126E70..26EA0 |
| HuntingFieldGear.cs:312 | Mine contact arms a two-update delay; then a radius96 area explosion damages all eligible actors | 0212806C..28110, event53/type2; 02115FAC..1601C |
| HuntingFieldGear.cs:396 | Magnet classes0/1/2 remain held while any active wire exists; class3 immune | 02111910..1197C,02115620,02115804..1581C |
| HuntingFieldGear.cs:409 | Spark classes0/1/2 enter30-update shock even if integer HP damage0, then native paralysis; class3 immune | 02111988..11A18,02115A68,02115864,021163B0 |
| HuntingFieldGear.cs:432; HuntingCaptureTarget.cs:258 | Capture trap first claims/approaches, not immediately Hand-ready; arrival within2units makes positive-HP actor collectible | 02116180,02116058..16138; event22 path0211706C..17108 |
| HuntingCaptureTarget.cs:188 | Native poison damages HP without generating an unrelated escape threat | 02110A8C->0210F968..F990 |
| HuntingFieldGear.cs:480 | Nearest available food,16/32 portions, side16-unit approach and stage bite amounts | 02112B40..2C0C,02116E7C..6E90,02113B94..3D4C |

## Verification delivered

- `verify_nds_field_events.py`:3,780 actual ARM cases:radius2,012, nearest-food1,000,
  event dispatcher768. No full-game native execution is claimed.
- `verify_nds_trap_wire_native.py` (independent programmer):56 instruction guards,
  capture FSM3 states, native tables and4 sprite contact rectangles.
- `HuntingFieldRulesStandaloneValidation.cs`:prior compiled revision passed1,380 checks;
  revision3 adds mine/capture capacity and strict contact boundary checks. Recompile/run required.
- `HuntingFieldEffectsValidation`:actual production food/states/contacts/deferred mine AoE,
  magnet lifetime,Spark chain,positive-HP trap approach/Hand collection/consumption.
- `HuntingEquipmentValidation`:actual Fire with deliberately overlapping target hit bounds verifies
  one configured stop per target per trigger. This does not resolve scatter payload byte2.
- `HuntingFieldGearValidation`:gesture-start replacement versus invalid completion/empty inventory.
- Independent input regression `HuntingWireGestureValidation` was assigned to the species programmer.
- The earlier Flash boundary fixture failed because percentile70 is not necessarily the first draw
  of a seed. The corrected fixture finds a reachable stream state and replays draws to that state;
  it still checks the exact69/70 boundary rather than weakening the assertion.

## Open items and limits

1. Food consumption still occurs on the quarter-second field pulse. Native animation14 starts its
   first bite after25ticks and normally repeats every56ticks; species93/131 use31/62. Marked animation24
   has additional differences, including species191's single-frame no-bite case. This is queued for
   revision4 and must remain a failed/unverified F2 timing item in revision3.
2. Bomb controller shared counter and Flash fade sequence are being independently implemented in
   a later revision. The current provisional per-item4.15seconds is not full native parity.
3. Gun visual-slot saturation and scatter payload byte2 remain unresolved. Native dispatcher copies
   byte2 without normalization, and the scatter constructor does not initialize it.
4. Native 2D contact coordinates are mapped to ProjectZ worldX/Z with WorldDistance; the3D navigation
   collision adapter is separate from the verified2D rectangle and radius arithmetic.
5. Exact global RNG draw ordering for all actions, repeated gun-hit follow-up replacement and some
   bound/capture-status interactions still require targeted combined-state tests.
6. Food's zero-distance sentinel edge case is excluded from the nearest-food ARM comparison.
7. NativeFieldTableVerified and NativeSpecialEffectsVerified remain false.
