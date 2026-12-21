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
    // Actual pointer -> controller18/20 -> actor10 integration. Original individual
    // controller/actor branches are independently executed by the ARM oracle. The
    // complete original controller/actor manager schedule is a separately bounded claim.
    public static class HuntingRopeReleaseRecoveryValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        [MenuItem("Tools/Project Z/Hunting/Validate Rope Release Recovery (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var capture = input.GetComponent<HuntingRopeCapture>();
            using var loadout = new HuntingLoadoutValidationScope(capture, true);
            var area = input.area; var originals = area.Animals.ToArray();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var camera = input.targetCamera; var navigation = camera.GetComponent<HuntingCameraController>();
            var oldPosition = camera.transform.position; float oldZoom = camera.orthographicSize, oldScale = Time.timeScale;
            bool oldPaused = EditorApplication.isPaused, oldRunning = clock.timeRunning, oldNavigation = navigation.enabled;
            var oldTool = capture.tool; var oldGrade = capture.ropeGrade; var oldGear = capture.FieldGear;
            var gearProperty = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.FieldGear));
            var areaTick = typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private);
            var areaCarry = typeof(HuntingWildlifeArea).GetField("simulationTickCarry", Private); var oldCarry = areaCarry.GetValue(area);
            var stateProperty = typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState", Private);
            var returnProperty = typeof(HuntingWildlifeAgent).GetProperty("NativeRecoveryReturnState", Private);
            var pendingProperty = typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private);
            var recoilProperty = typeof(HuntingWildlifeAgent).GetProperty("NativeRopeRecoil", Private);
            var worldUnitField = typeof(HuntingWildlifeAgent).GetField("nativeWorldUnit", Private);
            var timerField = typeof(HuntingWildlifeAgent).GetField("nativeReadyTicks", Private);
            var brokenProperty = typeof(HuntingRopeCapture).GetProperty("HasPendingNativeRopeBreak", Private);
            var fixture = new GameObject("RopeReleaseRecoveryGear") { hideFlags = HideFlags.HideAndDontSave };
            var gear = fixture.AddComponent<HuntingFieldGear>();
            HuntingWildlifeAgent actor = null; HuntingCaptureTarget target = null;
            var checks = new List<string>(); var recoilTraces = new List<object>(); string context = "setup";
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation"));
            string report = Path.Combine(folder, "HuntingRopeReleaseRecovery_Unity_Validation.json");
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(context + ": " + message
                    + (actor == null ? "" : " [state=" + stateProperty.GetValue(actor) + ", timer=" + timerField.GetValue(actor)
                    + ", saved=" + returnProperty.GetValue(actor) + ", HP=" + target.Hp + ", mark=" + target.IsBound + "]"));
                checks.Add(context + ": " + message);
            }
            int State() => (int)stateProperty.GetValue(actor);
            int Timer() => (int)timerField.GetValue(actor);
            int Saved() => (int)returnProperty.GetValue(actor);
            int Pending() => (int)pendingProperty.GetValue(actor);
            bool BrokenPending() => (bool)brokenProperty.GetValue(capture);
            void Tick(int count = 1) { for (int i = 0; i < count; i++) areaTick.Invoke(area, new object[] { 1f / 60 }); }
            Vector2 Center() { Check(input.TryScreenBounds(actor, out var body, out _), "Fixture body is visible"); return body.center; }
            Vector2 PullPoint(float distance) => HuntingRopeValidation.PullPoint(input, capture, actor, Vector2.right, distance);
            void Fresh()
            {
                input.CancelPointer(); capture.ReleaseRope();
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                areaCarry.SetValue(area, 0d);
                var start = area.GetSpawnPoints(WildlifeHabitat.Land)
                    .OrderByDescending(point => area.Refuges.Min(refuge => (point - refuge.point).sqrMagnitude)).First();
                actor = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                // Zero ordinary locomotion isolates controller timing, not recovery inertia.
                // The original stored recovery coordinates remain zero: state10 therefore
                // retains its actual nonzero Q12 recoil at this nonzero world position.
                actor.moveSpeed = 0;
                target = actor.GetComponent<HuntingCaptureTarget>();
                target.Configure(new WildlifeTable.Animal { MaxHp = 1000, Strength = 1, CaptureResistance = 1,
                    FleeMultiplier = 2, CaptureStage = NdsCaptureStage.InTraining, CaptureRank = 1 });
                camera.orthographicSize = 9;
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                capture.SelectTool(HuntingCaptureTool.Rope); capture.ropeGrade = NdsRopeGrade.DigiAlpha;
                Canvas.ForceUpdateCanvases();
                HuntingRopeValidation.Draw(input, HuntingRopeValidation.Loop(input, actor));
                Check(target.IsBound && State() == 8, "Actual enclosure reaches marked actor8");
                input.BeginPointer(Center());
                Check(!capture.IsPulling && Pending() != 35, "Raw retouch stores input intent without executing the controller early");
                Tick();
                Check(capture.IsPulling && Pending() == -1 && State() == 8, "Pre-actor waiting1->2 emits35 and the same-frame marked8 receipt ignores it");
                Tick(); // pre-actor controller2->3; still no arithmetic.
                Check(State() == 8 && !actor.IsNativeTouchReacting, "Marked actor8 ignores redundant35 without restarting its reaction");
                capture.RopeState.damageRate = 4096; // Original arithmetic oracle's controlled 1HP Q12 fixture.
                HuntingRopeValidation.SetNativeRopeSeed(actor);
            }
            void CheckRecovery(int saved)
            {
                Check(State() == 10 && Timer() == 14 && Saved() == saved, "Event receipt enters10 and performs its first parent decrement");
                Tick(14);
                Check(State() == 10 && Timer() == 0, "Fifteen native updates retain10 with timer0");
                Tick();
                Check(State() == saved && !actor.IsNativeReadyTransitionActive, "The sixteenth transition returns the original saved state");
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false; navigation.enabled = false;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, input.curvedWorld, clock); gearProperty.SetValue(capture, gear);
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
                    "The isolated hunt explicitly equips its rope controller in the original loadout schedule");
                var oracle = JObject.Parse(File.ReadAllText(Path.Combine(folder, "NdsRopeReleaseRecovery_2026-11-26.json")));
                Check((bool)oracle["passed"] && oracle["actorReleaseCases"].Count() == 12
                    && oracle["damageDuringActorStates"].Count() == 9 && oracle["waitingEntryCases"].Count() == 3
                    && oracle["armingState2Cases"].Count() == 3, "Independent original actor/release/arithmetic/full-entry audit is complete");
                Check(oracle["waitingEntryCases"].All(row => (int)row["afterRemaining"] == 360
                    && (int)row["afterCapacity"] == 360 && (int)row["afterMaximum"] == 360)
                    && oracle["armingState2Cases"].All(row => (int)row["mathCalls"] == 0),
                    "Original waiting1 entries reset durability and every controller2 transition performs no arithmetic");
                context = "release18 and waiting1 entry"; Fresh();
                var rope = capture.RopeState;
                rope.remaining = rope.capacity = 200; rope.phase = NdsRopePhase.Taut; rope.damageCarry = 17;
                input.MovePointer(PullPoint(50)); float hp = target.Hp; Tick();
                Check(target.Hp == hp - 1 && rope.remaining == 199 && rope.damageCarry == 17, "The controlled taut update applies1HP and one durability");
                hp = target.Hp;
                input.EndPointer(PullPoint(170));
                Check(!capture.OwnsPointer && target.IsBound && Pending() != 18 && State() == 8 && target.Hp == hp && rope.remaining == 199,
                    "Raw pointer release stores intent without extra arithmetic or premature waiting-entry reset");
                Tick();
                Check(!capture.IsPulling && target.IsBound && Pending() == -1 && State() == 10 && target.Hp == hp,
                    "Pre-actor release emits18 without extra arithmetic, then the actor enters recovery in the same frame");
                Check(rope.remaining == 360 && rope.capacity == 360 && rope.maximum == 360 && rope.damageCarry == 17,
                    "Waiting1 entry resets all three durability values; it leaves fractional damage until retouch");
                CheckRecovery(8);
                Check(target.IsBound && target.Hp == hp, "Release preserves the mark and HP while recovering to8");

                context = "retouch and break during actor10"; Fresh();
                input.EndPointer(capture.PointerPosition); Tick();
                Check(Pending() == -1 && State() == 10 && Timer() == 14 && Saved() == 8,
                    "Pre-grip release18 is consumed by the following actor phase in the same native frame");
                input.BeginPointer(Center()); Tick();
                rope = capture.RopeState; rope.damageRate = 4096;
                Check(capture.IsPulling && Pending() == -1 && rope.damageCarry == 0, "Pre-actor retouch resets its fraction and actor10 ignores the emitted35");
                Tick(); // actor ignores35; controller2->3 warmup ends.
                var before = actor.SurfacePosition; float distanceBefore = actor.DistanceTravelled; hp = target.Hp;
                var recoil = (NdsRopeRecoil)recoilProperty.GetValue(actor);
                int oldX = recoil.XQ12, oldY = recoil.YQ12, oldVx = recoil.VelocityX, oldVy = recoil.VelocityY;
                Check(oldVx != 0 || oldVy != 0, "The ignored17 test preserves the original stored-zero nonzero recovery inertia");
                // Independent one-update expectation from original 0x02114D74: use the
                // incoming velocity for the proposal, then signed divide by two even if
                // the map rejects it. Do not call the production recoil Step as an oracle.
                int proposedX = unchecked(oldX + oldVx), proposedY = unchecked(oldY + oldVy);
                float worldUnit = (float)worldUnitField.GetValue(actor);
                Vector3 proposal = new Vector3(proposedX / 4096f * worldUnit, before.y, proposedY / 4096f * worldUnit);
                bool rejected = !area.TrySampleSurface(proposal, out var proposedSurface, out _)
                    || Mathf.Abs(proposedSurface.y - before.y) > area.maxStepHeight
                    || !area.IsSegmentSafe(before, proposedSurface)
                    || !area.IsTravelSegmentClear(before, proposedSurface, actor, out _);
                int expectedX = rejected ? oldX : proposedX, expectedY = rejected ? oldY : proposedY;
                Vector3 expectedPosition = new Vector3(expectedX / 4096f * worldUnit, before.y, expectedY / 4096f * worldUnit);
                Vector2 expectedDisplacement = new Vector2(expectedPosition.x - before.x, expectedPosition.z - before.z);
                input.MovePointer(PullPoint(100)); Tick();
                Check(State() == 10 && Timer() == 11 && target.Hp == hp - 2 && rope.remaining == 359,
                    "Actor10 ignores35/17 while direct strong HP and durability arithmetic continues");
                recoilTraces.Add(new { context, oldX, oldY, oldVx, oldVy, proposedX, proposedY, rejected,
                    expectedX, expectedY, actualX = recoil.XQ12, actualY = recoil.YQ12,
                    expectedVx = oldVx / 2, expectedVy = oldVy / 2, actualVx = recoil.VelocityX, actualVy = recoil.VelocityY,
                    expectedDistance = expectedDisplacement.magnitude, actualDistance = actor.DistanceTravelled - distanceBefore });
                Check(recoil.XQ12 == expectedX && recoil.YQ12 == expectedY
                    && recoil.VelocityX == oldVx / 2 && recoil.VelocityY == oldVy / 2,
                    "Actor10 continues its original Q12 recoil proposal and signed decay while ignoring new17");
                Vector2 positionError = new Vector2(actor.SurfacePosition.x - expectedPosition.x, actor.SurfacePosition.z - expectedPosition.z);
                Check(positionError.sqrMagnitude < .00000001f
                    && Mathf.Abs(actor.DistanceTravelled - distanceBefore - expectedDisplacement.magnitude) < .00001f,
                    "The actual actor moves and records distance only for its existing recoil, with no extra forced rope movement");
                hp = target.Hp; input.MovePointer(PullPoint(170));
                Check(target.Hp == hp && target.IsBound, "Moving the pointer does not run native arithmetic early");
                Tick();
                Check(BrokenPending() && rope.remaining == 0 && target.IsBound && target.Hp == hp - 3,
                    "The next strong update retains the original single-Q12 subtraction carry, deals3HP, and selects broken6 without clearing the mark");
                Tick();
                Check(!BrokenPending() && target.IsBound && State() == 10 && Timer() == 9 && rope.remaining == 360 && Pending() == -1,
                    "The following pre-grip emits20 and resets waiting durability, then actor10 ignores20 without resetting its timer");
                input.BeginPointer(Center()); Tick();
                Check(capture.IsPulling && capture.RopeState.remaining == 360,
                    "A mark retained by ignored20 can be retouched with the waiting controller's reset durability");
                input.CancelPointer();

                context = "break20 from marked actor8"; Fresh();
                rope = capture.RopeState; hp = target.Hp;
                input.MovePointer(PullPoint(170)); Tick();
                Check(BrokenPending() && target.IsBound && rope.remaining == 0 && target.Hp == hp - 2,
                    "Broken6 entry retains mark until its subsequent controller transition");
                Tick();
                Check(!target.IsBound && !BrokenPending() && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched,
                    "Actual event20 receipt in actor8 clears only its own mark and records the snap cause");
                CheckRecovery(8);
                Check(!target.IsBound && !target.IsReadyForCollection, "Break recovery preserves saved8 without inventing collection readiness");

                context = "state2 early release"; Fresh();
                input.CancelPointer();
                hp = target.Hp; input.BeginPointer(Center()); input.EndPointer(Center());
                Tick();
                Check(capture.IsPulling && State() == 8 && target.Hp == hp,
                    "A same-frame tap first reaches native grip2 without damage arithmetic");
                Tick();
                Check(!capture.IsPulling && State() == 8 && Pending() == -1 && target.Hp == hp && target.IsBound,
                    "Original state2 release returns waiting1 without emitting18 or starting actor10");

                context = "HP0 release returns saved11"; Fresh();
                target.Pull(capture, target.maxHp);
                Check(target.Hp == 0 && !target.IsReadyForCollection, "HP0 remains separate from the READY flag before release");
                input.EndPointer(capture.PointerPosition); Tick();
                CheckRecovery(11);
                Check(target.IsBound && target.IsReadyForCollection, "Pre-grip HP0 release18 is received in8 and saves11; the mark persists and READY waits for actual10->11");

                foreach (int fps in new[] {30,60,120,144})
                {
                    context = "break sequencing at " + fps + " FPS"; Fresh();
                    areaCarry.SetValue(area, 0d); rope = capture.RopeState; hp = target.Hp;
                    input.MovePointer(PullPoint(170));
                    int frames = (int)Math.Ceiling(2d * fps / 60d - 1e-9);
                    for (int frame = 0; frame < frames; frame++)
                    {
                        areaTick.Invoke(area, new object[] {1f / fps});
                        int observedTicks = (int)Math.Floor((frame + 1d) * 60 / fps + 1e-6);
                        if (observedTicks == 1) Check(target.IsBound && BrokenPending(),
                            "A rendered boundary after one native frame retains broken6 before its following transition20");
                    }
                    int nativeTicks = (int)Math.Floor(frames * 60d / fps + 1e-6);
                    Check(target.Hp == hp - 2 && !target.IsBound && State() == 10 && Timer() == 16 - nativeTicks && Saved() == 8,
                        "Broken6 arithmetic and following pre-grip20/actor receipt remain distinct across render rates");
                }
                Directory.CreateDirectory(folder);
                File.WriteAllText(report, Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = true, checks, recoilTraces,
                    oracle = "NdsRopeReleaseRecovery_2026-11-26.json",
                    scope = "Actual input, ProjectZ Area single60Hz pre-grip, actor and post-drawing/loadout runner, release18/break20, full waiting durability entry, actor10 ignored commands and return state. Individual original branches are executed independently; Original drawing+74.Update21174B4 is post-actor; selector4 grip+E0.Update2118418 is pre-actor; other input/controller identities and unrestricted3D inertia require their separate audits." }, Newtonsoft.Json.Formatting.Indented));
                Debug.Log("[Hunting][RopeReleaseRecovery] PASS " + checks.Count);
            }
            catch (Exception error)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(report, Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = false, context, checks, recoilTraces, error = error.ToString() }, Newtonsoft.Json.Formatting.Indented));
                throw;
            }
            finally
            {
                Time.timeScale = 1; input.CancelPointer(); capture.ReleaseRope();
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                gear.ClearPlacedItems(); gearProperty.SetValue(capture, oldGear); UnityEngine.Object.DestroyImmediate(fixture);
                if (oldGear != null) area.RegisterFieldGear(oldGear);
                foreach (var original in originals) if (original != null) area.Register(original);
                areaCarry.SetValue(area, oldCarry); loadout.Dispose(); capture.ropeGrade = oldGrade; capture.SelectTool(oldTool);
                camera.transform.position = oldPosition; camera.orthographicSize = oldZoom; navigation.enabled = oldNavigation;
                clock.timeRunning = oldRunning; Time.timeScale = oldScale; EditorApplication.isPaused = oldPaused;
            }
        }
    }
}
