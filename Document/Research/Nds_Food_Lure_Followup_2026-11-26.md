# Native food, light and decoy follow-up (2026-11-26)

Role: original-code programmer investigation. This is source/metadata evidence, not a whole-ROM playthrough or a Unity acceptance result.
ROM SHA-256: `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

## F2 food consumption

Eating state5 transition `0x02113B94` reads the SDK frame **index**, not elapsed seconds. Entry `0x02113EE4` requests action14 through `0x0210F5E8`; parent+0x118 nonzero maps14 to24. Setter`0x0210F6D8` and actor event35 mark the persistent rope-bound flag; event20 clears it at`0x021143D4..43F4`. It corresponds to IsBound, not generic capture-attempt state or active dragging. `0x02113BC4..13BF4` clears actor+0xE at frame0 and bites only on the first frame1 update. Repeated frame1 updates do not bite. Thus a universal0.25-second pulse is not equivalent.

All216 main digimon NANR resources have actions14/24. Standard durations are[25,31], playmode2(loop), loopstart0. Original species93(`m326_cockatrimon`) and131(`m375_akatorimon`) instead have normal[31,31], marked[31,37]. Species191(`m505_grankuwagamon`) has marked[31] with no frame1, so this sequence never invokes the native bite branch. All other species have two frames[25,31]. Numeric metadata is extracted separately; no art payload is copied.

SDK `0x0202D61C..D7CC` adds Q12delta, and advances when counter >= duration<<12 (`0x0202D7B0`). With zero initial counter, speed4096 and delta4096, the frame changes after25 animation updates, not26. Exact actor-loop observation order must be verified separately before equating that to the first game-update bite. The common renderer`0x021211CC` can skip animation advancement outside the viewport, but its direct linkage to the main creature sprite update has not been established. Main creature scheduling/visibility must therefore remain explicitly unresolved; these verified values are animation-update timings.

`0x02113CB4..13D4C` stage amounts are[0,1,1,1,2,3,4]. If remaining>amount: subtract amount, add fullness amount, increment fatigue+0xC by1; return idle if fullness >= species maximum. If remaining<=amount: add remaining fullness, set portions0 and active0, immediately return idle. This final-portion branch does **not** increment fatigue. No fullness clamp exists in this branch. If food became inactive, the early branch at`0x02113C00` exits before consuming.

Food interest61-update decisions, sticky threshold and ten-slot nearest selection were already independently checked in `verify_nds_field_events.py`. A shared pulse remains insufficient to reproduce the bite latch, animation cadence and final-portion behavior.

## F4 light installation and lifetime

| Rule | Native evidence |
| --- | --- |
| Single controller, two states, one main sprite | init `0x02127618..27650`, FSM table`0x0212DE48` |
| Placement only in inactive state0, event26 | `0x021276AC..277C8`; active handler has no event26 branch |
| Reject zero stock or blocked map cell | `0x021276E8..27738` |
| Stock decrements on successful placement | save+A70+2subtype, `0x0212773C..27758` |
| No daytime placement rejection in this handler | complete state0 transition above |
| Initial lifetime4860 native updates | `0x02127924..27944`:32400*value(0x020C7F78=60)/value(0x020C7F7C=400) |
| Lifetime decrements every active update;<=0 returns inactive | `0x021278AC..278CC` |
| Active re-placement is ignored, not a replacement/extra slot | active transition`0x0212780C`, FSM table |
| Inactive entry clears spriteactive and lifetime | `0x021277E8..277F8` |

Light event56 only advances its pulse counter when`0x0211F10C` returns nonzero (global`[[0x020FF008]+0x14]`; the selected map-variant dark flag, established below). TTL decreases even when that flag is zero. Threshold is raw stream178%10+25; emission uses counter>threshold, i.e.26..35 enabled updates. See`0x02127818..278A8`, initialization`0x021278F4..27928`.

## F2 light attraction and persistent state

`0x0211252C..12604`: resistance index5; normalize class max(0,resistance-1). Tables at`0x020C93AC`, stride16: Alpha[60,0,0], Beta[0,60,0]. Draw `NextScaled(32767)%100` **before** checking distance; successful probability branch then requires squared distance<128^2. Destination is light source plus two independent scaled200-100 axes(-100..99). Success stores source and actor+0x1A4=1. States1/2/3 process event56 only while that flag is0 (callsites`0x02112968`, `0x02113330`, `0x0211371C`). It is not a fresh probability roll each common0.25-second pulse once attached.

On destination arrival, state2 sends a light-attracted creature to state19 (`0x0211344C..1345C`). State19 entry `0x02116858` waits(raw178%8+3)*60=180..600 updates and randomly picks animation13/14/28 via raw178%3. It then returns state1. The state1 destination logic`0x02112D28..12DD0` retains the light flag while light lifetime!=0 and actor remains within radius128 (clears for squared distance>128^2; exact boundary retained). It chooses a new offset around stored source. If light is gone, or actor escaped range, flag clears. This is a persistent attracted roaming/rest cycle.

## F4 decoy installation, commitment and cleanup

| Rule | Native evidence |
| --- | --- |
| Single controller, four states | `0x0212AFD0..B028`; main+effect sprites belong to one controller |
| Placement only inactive0; stock>0 and mapvalid | `0x0212B114..B1C8` |
| Placement enters preview1 without stock decrement | same transition, inactive entry`0x0212B1E0` |
| Preview chooses direction after counter>180 or a new touch-down at0x0210DC9A | `0x0212B208..B37C`; random destination uses viewport X+scaled255 and Y+scaled191 |
| Preview exit halves normalized direction:0.5 native pixel/update | `0x0212B3C8..B430` |
| Stock decrements only on movement2 entry | save+A6C+2subtype; `0x0212B5E0..B604` |
| Moving state has no fixed lifetime counter | complete transition`0x0212B43C..B57C` |
| Movement collides with mine or blocked map then enters3 | `0x0212B0D4..B10C` and`0x0212B43C..B57C` |
| Moving decoy can trigger mine | helper calls mine contact`0x021289C8` |
| State3 waits animation1 finish, switches animation2 then progressively blinks to disappearance | `0x0212B688..B7BC`; exact total depends on NANR animation timing |
| Active event26 placement is not processed | states1/2/3 transitions; no duplicate controller or replacement |

Root independently traced new-touch detection: input update`0x0204CA5C`, previous touch bits atbase0x0210DC90+36, current bits inr9, `0x0204CB2C..CB34` stores(~previous & current) atbase+10=0x0210DC9A. It is a rising edge, not held or release input. Thus a second touch-down commits preview direction, or preview automatically commits at181 updates.

State2 counter threshold raw178%10+55, emission counter>threshold gives56..65 updates, broadcasts event54. It then advances in the fixed direction, rather than following a circle around its placement origin. Decoy render update explicitly advances animation even outside viewport (`0x0212B06C..B074`).

## F2 decoy attraction and tracking

`0x021123B0..12458` rejects actors already marked actor+0x1A0. Resistance index6 normalized max(0,resistance-1), tables`0x020C92A0` stride20: [60,10,0] / [100,40,0]. Native scaled32767%100 draw precedes distance check; squared distance<96^2. Successful event54 in states1/2/3 sets decoyflag1 and enters state2. Movement helper`0x02110E80..10EF4` tracks current decoy coordinates every movement update while decoy state==2; if it no longer moves, it clears the flag and sets target to the animal's own current position. Light and decoy have **separate** attached flags. A generic IsFieldLured flag bypassing both probabilities or changing lure ownership on every pulse is not equivalent.

## Explicitly not established

- Native loop invocation ordering relative to renderer and actor transition (first wall-clock bite tick), viewport behavior of ProjectZ's 3D presentation.
- Native world-map local-dark geometry is not re-created by this helper; ProjectZ selects an explicit native map variant. The selected flag/variant branch itself is verified below.
- Decoy cleanup has now been independently executed by the support-controller investigation:141 updates including collision,140 subsequent updates. See`Nds_Support_Lure_Controller_2026-11-26.md`. Both decoy assets have sequence1[15,15] nonloop, followed by a phase observation and110 blink updates.
- Unity runtime behavior and full-game visual acceptance. No score is assigned by this document.
## Independent executable evidence

`verify_nds_food_animation.py` executes actual SDK0x0202D61C and its original helpers for1,200 ticks (53,206 ARM instructions), comparing the four extracted duration patterns. It then executes the actual frame latch and portion branch for4,620 combinations of stage/portion/fullness/frame/latch/active status. This excludes poison/paralysis and the game scheduler. Output: `Document/Validation/Nds_Food_Animation_2026-11-26.json`.

`validate_nds_food_clock.py` compiles the actual production`NdsFoodAnimationClock.cs` and compares it to those original vectors.28,375 checks pass at30/60/120/144 FPS, including exact first-frame boundary, fractional carry, reset, multi-cycle hitch and no-frame1. Output: `Document/Validation/NdsFoodClock_Standalone_Validation.txt`. This is helper parity, not a whole F2/Unity PASS.
## Light map-variant flag is an entry snapshot

A cross-overlay search found the real writer in **overlay12**, not the active hunting overlay0. At`overlay12:0x02111E98..0x02111F20`, map selection resets`[[0x020FF008]+0x14]` to0 and chooses the first mapID column at`0x020C8A78+row*36`. The map-local function`overlay12:0x02110730..1082C` uses the native hour getter, a rotated direction and a dot<0 decision. If that result is1, selection stores flag1 and takes the second mapID column. Active hunting reads this same flag via`overlay0:0x0211F10C..F11C`; the light controller does not recompute it from the current clock hour.

| Map selector row | Flag0 variant | Flag1 variant |
| --- | ---: | ---: |
|0|0|1|
|1|2|3|
|2|4|5|
|3|6|7|
|4|8|9|
|5|12|13|
|6|10|11|
|7|14|15|
|8|16|17|
|9|18|19|
|10|20|21|
|11|22|23|
|12|24|25|
|13|26|27|
|14|28|29|
|15|30|31|
|16|32|32|

The supported explicit variants0..31 therefore map even→0, odd→1 by the actual table, not an assumed naming convention. Variant32 is ambiguous and must not inherit that shortcut. `verify_nds_lure_map_flag.py` executes34 original overlay12 flag/map-ID branches with the local-dark helper result supplied externally; it also verifies the overlay0 getter. Output:`Nds_Lure_Map_Flag_2026-11-26.json`. It does not claim to execute the world-map vector math.

## Unity integration fixture ready

`HuntingFoodAnimationValidation.cs` invokes the production private ApplyItem setup and public gear.Tick for normal25/81/137, exception31/93/155, marked31/99/167, single-frame300tick no-bite, interrupted meal restart, final portion fatigue, full food removal and fullness overshoot. The bound-state fixture injects an isolated owner reference without changing the real capture collection. This file has been handed to the root for full compilation and actual Unity execution; no Unity PASS is claimed in this document.
## Food interruption and position recheck, independent ARM execution

The entire state5 transition `0x02113B94..3ED4` executes bite handling before tool-event handling. At `0x02113D70..3D8C`, event35 sets the persistent rope mark, stores next state8 at actor+0x54, and returns reaction state6. State5 exit `0x02113F2C` clears actor+0xA4 (food pointer). A new rope mark therefore interrupts this meal; restarting the same meal clock as marked is not equivalent. A later, separately acquired meal while already marked legitimately chooses animation24 through the existing action14 mapping.

There is no distance/position recheck in this state5 transition or its no-op update `0x02113F3C`. Changing position alone is not a demonstrated native reason to stop eating. The approach arrival distance is a separate state2 rule. Tool events may interrupt eating through a state change, including event35,16,46,53,58,55.

Same-update order is material: a fresh frame1 consumes a portion first. A partial bite that leaves the animal below maximum fullness can then process event35 and transition to reaction6. If that bite finishes the food, finds inactive food, or reaches maximum fullness, state1 is returned before event35 handling. The oracle does not establish how long such an event remains pending in the outer scheduler.

`verify_nds_food_interruption.py` executes the original full state5 handler, SDK frame-index helper, event test, mark setter/child event queue, and state5 exit for **1,008 cases / 98,098 original ARM instructions**. Dimensions include frame/latch, event0/35, partial/final portions, fullness, active food, and seven actor offsets including beyond the approach radius. Output: `Document/Validation/Nds_Food_Interruption_2026-11-26.json`. This is independent handler evidence, not Unity input-flow validation.

## Light fast approach exception

State2 reaching its destination with a retained light flag enters state19 (`0x0211344C..1345C`). Fast movement state3 instead returns state1 at arrival (`0x021137DC`); it does not enter state19 through that arrival branch. The movement programmer received this distinction. Native idle selection gates still apply before either following target is selected.
## Emitted pulse when the source expires or collides

Receiver Light helper `0x0211252C..12604` does not check source active state or remaining lifetime. It reads the controller subtype, performs resistance/RNG/range checks, and records destination/source coordinates. Decoy receiver `0x021123B0..12458` checks its existing actor decoy flag but does not check the source controller phase; it likewise reads subtype then performs probability/range.

Consequently a pulse already emitted at the last lifetime tick, or before a decoy collides during that update, is not demonstrated to be discarded merely because the source is now inactive. Subsequent behavior clears ownership at its own native boundary: Decoy movement helper sees phase!=2 and clears its flag/target; Light idle selection sees TTL0 and clears its flag. Replacing those boundaries with an immediate source-active test would be a new rule. Full scene scheduler/event dispatch ordering still requires its separate validation.