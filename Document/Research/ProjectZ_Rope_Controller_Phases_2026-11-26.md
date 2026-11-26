# ProjectZ rope controller phase mapping (iteration9)

Programmer implementation note. This does not assert complete NDS gameplay parity.

## Original order and numeric evidence

The original hunting actor manager executes at `0x02120C70`. **The drawing and grip controllers are different objects.** The drawing object at global `0x0212E1A4 + 0x74` is constructed by `0x02117364`, uses vtable `0x0212D260` and Update `0x021174B4`, and is dispatched as loadout family1 at `0x02120D08`, after the actor manager. Its enclosure35 is received in actor frame N+1. The selected-input manager selector4 instead resolves global+E0, constructor2118298, vtable212D350 and Update2118418: this is the grip FSM and runs before actors. Its17/18/19/20/37 and retouch35 are therefore received in the same native frame after the grip phase.

Erratum: the first iteration9 draft conflated loadout family1/drawing with the separate selector4/grip object and assigned every rope operation to the post-actor phase. That interpretation was withdrawn before final validation. Numeric input-manager selectors are not loadout-family IDs. This note and implementation now distinguish both objects; other tools require their own constructor/vtable identity evidence.

`NdsRopeReleaseRecovery_2026-11-26.json` independently executes the original release, break, waiting entry, state2 transition, actor acceptance and Q12 inertia instructions. Its waiting1 entry cases establish remaining/capacity/maximum reset, not wear preservation: the release transition preserves bytes only until the new waiting-state entry runs. Retouch initializes the damage fraction separately.

| Input/controller phase | Following actor phase |
|---|---|
| Closed stroke classification broadcasts16 and queues35 | Eligible actor receives35, marks, enters6; otherwise its actual state gate applies |
| Pre-actor marked retouch: waiting1→2 emits16/35 and initializes rate/fraction | Same-frame marked8 ignores35; eligible9 may enter6;10 ignores35 |
| Next controller transition2→3 restores capacity, no damage arithmetic | Existing actor state continues |
| Pre-actor controller3/4/5 computes HP/wear; queues17/19/37 | Same-frame actor state gate processes movement/resistance/reaction separately |
| Pre-actor pointer release intent in3/4/5 emits18 before arithmetic, enters1/full durability | Same-frame actor8 enters10 saved8 or11; other receiver states apply their actual gates |
| Arithmetic selects broken6, may emit17, does not clear mark | No premature20 exists |
| Following broken6 transition emits20 and enters1/full durability | Actor8 clears its mark and enters10 with existing saved state;10 ignores20 |

State10 receipt performs its first recovery update and parent decrement. Fifteen updates leave timer0 in10; the sixteenth transition returns saved8 or11. State10 may retain decaying inertia but does not accept new17/19/20/35/37 commands. Direct controller HP/wear arithmetic remains separate.

## ProjectZ API mapping

- `HuntingCaptureInput.BeginPointer/MovePointer/EndPointer` retain input intent. They do not immediately execute rope controller actor commands.
- `HuntingRopeCapture.TickNativeControllersForSession` dispatches the first valid family from the five saved loadout slots in original slot order. Rope is family1. Verified field-family updates are delegated to FieldGear.
- `TickRope(seconds)` is a grip-only deterministic API. It can emit events but never substitutes for actor receipt or post-actor drawing. `TickNativeDrawingForSession` separately consumes a frozen closed-stroke intent.
- The production Area runs `TickNativeInputControllersForSession` for the proven pre-actor grip, then actor phases, then the ordered post-actor controller coordinator. Grip events are received in that frame; drawing events wait until the next actor phase.
- `HuntingRopeValidation.StepNativeInput` runs the complete Area phase. `SettleQueuedEnclosure` and `SettleQueuedGrip` explicitly settle their input/controller/actor transitions for steady-state tests. Intermediate-state tests use raw methods and individual Area updates.

`HuntingRopeReleaseRecoveryValidation` exercises raw input, phase boundaries, waiting durability reset, ignored10 events, saved8/11 and 30/60/120/144FPS. Its ordinary locomotion is explicitly zeroed to isolate input timing, but that does not zero state10 inertia: the original stored recovery coordinates remain zero, so a nonzero world position still produces recoil. Iteration11 corrects the prior immobility assertion. During ignored event17 the fixture now calculates the next absolute Q12 proposal and signed velocity halving directly from the incoming recoil values, applies the existing 3D map acceptance predicates, then compares the actual recoil position, velocity, world position and travelled distance. It does not call the production recoil Step to produce the expected values or overwrite the original stored coordinates. This separates continuing recovery movement from forbidden additional rope movement; the independent original ARM recoil and blocked-recoil audits remain separate and unchanged. Its constant4096 damage rate is the original arithmetic oracle fixture input, not a replacement production species rate.

## Related verified input identities

`Nds_Tool_Actor_Schedule_2026-11-26.json` and its research note supersede numeric-selector guesses. Gun selector3 resolves global+5C/Update2125824 and actual event46, dispatched in post-loadout family2. Field requests are stored as family intents and completed by their verified controller phase; placement results and inventory changes are reported only from that completion. Hand selector1 resolves+54/Update2116F68 (22/33) and has its separate post-loadout-end dispatch at2120E40, owned by CaptureInput.

These identities do not permit substituting one universal controller order. The Area exposes pre-grip, actor/food/animation, ordered post-loadout controllers and the separate Hand phase. Waiting-entry, damage, reaction and common-clock boundaries retain their own frame axes.
