# NDS support lure controllers (2026-11-26)

Role: programmer. This is native-code comparison evidence; it is not a planner score or a complete Unity acceptance result.
ROM SHA256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

## Evidence

`verify_nds_support_lure.py` runs the original light and decoy transition/entry ARM routines on fixture inputs. It exports **75 scenarios / 114,915 controller frames** and **1,007 original SDK normalization vectors**. The decoy cleanup uses the actual SDK once-animation routine `0x0202D61C`, with NANR sequence metadata independently read from both `common/e002_hunt_decoy[2].nanr`. No original assets are copied into this project.

`validate_nds_support_lure.py` compiles the production `NdsSupportLureController.cs` and its independent comparison harness. **783,407 assertions PASS** against these native results. Fields checked include state, shared phase counter, position/direction, visibility, animation age, lifetime, stock commitment, random draw count and event order/position. This includes lifetime expiration, daylight/always/alternating light gates, manual/automatic/timeout-boundary decoy commitment, collision early/late, and cleanup.

The instruction runner models environmental callbacks (input, mine/map collision, rendering/audio) and divide/square-root hardware. Direction normalization itself executes the original `VEC_Normalize` instructions at `0x02002A74..2B7C`; hardware results use integer division/square root. This is not a whole-game emulator, proof of global RNG ordering, full collision-map geometry, or a substitute for actual FieldGear Unity tests.

## Production API and timing contract

`NdsSupportLureController` is pure C# without Unity dependencies. Coordinates are signed Q12 native pixels, while viewport origins are integer native pixels. RNG must be `NextRaw(178)`, which returns0..102; supplying a generic uniform draw changes the native stream.

- `TryPlaceLight(subtype,xQ12,yQ12,random)` succeeds only when inactive. Caller validates map/stock before this operation and decrements stock when successful. It completes the native placement transition; the next `TickLight` represents the following active update.
- `TickLight(pulseEnabled,random,emit)` emits event56 before decrementing lifetime. Even disabled light expires after4860 active updates. Active placement is ignored, including attempts to change subtype.
- `TryPlaceDecoy(subtype,xQ12,yQ12)` enters preview, with no stock consumption. Only one controller exists through preview/movement/cleanup.
- `TryCommitDecoyDirection(aimXQ12,aimYQ12)` queues a new-touch-down input. `TickDecoy` increments the preview counter first; timeout at181 takes precedence over a direction input on that same update. Commitment invokes `onCommitted` exactly once; caller consumes stock there. Movement starts on the following update.
- `TickDecoy(viewportX,viewportY,random,mineOrBlocked,emit,onCommitted,onReleased)` advances the FSM and then the visible main animation. `mineOrBlocked` receives proposed next Q12 coordinates. The integration must check mine first and map second. A blocked proposal does not change position.
- `Clear` clears both controllers. It does not refund inventory or imply a native refund rule.

## Light rules

Native placement `0x021276AC..277C8`, active transition `0x0212780C..278CC`, entry `0x021278D8..2794C`. Lifetime is32400*60/400 =4860updates. Pulse threshold is raw178%10+25; the next event requires counter>threshold, or26..35 enabled updates. Disabled updates preserve the pulse counter but still consume lifetime.

The pulse gate `0x0211F10C` reads `[[0x020FF008]+0x14]`. Companion source investigation traced this to the map-selection day/night snapshot at hunt entry in overlay12 (`0x02111E98..1F20`), not a fresh check of current hour each update. The production caller must preserve that hunt-entry value. Placement is permitted in daytime; the daytime map variant disables attraction pulses.

## Decoy rules and exact cleanup

Placement `0x0212B114..B1C8` enters preview. `0x0212B208..B37C` waits for a new touch-down at `0x0210DC9A`, or counter>180. Timeout aim is viewport + raw178*255/102 and raw178*191/102. It is not `%255`, a circle, or a point relative to the placement origin.

The native normalizer is followed by a fixed2048 multiply at `0x0212B3C8..B430`, giving0.5 native pixels/update with the original Q12 rounding. A zero aim delta remains zero; it is not replaced by an arbitrary direction. Movement entry `0x0212B58C..B664` consumes stock at saved player+A6C+2subtype. Moving transition `0x0212B43C..B57C` emits54 at counter>raw178%10+55 (56..65updates), before advancing position. Moving decoys have no fixed TTL.

Collision enters cleanup (`0x0212B754`). Both decoy NANR files have sequence1 once-mode durations[15,15]. Wrapper `0x0212B030` updates the FSM before the main animation, including outside the viewport. Therefore:

| Update relative to collision | Behavior |
| --- | --- |
| 0 | Enter cleanup, select sequence1, run first animation update |
| 29 | Thirtieth animation update completes sequence1 |
| 30 | FSM observes completion, selects sequence2, starts blink phase counter0 |
| 31..140 | Blink periods20,18,16,14,12,10,8,6,4,2 total110updates |
| 140 | Period reaches0, enter inactive, release controller |

This is **141 updates including the collision update**, or140 subsequent updates. Example: manual commit tick1, collision tick2, release tick142. Animation completion is not a guessed140/141second timeout. During blinking, each period becomes invisible at half-period and visible at the next period boundary. Main animation updates are skipped while invisible, which does not alter this phase-counter lifetime.

## Separate integration checks required

FieldGear must use these controllers rather than arbitrary60second Light/Decoy TTLs, preserve a single controller for each family, route native stock commitment and new-touch input, convert world coordinates to a stable native-pixel coordinate system, dispatch queued events with original per-actor priority, and verify mine/map callbacks in the actual Unity scene. These helper checks do not establish those integration requirements by themselves.
