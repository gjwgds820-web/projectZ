# Natural rest and status integration — 2026-11-26

## Saved production changes

- Per-animal fatigue remains independent of `HuntingDayNightCycle.hour`; no 21:00–07:00 forced sleep was restored.
- Cache the fatigue RNG callback once at startup rather than allocating a closure every update.
- Disabling an animal interrupts natural rest, clears delayed food/status effects and route state, and resets the awake animation when re-enabled.
- `ApplyNativeGunSleep()` now returns acceptance, sets fatigue to `8 * floor(maximum / 10)`, and can return to idle without requiring a prior gun-stop timer. It does not create an arbitrary fixed sleep timer.
- `ApplyNativeGunStun(seconds)` returns acceptance and immediately enters stun when there is no preceding shot stop. With a shot stop, the existing deferred follow-up is retained.
- `EatParalysisMeat()` adds the two-second delay, then `20 + roll(10)` seconds of stun, with family-10 classes 0/1 always, 2 parity roll, 3 immune. The field item retains ownership of food consumption/fullness.
- Food lure family 4 class 3 now has zero acceptance; classes 0/1 remain 90%, class 2 50%.
- Normal movement applies one-third displacement for drowsiness or active poison. Fleeing and rope-forced movement bypass this reduction. Refer to `Nds_Movement_Status_2026-11-26.md` for the independently checked ARM branch.

## Verification

`Document/Tools/validate_nds_fatigue.py` compiles the actual production `NdsWildlifeFatigue.cs` with the installed Unity compiler/runtime, without launching Unity.

Result: **159 assertions PASS**, covering stages, rest entry/countdown, full-stomach increments, sleep ammunition, drowsiness hysteresis, interruption, pauses and 30/60/120/144 FPS agreement. This is a production-contract test, not newly obtained ARM execution evidence.

`Tools/Project Z/Wildlife/Validate Natural Rest (Play Mode)` replaces the obsolete Night Sleep validation. It uses disposable catalog clones, adds Agent before the RequireComponent Target, and checks clock independence, rest poses, fixed position/facing, waking, disable cleanup and status integration. It does not require exactly ten spawned animals.

**Unity Play Mode/animation checks have not been executed by this task.** The parent task owns final compile and live verification.

## Remaining boundaries

- ProjectZ continuous 3D displacement approximates the native fixed-point signed component truncation; the one-third mode selection is the part integrated here.
- Native fast free-wandering has its own state/RNG/social transitions and is not introduced by this patch. ProjectZ ordinary free walk currently maps to native mode 0.
- Existing gun follow-up cancellation for a bound, collected or exhausted target remains intact; full status-transition parity while already roped still needs its original-state dispatch validation.
