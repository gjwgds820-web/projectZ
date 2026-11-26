# Native rope release / break recovery — 2026-11-26

Programmer audit for R8. The initial audit was read-only. Source9 adds the separately verified NdsRopeRecoil helper; Actor/controller integration is validated independently. Original user ROM SHA-256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

## Release and break emission

| Rope controller state | Trigger | Native action |
|---|---|---|
|3 slack,4 tension,5 strong tension|Pointer no longer held, or controller input18|Send target event18 and return waiting1 before durability/damage arithmetic. The transition itself leaves durability/capacity/fractional damage unchanged; the subsequent waiting1 entry resets remaining/capacity/maximum (see below).|
|3/4/5 while still held|Ordinary update|Run original distance/durability/damage helper; slack sends37, tension sends19, strong helper may send17.|
|6 broken|Next transition update after arithmetic selected6|Send target event20, return waiting1. State6 entry is sound/animation; the event20 is emitted by its subsequent transition.|

Addresses: release `0x02119128`, `0x02119310`, `0x0211949C`; broken transition `0x02119604`; arithmetic/break selection `0x021184C8..0x021187F0`.

The inspected ordinary stylus path uses globals0x0212E274/240=0. Alternate global input-mode paths are visible in the static code but are not equated with user-facing pause/tool-switch semantics without a separate producer trace.

## Waiting entry and retouch initialization (source9 correction)

The state table at `0x0212D380` links waiting1 transition `0x02118C8C` and entry `0x02119038`. Every transition back into waiting1 executes that entry: it loads the selected rope durability byte, multiplies it by60, and sets remaining+30/capacity+34/maximum+38 to that value. This applies after ordinary release and after broken6. The preceding transition-only observation must not be interpreted as preserving worn durability through a release/regrab cycle.

Waiting1 entry does not clear fractional damage+40. The subsequent marked retouch transition does clear both damage rate+3C and fractional carry+40 before calculating its new rate (`0x02118D84..D90`). Thus regrabbing also starts a new fractional accumulator. Three original entry executions and three retouch executions record this difference explicitly. The one SMULBB instruction is explicitly modeled after checking its exact original opcode; surrounding load/store instructions execute in the limited ARM interpreter.

Retouch reaches rope2, whose entry `0x021190F8` is sound-only and update `0x02119120` returns without arithmetic. On the next controller frame, transition `0x02119084` selects3 if still held, or1 if released/input18; it does not emit target18. The first held distance/damage arithmetic therefore occurs in the subsequent state3 transition, not on retouch or the2-to3 update. Three state2 entry/update/transition cases verify this distinction.

## Actor reactions

| Current actor state | Input | Result |
|---|---|---|
|8 flee/rope|18 release, HP>0|Keep mark+118, save8, enter10.|
|8 flee/rope|18 release, HP0|Keep mark+118, save11, enter10.|
|8 flee/rope|20 break|Clear mark+118, enter10, **retain existing saved+54**. Ordinary marking through6 has saved8; this branch does not independently choose a new return state.|
|10 recovery, timer>0|17/18/19/20/35/37/46|Ignored; the transition only queries53/58/55.|
|10 recovery, timer0|Any pending input|Return saved state before input queries.|

The release/break reaction is not an immediate flee resume. Entry10 sets parent timer15; parent decrement happens in the entry update. Frames1..15 remain state10 (frame15 ends with timer0), and frame16 returns saved8 or11. Existing full-parent common-order evidence establishes this ordering; this audit explicitly sequences the same original transition, update, and parent decrement.

A break event sent while actor10 is active is itself ignored by that state. Therefore do not assert that every possible controller break instantly clears the actor mark: the ordinary actor8 event20 branch clears it, while other-state handling must follow its own dispatch table.

