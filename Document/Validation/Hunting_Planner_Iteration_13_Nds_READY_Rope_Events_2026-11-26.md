# READY/state10 rope event audit — 2026-11-26

ROM SHA256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

Original ARM was executed through `parent 0x0210EDFC -> child 0x0211097C -> generic FSM -> state transition/entry/exit/update -> common/counters`. The actual mode2 movement function `0x02110E54` and HP subtraction helper `0x0210F888` also ran. Result: **12 cases / 14 complete parent frames / 112 assertions PASS**.

| Initial state | Input | Result |
| --- | --- | --- |
| 10, timer1, saved11 | 17 or20 | Input ignored; state10, timer0, mark1, READY0; no forced movement. |
| 10, timer0, saved11 | 17 or20 | Expiry enters11; mark1, READY1; event is not redispatched to11, so no forced movement this frame. |
| 11, HP0 | 17 | HP stays0; mode2 moves3px toward the controlled goal; mark1, READY1. |
| 11, HP0 or499 | 20 | Ignored; no forced movement; mark1 and READY1 persist through the following no-input frame. |
| 11, HP500/max1000 | 17 | HP first becomes499, then recovery threshold is checked: remains11, READY1, moves3px. |
| 11, HP501/max1000 | 17 | HP first becomes500, then exits to1: READY0, mark1, no forced movement. |
| 11, HP500/max1000 | 20 | No HP subtraction; normal recovery exit to1, READY0, mark1. |

The state8 event20 mark-clear rule **must not** be applied to state10 or11. The original state11 transition never queries20.

## Addresses and order

- State10 transition `0x02114BB8`: timer expiry first; otherwise only53/58/55 are considered in this path.
- State11 transition `0x02114E38`: event17 query at `0x02114E48`; set inner+84 and visual+440; call `0x0210F888(parent,0)` at `0x02114E78`.
- `0x0210F888` is **not a presentation helper**. Mode0 subtracts1 HP and clamps0 at `0x0210F89C..0x0210F8B0`; mode1 subtracts2 (mode1 is outside this suite).
- State11 recovery check `0x021153B8..0x021153DC` compares the already updated HP against `5 * floor(maxHP / 10)`.
- State11 update `0x02115474` invokes `0x02110E54(mode2)` only while inner+84 is1. If the transition selected state1, generic FSM runs state1 update instead.

## Production comparison at iteration11

At the time of this read-only audit, `HuntingWildlifeAgent.cs` sets the event17 drag flag around line1041 and checks HP around line1051 but does not subtract the original1 HP before that check. `ApplyRopePull` also contains no such subtraction. The HP0 movement/mark behavior agrees, but the recovered HP500/max1000 boundary does not. This is reported for the next authorized source window; **no runtime file was changed by this audit**.

## Bounded scope

The initial FSM state, HP/max1000, mark1, saved11, zero inertia, event payload, position(100,100), and goal(120,100) are controlled. Terrain is ordinary ground and map dimensions are256; presentation/audio and unrelated outcome/RNG callbacks inherit the existing `WatchArm` fixtures. The event17 HP helper, actual navigation arithmetic, generic FSM, child/parent common and counters execute original code. This audit verifies actor receipt; rope controller durability, controller delivery order, rendering and hardware gameplay are outside its scope.

An initial exploratory trace treated `0x0210F888` as a no-op inherited fixture. It was discarded for HP-threshold conclusions after disassembly identified its real HP effect. All saved assertions execute this helper, and the corrected500/501 cases are included explicitly.

Reproduce:

```powershell
& 'C:\Users\PC1\.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe' -I -S Document/Tools/verify_nds_ready_rope_events.py 'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds'
```

Evidence: `Document/Validation/NdsReadyRopeEvents_2026-11-26.json`.

## Iteration12 authorized correction

After the read-only finding, the team lead authorized the narrow production change. `HuntingCaptureTarget.ApplyNativeReadyPullDamage()` now subtracts1 through the existing native HP clamp, and state11 dispatch calls it immediately after event17 drag-flag selection and before all field/recovery checks. The 12 independent original vectors were added to `HuntingNativeGunStateValidation` using real queued17/20 payloads and complete Agent ticks, with controlled initial HP/state/timer/zero inertia. Runtime validation is pending the root-owned Unity compile and execution; this document does not claim those managed checks passed yet.
