using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Original ARM frame oracle + actual FieldGear placement and complete Area runner.
    // An explicitly isolated forced-sleep actor stays at the test coordinate while
    // the real common/recovery/event/status pipeline runs every native tick. A separate
    // temporary wire hold must still be cleared by the real bomb event cancellation.
    // This fixture verifies event timelines, not unrestricted post-impact movement.
    public static class HuntingBombTimelineValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly int[] FrameRates = { 30, 60, 120, 144 };
        static readonly HuntingFieldItemKind[] Kinds = { HuntingFieldItemKind.BlastTrap,
            HuntingFieldItemKind.SleepTrap, HuntingFieldItemKind.StunTrap, HuntingFieldItemKind.FlashBomb };

        [MenuItem("Tools/Project Z/Hunting/Validate Bomb Native Timeline (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var capture = input != null ? input.GetComponent<HuntingRopeCapture>() : null;
            if (capture == null || spawner == null) throw new InvalidOperationException("Hunting scene is unavailable.");
            using var loadout = new HuntingLoadoutValidationScope(capture, true);
            var area = input.area;
            var originals = area.Animals.ToArray();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            bool oldPaused = EditorApplication.isPaused, oldRunning = clock.timeRunning;
            float oldScale = Time.timeScale;
            var oldGear = capture.FieldGear;
            var oldTool = capture.tool;
            var oldRopeGrade = capture.ropeGrade;
            var camera = input.targetCamera;
            var oldCameraPosition = camera.transform.position;
            float oldCameraSize = camera.orthographicSize;
            var navigation = camera.GetComponent<HuntingCameraController>();
            bool oldNavigation = navigation != null && navigation.enabled;
            var records = (List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected", Private).GetValue(capture);
            var previousRecords = records.ToArray();
            var gearProperty = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.FieldGear));
            var areaTick = typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private);
            var handPhase = typeof(HuntingCaptureInput).GetMethod("TickNativeHandForSession", Private);
            var handPresses = typeof(HuntingCaptureInput).GetField("nativeHandPresses", Private);
            var areaCarry = typeof(HuntingWildlifeArea).GetField("simulationTickCarry", Private);
            var setRandom = typeof(HuntingWildlifeAgent).GetMethod("SetNativeRandom", Private);
            var pendingEvent = typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private);
            var controllerField = typeof(HuntingFieldGear).GetField("bombController", Private);
            var reactionProperty = typeof(HuntingWildlifeAgent).GetProperty("NativeBombReaction", Private);
            var interactionState = typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState", Private);
            object oldCarry = areaCarry.GetValue(area);
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation"));
            string report = Path.Combine(folder, "HuntingBombTimeline_Unity_Validation.json");
            var oracle = JObject.Parse(File.ReadAllText(Path.Combine(folder, "Nds_Bomb_Controller_2026-11-26.json")));
            var reactionOracle = JObject.Parse(File.ReadAllText(Path.Combine(folder, "NdsBombReaction_2026-11-26.json")));
            var readyOracle = JObject.Parse(File.ReadAllText(Path.Combine(folder, "NdsBombReadyBoundary_2026-11-26.json")));
            var centerReaction = reactionOracle["scenarios"].First(row => (int)row["x"] == 0 && (int)row["y"] == 0
                && (int)row["resistanceClass"] == 1 && !(bool)row["mapBlocked"]);
            var summaries = new List<object>();
            int checks = 0;
            string context = "setup";
            GameObject fixture = null;
            HuntingWildlifeAgent actor = null;
            HuntingFieldGear gear = null;
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(context + ": " + message);
                checks++;
            }
            try
            {
                Check((bool)oracle["passed"] && (int)oracle["frameCases"] >= 26100,
                    "The independent original ARM controller oracle passed.");
                Check((bool)readyOracle["passed"], "The independent original HP0/Hand/bomb ready-boundary audit passed.");
                Check((bool)reactionOracle["passed"] && (int)centerReaction["releaseTick"] == 186,
                    "Original actor state15 remains active for186 updates after the center-hit entry.");
                Check(areaTick != null && setRandom != null && pendingEvent != null && controllerField != null && reactionProperty != null,
                    "Actual area tick runner and controller are available.");
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false;
                input.CancelPointer(); capture.ReleaseRope();
                foreach (var original in originals) area.Unregister(original);
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope,(int)NdsRopeGrade.DigiAlpha)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Bait,(int)HuntingFieldItemKind.BlastTrap),
                    "Explicit rope and bomb loadout slots drive the real post-actor controller coordinator.");
                var points = area.GetSpawnPoints(WildlifeHabitat.Land).Where(p => area.IsPointSafe(p, WildlifeHabitat.Land)).ToArray();
                float radius = capture.WorldDistance(96);
                Vector3 start = default, second = default;
                bool pairFound = false;
                foreach (var point in points)
                {
                    foreach (var next in points)
                    {
                        float distance = HuntingWildlifeArea.HorizontalDistanceSquared(point, next);
                        if (distance <= .81f || distance >= radius * radius * .8f) continue;
                        start = point; second = next; pairFound = true; break;
                    }
                    if (pairFound) break;
                }
                Check(pairFound, "Two safe non-overlapping placements share the original bomb radius.");
                var placements = new List<Vector3> { start, second };
                foreach (var point in points)
                {
                    if (placements.Count >= 10) break;
                    if (placements.All(p => HuntingWildlifeArea.HorizontalDistanceSquared(p, point) > .81f)) placements.Add(point);
                }
                Check(placements.Count == 10, "Ten safe independent bomb placements are available.");
                int blindSeed = Enumerable.Range(1, 1000).First(seed => new NdsHuntingRandom(seed).NextScaled(32767) % 100 < 70);
                var scenarios = (JArray)oracle["scenarios"];
                foreach (int scenarioIndex in new[] { 0, 1, 2, 3, 4, 8, 9 })
                foreach (int fps in FrameRates)
                {
                    context = "scenario=" + scenarioIndex + " fps=" + fps;
                    bool lowHpBoundary = scenarioIndex == 9;
                    int oracleScenario = lowHpBoundary ? 4 : scenarioIndex;
                    var scenario = scenarios[oracleScenario];
                    var schedule = (JArray)scenario["schedule"];
                    var events = (JArray)scenario["events"];
                    var frames = (JArray)scenario["frames"];
                    int subtype = scenarioIndex < 4 ? scenarioIndex : 0;
                    int endTick = lowHpBoundary ? 365 : scenarioIndex == 8 ? 31 : scenarioIndex == 3 ? 265 : scenarioIndex == 4 ? 455 : 442;
                    Check(schedule.All(entry => (int)entry[0] == 0), "The original scenario places all bombs before native tick one.");
                    int[] expectedEventTicks = lowHpBoundary ? new[] { 128, 133 } : scenarioIndex == 8 ? new[] { 28, 29 }
                        : scenarioIndex == 3 ? new[] { 258 } : scenarioIndex == 4 ? new[] { 128, 133, 401, 411 } : new[] { 254, 264 };
                    Check(events.Where(e => (int)e[0] <= endTick).Select(e => (int)e[0]).SequenceEqual(expectedEventTicks),
                        "Original damage/status event boundaries are unchanged.");
                    areaCarry.SetValue(area, 0d);
                    fixture = new GameObject("BombTimelineFixture") { hideFlags = HideFlags.HideAndDontSave };
                    gear = fixture.AddComponent<HuntingFieldGear>();
                    gear.Initialize(area, input.curvedWorld, clock); gearProperty.SetValue(capture, gear);
                    actor = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                    var target = actor.GetComponent<HuntingCaptureTarget>();
                    target.Configure(new WildlifeTable.Animal {
                        Id = "BombTimelineFixture", Name = "Bomb timeline fixture", MaxHp = 1000,
                        Strength = 1, CaptureResistance = 1, FleeMultiplier = 2,
                        CaptureStage = NdsCaptureStage.InTraining, CaptureRank = 1,
                        BombResistanceClass = 1, SleepResistanceClass = 1, StunResistanceClass = 1, BlindResistanceClass = 1
                    });
                    if (lowHpBoundary)
                        Check(target.ApplyFieldDamage(600) == 600 && target.Hp == 400,
                            "The low-HP boundary fixture is damaged but not exhausted before its bomb.");
                    int initialHp = lowHpBoundary ? 400 : 1000;
                    // Bomb events intentionally clear wire holds; a hold cannot serve
                    // as a stable timeline-fixture constraint. Forced sleep is a separate
                    // real effect retained by that cancellation path and is set only once.
                    Check(actor.ApplyFieldSleep(1000) && actor.ApplyFieldHold(1000),
                        "The explicit timeline fixture applies independent forced sleep and a cancellable wire hold.");
                    setRandom.Invoke(actor, new object[] { new NdsHuntingRandom(blindSeed) });
                    int initialFatigue = actor.FatigueTicks;
                    Check(target.Hp == initialHp && !actor.IsFieldStunned && !actor.IsFieldBlinded,
                        "The disposable actor starts with its declared HP and no bomb status.");
                    foreach (var kind in Kinds) gear.SetStock(kind, 10);
                    for (int slot = 0; slot < schedule.Count; slot++)
                    {
                        var kind = Kinds[(int)schedule[slot][1]];
                        var point = placements[slot];
                        Check(gear.TryPlace(kind, point, point, out var placement) && placement == HuntingFieldPlacementResult.Placed,
                            "Actual placement accepts bomb slot " + slot + ".");
                    }
                    var controller = (NdsBombController)controllerField.GetValue(gear);
                    Check(gear.PlacedCount == schedule.Count, "Actual placed objects match all original initial slots.");
                    // A real one-tick prelude shifts the 30FPS render boundary so the
                    // original ten-slot events28/29 occur within one render frame.
                    int prelude = scenarioIndex == 8 ? 1 : 0;
                    if (prelude != 0) areaTick.Invoke(area, new object[] { 1f / 60 });
                    int frameCount = (int)Math.Ceiling((endTick - prelude) * fps / 60d);
                    for (int frame = 1; frame <= frameCount; frame++)
                    {
                        int tick = prelude + (int)Math.Floor(frame * 60d / fps + 1e-7);
                        context = "scenario=" + scenarioIndex + " fps=" + fps + " render=" + frame + " native=" + tick;
                        areaTick.Invoke(area, new object[] { 1f / fps });
                        int expectedPending = events.Where(e => (int)e[0] == tick).Select(e => (int)e[2]).DefaultIfEmpty(-1).Max();
                        Check((int)pendingEvent.GetValue(actor) == expectedPending,
                            "Controller emission remains pending after this actor-first update until the following actor phase.");
                        int damageEvents = events.Count(e => (int)e[0] < tick && (int)e[2] == 53);
                        // The full common phase retains original361-tick 5% recovery.
                        int recovery = tick >= 361 ? 50 : 0;
                        Check(target.Hp == initialHp - damageEvents * 400 + recovery,
                            "Actual HP follows damage plus native recovery; status/release cannot subtract HP twice (HP=" + target.Hp + ").");
                        Check(actor.IsFieldStunned == (subtype == 2 && tick >= 441),
                            "The actor ignores controller event58 during state15; stun begins at reaction completion441.");
                        Check(actor.IsFieldBlinded == (subtype == 3 && tick >= 259), "Flash258 emission is received by actor259 without HP damage.");
                        int fatigue = subtype == 1 && tick >= 441 ? 8 * (actor.FatigueMaximumTicks / 10) : initialFatigue;
                        Check(actor.FatigueTicks == fatigue, "Sleep fatigue changes at actor reaction completion441, not controller event58 at264.");
                        int firstDamageTick = (oracleScenario == 4 ? 128 : scenarioIndex == 8 ? 28 : 254) + 1; // actor receipt, distinct from emission
                        bool firstReactionActive = subtype != 3 && tick >= firstDamageTick && tick < firstDamageTick + 186;
                        bool secondReactionActive = scenarioIndex == 4 && tick >= 402;
                        Check(actor.IsNativeBombReacting == (firstReactionActive || secondReactionActive),
                            "Actor reaction lifetime is independent of the earlier controller-slot release.");
                        if (subtype != 3 && tick >= firstDamageTick && tick <= firstDamageTick + 186
                            && !(scenarioIndex == 4 && tick >= 402))
                        {
                            var expectedReaction = centerReaction["trace"][tick - firstDamageTick];
                            var actualReaction = (NdsBombReaction)reactionProperty.GetValue(actor);
                            Check(actualReaction.Phase == (int)expectedReaction["phase"] && actualReaction.Counter == (int)expectedReaction["counter"]
                                && actualReaction.HeightQ12 == (int)expectedReaction["height"] && actualReaction.VelocityX == (int)expectedReaction["vx"]
                                && actualReaction.VelocityY == (int)expectedReaction["vy"] && actualReaction.VelocityZ == (int)expectedReaction["vz"],
                                "Actual center-hit reaction phase/counter/height/velocity matches the independent original actor ARM trace.");
                        }
                        Check(actor.IsFieldHeld == !events.Any(e => (int)e[0] < tick),
                            "The actual first bomb event clears the independent wire hold, which the fixture never reapplies.");
                        Check(actor.IsFieldSleeping, "The explicit ordinary-locomotion isolation remains separate from the native bomb reaction.");
                        if (scenarioIndex != 4 || tick < 402)
                            Check(HuntingWildlifeArea.HorizontalDistanceSquared(actor.SurfacePosition, start) < .0001f,
                                "A center-origin native reaction preserves its planar coordinate; vertical Q12 motion is still active.");
                        // The second bomb has a different origin: its real state15 motion
                        // is deliberately retained, rather than resetting the actor position.
                        if (lowHpBoundary && tick >= 129)
                        {
                            capture.SelectTool(HuntingCaptureTool.Hand);
                            Check(!target.IsReadyForCollection && !capture.TryCollect(actor) && !target.IsCollected,
                                "HP0 alone cannot collect during reaction, after idle return315, after330, or after common recovery361.");
                        }
                        if (tick > 0)
                        {
                            var expected = frames[tick - 1];
                            Check(controller.Counter == (int)expected["counter"], "The shared controller counter matches original ARM state.");
                            Check(controller.ActiveCount == (int)expected["activeCount"] && gear.PlacedCount == (int)expected["activeCount"],
                                "Actual placed objects retain each slot until its original release tick.");
                            Check(gear.BombBrightnessHundredths == (int)expected["fade"]
                                && controller.TargetBrightnessHundredths == (int)expected["target"], "Flash fade matches original frame state.");
                            for (int slot = 0; slot < NdsBombController.Capacity; slot++)
                                Check(controller.GetState(slot) == (int)expected["states"][slot], "Controller slot " + slot + " matches original state.");
                        }
                        else Check(controller.Counter == 0 && controller.GetState(0) == 2 && gear.PlacedCount == schedule.Count,
                            "A fractional render frame cannot advance the60Hz bomb controller.");
                    }
                    if (scenarioIndex != 8 && !lowHpBoundary) Check(gear.PlacedCount == 0, "All original release events completed at their full lifetime.");
                    foreach (var kind in Kinds)
                        Check(gear.Remaining(kind) == 10 - schedule.Count(s => Kinds[(int)s[1]] == kind), "One inventory item per successful placement, no repeated spend.");
                    summaries.Add(new { scenarioIndex, oracleScenario, lowHpBoundary, fps, renderFrames = frameCount, endTick, prelude, expectedEventTicks, actorReceiptTicks = expectedEventTicks.Select(t => t + 1).ToArray(), finalHp = target.Hp });
                    gear.ClearPlacedItems(); UnityEngine.Object.DestroyImmediate(actor.gameObject); actor = null;
                    UnityEngine.Object.DestroyImmediate(fixture); fixture = null; gear = null;
                }
                // Actual user flow: bomb HP0 does not collect by itself. A later
                // drawn rope enters6 ->8 ->10(timer15) ->11 before Hand succeeds.
                // Controller emission is one tick after raw intent; the actor receives it one further tick later.
                context = "mixed actual Bomb -> Rope -> Hand";
                areaCarry.SetValue(area, 0d); records.Clear();
                fixture = new GameObject("BombRopeHandFixture") { hideFlags = HideFlags.HideAndDontSave };
                gear = fixture.AddComponent<HuntingFieldGear>();
                gear.Initialize(area, input.curvedWorld, clock); gearProperty.SetValue(capture, gear);
                actor = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                var mixedTarget = actor.GetComponent<HuntingCaptureTarget>();
                mixedTarget.Configure(new WildlifeTable.Animal {
                    Id = "BombRopeHandFixture", Name = "Bomb rope hand fixture", MaxHp = 1000,
                    Strength = 1, CaptureResistance = 1, FleeMultiplier = 2,
                    CaptureStage = NdsCaptureStage.InTraining, CaptureRank = 1, BombResistanceClass = 1
                });
                Check(mixedTarget.ApplyFieldDamage(600) == 600 && actor.ApplyFieldSleep(1000) && actor.ApplyFieldHold(1000),
                    "Mixed fixture prepares HP400 and explicit locomotion isolation without fabricating readiness.");
                setRandom.Invoke(actor, new object[] { new NdsHuntingRandom(blindSeed) });
                gear.SetStock(HuntingFieldItemKind.BlastTrap, 2);
                Check(gear.TryPlace(HuntingFieldItemKind.BlastTrap, start, start, out _)
                    && gear.TryPlace(HuntingFieldItemKind.BlastTrap, second, second, out _), "Mixed path uses actual field bomb placements.");
                for (int tick = 1; tick <= 315; tick++)
                {
                    areaTick.Invoke(area, new object[] { 1f / 60 });
                    if (tick >= 129) Check(mixedTarget.Hp == 0 && !mixedTarget.IsReadyForCollection,
                        "Bomb HP0 does not create collection readiness at native tick " + tick);
                }
                Check(!actor.IsNativeBombReacting && mixedTarget.Hp == 0 && !mixedTarget.IsReadyForCollection,
                    "The original center reaction completes at315 while HP0 remains nonREADY.");
                // Remove this fixture-only isolation before exercising player input.
                // Do not change HP, native state, timers, pending events or READY.
                typeof(HuntingWildlifeAgent).GetField("fieldSleep", Private).SetValue(actor, 0f);
                Check(!actor.IsFieldSleeping && !actor.IsFieldHeld && (int)interactionState.GetValue(actor) == 1,
                    "The mixed input path starts from the real idle actor after removing only the temporary isolation effect");
                if (navigation != null) navigation.enabled = false;
                camera.orthographicSize = 8;
                camera.transform.position = actor.SurfacePosition + Vector3.up * .7f - camera.transform.forward * 30;
                Canvas.ForceUpdateCanvases();
                Vector2 BodyCenter()
                {
                    Check(input.TryScreenBounds(actor, out var rect, out _), "The mixed fixture actor has visible capture bounds.");
                    Check(camera.pixelRect.Contains(rect.center) && !input.IsOverUI(rect.center), "The actual input lies in unobstructed gameplay.");
                    return rect.center;
                }
                // Split this cycle after its already-completed actor/controller
                // stages. Invoke only the real post-Hand phase so ticks315/325/340
                // remain actor-clock boundaries; a full extra Area tick is not implied.
                void DispatchHandPhase()
                {
                    Check(((Queue<Vector2>)handPresses.GetValue(input)).Count==1,
                        "Raw Hand input remains queued until its explicit post-Hand phase.");
                    handPhase.Invoke(input,null);
                    Check(((Queue<Vector2>)handPresses.GetValue(input)).Count==0 && input.LastTarget==actor,
                        "The real Hand phase consumes the press and picks the actual fixture actor.");
                }
                capture.SelectTool(HuntingCaptureTool.Hand);
                var body = BodyCenter(); input.BeginPointer(body); input.EndPointer(body);
                DispatchHandPhase();
                Check(!mixedTarget.IsCollected && records.Count == 0, "An actual Hand click after bomb recovery fails while READY is false.");
                capture.SelectRopeGrade(NdsRopeGrade.DigiAlpha); capture.SelectTool(HuntingCaptureTool.Rope);
                var loop = HuntingRopeValidation.Loop(input, actor);
                input.BeginPointer(loop[0]);
                for (int sample = 1; sample < loop.Count; sample++) HuntingRopeValidation.MoveStroke(input, loop[sample]);
                input.EndPointer(loop[loop.Count - 1]);
                Check(!mixedTarget.IsBound && (int)pendingEvent.GetValue(actor) == -1,
                    "Raw closed stroke stores an input intent without emitting35 before its controller phase.");
                areaTick.Invoke(area, new object[] { 1f / 60 }); //316: actor idle, then rope emits35
                Check(!mixedTarget.IsBound && (int)pendingEvent.GetValue(actor)==35,
                    "Tick316 rope controller emits35 after the actor has already updated.");
                areaTick.Invoke(area, new object[] { 1f / 60 }); //317: actor receives35
                Check(mixedTarget.IsBound && (int)interactionState.GetValue(actor) == 6 && !mixedTarget.IsReadyForCollection,
                    "Tick317 receives the actual enclosure, marks the target and enters state6.");
                for (int afterReceipt = 1; afterReceipt <= 7; afterReceipt++)
                {
                    areaTick.Invoke(area, new object[] { 1f / 60 });
                    Check((int)interactionState.GetValue(actor) == (afterReceipt < 7 ? 6 : 8) && !mixedTarget.IsReadyForCollection,
                        "The shake holds logical6 through323 and transitions to8 at324 without chaining the HP0 transition.");
                }
                areaTick.Invoke(area, new object[] { 1f / 60 }); //325
                Check((int)interactionState.GetValue(actor) == 10 && !mixedTarget.IsReadyForCollection,
                    "Tick325 processes state8 HP0 and enters the native15-tick readiness wait.");
                capture.SelectTool(HuntingCaptureTool.Hand);
                body = BodyCenter(); input.BeginPointer(body); input.EndPointer(body);
                DispatchHandPhase();
                Check(!mixedTarget.IsCollected && records.Count == 0, "An actual Hand click cannot bypass the state10 wait.");
                for (int afterEntry = 1; afterEntry <= 14; afterEntry++)
                {
                    areaTick.Invoke(area, new object[] { 1f / 60 });
                    Check((int)interactionState.GetValue(actor) == 10 && !mixedTarget.IsReadyForCollection,
                        "The original parent counter reaches zero at339 while readiness remains false until the next transition.");
                }
                areaTick.Invoke(area, new object[] { 1f / 60 }); //340
                Check((int)interactionState.GetValue(actor) == 11 && mixedTarget.IsReadyForCollection && mixedTarget.Hp == 0,
                    "Tick340 enters state11 and creates actual collection readiness. Actual state=" + interactionState.GetValue(actor)
                    + ", nativeReadyTicks=" + typeof(HuntingWildlifeAgent).GetField("nativeReadyTicks", Private).GetValue(actor)
                    + ", transition=" + actor.IsNativeReadyTransitionActive + ", readyFlag=" + mixedTarget.NativeReadyFlag
                    + ", collectReady=" + mixedTarget.IsReadyForCollection + ", HP=" + mixedTarget.Hp
                    + ", hidden=" + actor.IsHidden + ", active=" + actor.isActiveAndEnabled
                    + ", sleep=" + actor.IsFieldSleeping + ", stun=" + actor.IsFieldStunned
                    + ", shock=" + actor.IsFieldShocked + ", hold=" + actor.IsFieldHeld
                    + ", actorCarry=" + typeof(HuntingWildlifeAgent).GetField("nativeUpdateCarry", Private).GetValue(actor)
                    + ", eventCarry=" + typeof(HuntingWildlifeAgent).GetField("nativeActorEventCarry", Private).GetValue(actor)
                    + ", areaCarry=" + areaCarry.GetValue(area));
                body = BodyCenter(); input.BeginPointer(body);
                Check(!mixedTarget.IsCollected && records.Count==0,"Raw READY Hand press cannot collect before its post-Hand phase.");
                DispatchHandPhase();
                Check(mixedTarget.IsCollected && records.Count == 1 && !area.Animals.Contains(actor),
                    "The actual Hand press collects after the bomb -> rope -> native readiness sequence.");
                input.EndPointer(body);
                Check(records.Count == 1, "Releasing Hand cannot duplicate the mixed-path collection.");
                summaries.Add(new { scenarioIndex = "BombRopeHand", fps = 60, damageEmissionTick = 128, damageReceiptTick = 129, reactionEnd = 315,
                    rawStrokeTick = 315, markEmission = 316, markReceipt = 317, escapeState = 324, readyWaitEntry = 325, readyTick = 340, collections = records.Count });
                gear.ClearPlacedItems(); UnityEngine.Object.DestroyImmediate(actor.gameObject); actor = null;
                UnityEngine.Object.DestroyImmediate(fixture); fixture = null; gear = null;
                records.Clear(); records.AddRange(previousRecords);
                Directory.CreateDirectory(folder);
                File.WriteAllText(report, Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = true, checks, summaries,
                    oracle = "Nds_Bomb_Controller_2026-11-26.json", originalArmFrameCases = (int)oracle["frameCases"], actorReactionArmFrameCases = (int)reactionOracle["frameCases"],
                    scope = "Actual placement and complete Area actor-then-controller runner at four render rates. An explicitly isolated forced-sleep effect suppresses ordinary locomotion and pauses fatigue, while native state15 reaction motion remains active; the independent wire hold must be cancelled at the original first bomb event and is never reapplied. Native recovery and event/status processing remain active. Controller event58 at264 is distinct from actor completion at441; original state15 Q12 traces verify the center impact. The second-origin impact retains its real displacement. This fixture does not establish unrestricted ordinary post-impact movement. Ten simultaneous bombs exercise consecutive controller emissions28/29 (actor receipts29/30) across render-rate boundaries. An additional two-bomb HP400 fixture verifies no automatic READY from HP0/reaction completion/15 elapsed ticks/common recovery, against the separate original boundary audit. A separate actual Bomb -> Rope -> Hand path removes the fixture-only sleep before input and verifies316/317/324/325/340 emission/mark/reaction/READY boundaries and single collection. The three mixed-path Hand checks explicitly invoke the real post-Hand phase after raw input without advancing another actor tick; full manager Hand ordering is covered by the controller-order fixture."
                }, Newtonsoft.Json.Formatting.Indented));
                Debug.Log("[Hunting][BombTimeline] PASS " + checks + " checks across " + summaries.Count + " actual integration scenarios.");
            }
            catch (Exception error)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(report, Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = false, checks, context, summaries, error = error.ToString() }, Newtonsoft.Json.Formatting.Indented));
                throw;
            }
            finally
            {
                Time.timeScale = 1;
                if (gear != null) gear.ClearPlacedItems();
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                gearProperty.SetValue(capture, oldGear);
                if (fixture != null) UnityEngine.Object.DestroyImmediate(fixture);
                if (oldGear != null) area.RegisterFieldGear(oldGear);
                foreach (var original in originals) if (original != null) area.Register(original);
                areaCarry.SetValue(area, oldCarry);
                input.CancelPointer(); capture.ReleaseRope();
                records.Clear(); records.AddRange(previousRecords);
                capture.SelectRopeGrade(oldRopeGrade); capture.SelectTool(oldTool);
                camera.transform.position = oldCameraPosition; camera.orthographicSize = oldCameraSize;
                if (navigation != null) navigation.enabled = oldNavigation;
                clock.timeRunning = oldRunning; Time.timeScale = oldScale; EditorApplication.isPaused = oldPaused;
            }
        }
    }
}