The state8 transition processes brace before18/20: it clears movement-half+58 for the non19 event, decrements the existing bracecounter+1B0, and only clears parent braceflag+4FC if the counter reaches0. Neither the18/20 branch, state8 exit nor state10 entry immediately clears a still-positive bracecounter. Six original transition/exit/entry executions check counters0/1/5 for both events. The eventual state8 entry resets both brace fields (`0x021148B4..48C0`).

## Movement during the15-tick recovery

State10 has its own movement update `0x02114D74`. Entry `0x02114CB8` subtracts the stored actor+6C/+70 planar values from current position (initialized to zero; see the independent write-watch evidence below), triples that vector, and normalizes it to5 pixels only if its magnitude exceeds30 pixels. This is not a universal5-pixel clamp: a3-pixel current-minus-stored vector produces9 pixels of initial inertia.

Independent source9 audit `Nds_Recoil_Origin_Write_Watch_2026-11-26.md` / `Nds_Recoil_Origin_Watch_2026-11-26.json` executes manager-to-parent-to-child and actual movement/SDK paths:60 cases,1,020 frames, with zero writes to actor+6C/70/74 after initialization. Both zero and sentinel values remain unchanged; the initializer's three zero stores are detected as a positive control. The earlier interpretation as last-frame displacement was incorrect for these covered paths. The default native recoil source is the stored zero origin; translating that origin into the3D map belongs to the explicit geometry adapter. A previous-position update must not be invented in the native helper.

Each state10 update proposes position plus this residual vector, then halves its X/Y velocity with integer truncation toward0. A blocked map cell rejects the position update but still halves the vector. The entry update already runs this movement. This permits decaying inertia; actor10 does not process a new rope17 movement command.

The independent SDK Q12 oracle covers zero, positive/negative/diagonal current-minus-stored vectors and blocked/unblocked movement,38 full15-update traces.

## Retouch and damage are separate from actor command acceptance

Rope waiting1 retouch `0x02118C8C` checks the actor mark+118; it does not test the actor's inner state10. Controlled original runs at actor8/10/11 all take the marked-retouch path, broadcast disturbance16, send35, and return rope state2. The stage0 damage-rate branch is controlled for these retouch acceptance tests; existing rate initialization audits cover other stages.

Consequently retouch can restart the rope controller while actor10 still ignores35/17/19/37. Rope arithmetic `0x021184C8` calls HP damage directly, independently of that actor input acceptance. Original arithmetic cases with actor8/10/11 and identical100HP/200durability demonstrate the same results:

| Pointer distance | HP after one arithmetic call | Durability after |
|---:|---:|---:|
|50px|99|199|
|100px|98|199|
|161px|98|0 (break selected)|

These numeric cases use damage rate4096, zero fractional carry and normal resistance. They show that reheld tension can damage during actor recovery, while its new forced movement commands remain rejected. They do not mean damage continues after pointer release without retouch: release exits before arithmetic.

## Evidence and limits

`Document/Tools/verify_nds_rope_release_recovery.py` produces `Document/Validation/NdsRopeReleaseRecovery_2026-11-26.json`:

- 9 release/held-input emission cases;
- 1 original broken-state emission;
- 12 actor18/20 saved-state/HP/mark cases;
- 7 actor10 ignored-input cases;
- 38 original Q12 inertia traces;
- 9 actual damage arithmetic cases across actor8/10/11;
- 3 marked-retouch acceptance cases;
- 3 waiting1 durability-reset entries;
- 6 brace transition/exit/entry cases;
- 3 retouch state2 entry/update/transition cases.

Original transition/entry/update instructions and SDK vector arithmetic execute. Target lookup, projected actor origin, input, presentation, map occupancy and the stage0 lookup fixture are controlled. Held arithmetic is an explicit stub in the release-emission subset, and is separately executed in the damage subset. This is bounded instruction evidence, not full Nintendo DS hardware/gameplay or ProjectZ navigation validation. Source9 integration must preserve these entry/transition distinctions; no full gameplay claim is made by this bounded oracle.
