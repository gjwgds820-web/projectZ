# HP0 rope integration coverage correction — 2026-11-26

Programmer review for iteration12. Unity execution and independent planner scoring are pending; saving this fixture is not a PASS claim.

## Preserved coverage

The comparison baseline is `Hunting_Iteration8_Source_Snapshot.zip` → `Client/Assets/ProjectZ/MapEdit/Editor/NdsRopeIntegrationValidation.cs` (SHA256 `c37c02e0ba626d5c2dafedd8b1166428692f3c7719c495cedb22d4ed788478cd`). The source8 behavioral scope is retained and expanded, while timing expectations contradicted by the original actor/controller execution are corrected explicitly.

| Baseline behavior | Iteration12 actual-input coverage | Original timing rule |
|---|---|---|
| Movement at30/60/120/144 FPS | Existing positive-HP four-frame matrix remains; a separate HP0 matrix covers each FPS both before and after READY. | The native scheduler emits60 updates/second. Fractional render frames emit no fabricated displacement. |
| HP0 drag | Recovery10 checks only original recoil motion; READY11 checks3 native pixels per accepted17. | Actor10 ignores17, including its expiry update. Actor11 processes17 starting on the following update. |
| HP0 residual durability | Every HP0 frame checks positive residual durability and wear only when native ticks occur. | Controller damage/wear is independent of actor10/11 input acceptance. |
| HP0 break | Each FPS covers one remaining durability unit and164-pixel overreach, including raw measurement, broken6, then the next controller update returning to waiting. | Actor11 ignores20, preserving its existing mark and READY flag; a universal mark-removal expectation was incorrect. |
| Break HUD | Ordinary actor8 overreach retains measured reach/limit; ordinary durability break empties the gauge. HP0 actor11 shows its retained mark and waiting-reset durability. | Actor8 accepts20 and records its release; actor11 does not run that handler. |
| Hand after HP0 break | Each FPS performs the actual Hand press, then the native Hand phase, with exactly one collection and no duplicate on release. | Raw input and postactor Hand execution are distinct. |
| HP0 enclosure candidate and drawing exit (E4) | Each FPS draws an actual closed loop around marked HP0 READY11, verifies valid native classification, cleared drawing/sample state, queued35 from the geometric candidate, then actor receipt retaining its mark/READY. | Candidate query02065818 has no HP filter; recipient state11 rejects35. |

## Independent original evidence

- `NdsReadyRopeEvents_2026-11-26.json` / `Nds_READY_Rope_Events_2026-11-26.md`: actual parent→child execution of recovery10/READY11 events17/20; original movement mode2; mark and READY observations. READY11 event17 also subtracts1 HP before the recovery-half threshold, with a floor at0. The new FPS matrix uses HP0; the gun-state group covers499/500/501 separately.
- `NdsRopeReleaseRecovery_2026-11-26.json` / `Nds_Rope_Release_Recovery_2026-11-26.md`: release/waiting entry, retouch initialization, controller HP/wear independent of actor state, and recovery inertia.
- `Hunting_Enclosure_Integration_2026-11-26.md`: geometric query02065818..658B4, per-candidate16/35 emission2117EF4..7F78, drawing exit2117D24..7D68.
- `Nds_Tool_Actor_Schedule_2026-11-26.json`: preactor grip, actual actor tick, postactor drawing/loadout, then Hand. Original selector and loadout family enums remain distinct.

## Hold fixture correction

The iteration11 Hold failure happened after three controller-only slack updates queued37 without actor receipt. The original greater-event priority then prevented lower20 from replacing that pending37. Iteration12 runs the actual actor after each slack37, checks the queue is consumed, and records state/pending/HP/READY/mark/rope phase at all break boundaries. The final assertion still requires actual actor8 receipt20, mark removal, and recovery10; no forced queue clearing or weakened state expectation is used.

## Limits

The new fixture uses real ProjectZ pointer methods, native phase adapters, state transitions, UI updates, and collection. It remains a bounded scripted integration test in the current scene, not a claim of complete Nintendo DS hardware reproduction. Recovery movement is compared horizontally because terrain height and visual bobbing are3D presentation. The fixture preserves original population/equipment/records and restores the area timing carry.
