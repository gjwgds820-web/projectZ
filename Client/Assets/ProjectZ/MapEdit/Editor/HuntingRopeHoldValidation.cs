using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingRopeHoldValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        sealed class NoBrace : System.Random { public override double NextDouble() => .999999; }

        // Native 0x69 grip input remains active while the stylus is held.
        // Normal/strong tension damages HP even without additional pointer motion;
        // this deliberately replaces the first prototype's drag-delta-only tests.
        [MenuItem("ProjectZ/Wildlife/Validate Stationary Rope Hold (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
            Directory.CreateDirectory("../Document/Validation");
            var checks = new List<string>();
            var traces = new List<string>();
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(message);
                checks.Add(message);
            }
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            if (input == null) throw new InvalidOperationException("Hunting capture input is missing.");
            var capture = input.GetComponent<HuntingRopeCapture>();
            var camera = input.targetCamera;
            using var loadout = new HuntingLoadoutValidationScope(capture);
            var nav = camera.GetComponent<HuntingCameraController>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var table = WildlifeTable.Parse(spawner.tableJson.text);
            var row = table.Animals["animal_rabbit"];
            var originals = input.area.Animals.ToArray();
            var fixtures = new List<HuntingWildlifeAgent>();
            bool paused = EditorApplication.isPaused, navigation = nav.enabled, running = clock.timeRunning;
            var position = camera.transform.position;
            float size = camera.orthographicSize, hour = clock.hour, timeScale = Time.timeScale;
            var tool = capture.tool; var grade = capture.ropeGrade;
            var randomField = typeof(HuntingCaptureTarget).GetField("resistanceRandom", Private);
            Vector2 Center(HuntingWildlifeAgent animal)
            {
                if (!input.TryScreenBounds(animal, out var bounds, out _))
                    throw new InvalidOperationException("Fixture is not visible to the capture camera.");
                return bounds.center;
            }
            void StartHold(HuntingWildlifeAgent animal)
            {
                var loop = HuntingRopeValidation.Loop(input, animal);
                input.BeginPointer(loop[0]);
                foreach (var point in loop.Skip(1)) input.MovePointer(point);
                input.EndPointer(loop[loop.Count - 1]);
                input.BeginPointer(Center(animal));
            }
            HuntingWildlifeAgent MakeFixture(Vector3 at)
            {
                var animal = HuntingRopeValidation.Create(spawner, at, row.Habitat, row.PrefabKey);
                fixtures.Add(animal);
                animal.moveSpeed = 0;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                target.Configure(row);
                // Legacy custom profile values must not scale native rope damage
                // or the three-pixel forced movement step.
                target.captureResistance = 2.75f;
                target.strength = 4;
                return animal;
            }
            void FinishFixture(HuntingWildlifeAgent animal)
            {
                input.CancelPointer(); capture.ReleaseRope();
                UnityEngine.Object.DestroyImmediate(animal.gameObject);
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1;
                nav.enabled = false; clock.timeRunning = false; clock.hour = 12;
                input.CancelPointer(); capture.ReleaseRope();
                capture.SelectTool(HuntingCaptureTool.Rope);
                capture.ropeGrade = NdsRopeGrade.DigiGamma;
                foreach (var animal in originals) input.area.Unregister(animal);
                var candidates = input.area.GetSpawnPoints(WildlifeHabitat.Land);
                var start = candidates.OrderByDescending(p => input.area.Refuges.Min(r => (r.point - p).sqrMagnitude)).First();
                camera.orthographicSize = 9;
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                int rate = NdsRopeRules.DamageRate(capture.ropeGrade, row.CaptureStage,
                    row.CaptureRank, Mathf.RoundToInt(row.MaxHp));
                Check(rate > 0 && rate < 4096, "The reference fixture has a nonzero sub-HP native per-tick damage rate");

                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    var actor = MakeFixture(start);
                    var target = actor.GetComponent<HuntingCaptureTarget>();
                    StartHold(actor);
                    Check(capture.IsPulling && target.IsBound, fps + " FPS: enclosure and retouch start a grip");
                    randomField.SetValue(target, new NoBrace());
                    var rope = capture.RopeState;
                    Check(rope.damageRate == rate && target.captureResistance == 2.75f && target.strength == 4,
                        fps + " FPS: runtime native damage rate ignores custom resistance and strength");
                    Check(target.PullSpeedMultiplier == 1,
                        fps + " FPS: custom strength does not reduce native forced movement");
                    var heldPoint = HuntingRopeValidation.PullPoint(input, capture, actor, Vector2.right, 50);
                    input.MovePointer(heldPoint);
                    var reference = new NdsRopeState(capture.ropeGrade, rate);
                    int nativeDamage = 0;
                    for (int tick = 0; tick < NdsRopeRules.TicksPerSecond; tick++)
                        nativeDamage += reference.Step(50 * 4096, 0, row.RopeResistanceType, false);
                    var before = actor.SurfacePosition;
                    for (int frame = 0; frame < fps; frame++)
                    {
                        input.MovePointer(heldPoint); // identical hardware samples, not a drag
                        capture.TickRope(1f / fps);
                    }
                    Check(capture.PointerPosition == heldPoint && capture.IsPulling
                        && rope.phase == NdsRopePhase.Taut, fps + " FPS: fixed pointer stays in the normal tension band");
                    Check(Mathf.Abs(target.Hp - (row.MaxHp - nativeDamage)) < .0001f,
                        fps + " FPS: stationary grip HP loss equals sixty native ARM-rule ticks");
                    Check(rope.remaining == reference.remaining && rope.capacity == reference.capacity,
                        fps + " FPS: stationary grip wear and capacity match sixty native ticks");
                    Check((actor.SurfacePosition - before).sqrMagnitude < .000001f && !target.IsBeingDragged,
                        fps + " FPS: ordinary tension does not force movement of a stationary fixture");
                    Check(capture.IsApplyingPull && target.Hp < row.MaxHp,
                        fps + " FPS: tension deals damage without further pointer motion");
                    traces.Add(fps + " FPS | HP=" + target.Hp + " | rope=" + rope.remaining
                        + " | reference HP=" + (row.MaxHp - nativeDamage) + " | reference rope=" + reference.remaining);
                    FinishFixture(actor);
                }

                var moving = MakeFixture(start);
                var movingTarget = moving.GetComponent<HuntingCaptureTarget>();
                StartHold(moving);
                randomField.SetValue(movingTarget, new NoBrace());
                var directions = new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
                var direction = directions.FirstOrDefault(d => input.area.IsSegmentSafe(start,
                    start + HuntingRopeValidation.WorldDirection(camera, d) * .6f));
                Check(direction != Vector2.zero, "Fixture has a clear short segment for native strong pull");
                var fixedStrongPoint = HuntingRopeValidation.PullPoint(input, capture, moving, direction, 100);
                input.MovePointer(fixedStrongPoint);
                float hpBefore = movingTarget.Hp;
                var locationBefore = moving.SurfacePosition;
                for (int tick = 0; tick < 3; tick++)
                {
                    input.MovePointer(fixedStrongPoint);
                    capture.TickRope(1f / 60);
                }
                Check(capture.PointerPosition == fixedStrongPoint
                    && (moving.SurfacePosition - locationBefore).sqrMagnitude > .0001f,
                    "A stationary strong-tension grip moves the animal toward the stylus");
                Check(movingTarget.Hp < hpBefore, "Stationary strong tension also deals native HP damage");

                var retained = capture.RopeState;
                int wearBefore = retained.remaining;
                input.EndPointer(capture.PointerPosition);
                Check(movingTarget.IsBound && !capture.IsPulling,
                    "Releasing the stylus ends the grip while preserving the mark");
                input.BeginPointer(Center(moving));
                Check(capture.IsPulling && ReferenceEquals(retained, capture.RopeState)
                    && retained.remaining == wearBefore,
                    "Retouch reuses the same rope and does not erase its wear");

                // Controlled native state isolates refill from the transition's capacity decay.
                retained.remaining = retained.maximum - 25;
                retained.capacity = retained.maximum;
                retained.phase = NdsRopePhase.Slack;
                retained.damageCarry = 0;
                float slackHp = movingTarget.Hp;
                input.MovePointer(HuntingRopeValidation.PullPoint(input, capture, moving, direction, 20));
                for (int tick = 1; tick <= 3; tick++)
                {
                    capture.TickRope(1f / 60);
                    Check(retained.remaining == Math.Min(retained.maximum - 25 + tick * 10, retained.maximum)
                        && movingTarget.Hp == slackHp,
                        "Slack refill matches native ten-unit tick and cap, tick " + tick);
                }
                var slackPosition = moving.SurfacePosition;
                int slackWear = retained.remaining;
                Time.timeScale = 0;
                capture.TickRope(1);
                Check(retained.remaining == slackWear && movingTarget.Hp == slackHp
                    && moving.SurfacePosition == slackPosition, "Paused capture neither moves nor consumes or restores resources");
                Time.timeScale = 1;
                input.MovePointer(HuntingRopeValidation.PullPoint(input, capture, moving, direction, 161));
                Check(!movingTarget.IsBound && movingTarget.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                    && retained.IsBroken && retained.remaining == 0,
                    "Crossing the native 160-unit reach snaps the retained rope immediately");
                FinishFixture(moving);
                File.WriteAllText("../Document/Validation/HuntingRope_Hold_Validation.txt",
                    "PASS: " + checks.Count + " native hold checks; old drag-delta-only expectations are retired.\n"
                    + string.Join("\n", checks) + "\n\n" + string.Join("\n", traces));
                Debug.Log("[Rope hold] Native stationary-tension checks passed: " + checks.Count);
            }
            catch (Exception e)
            {
                File.WriteAllText("../Document/Validation/HuntingRope_Hold_Validation.txt",
                    "FAIL: " + e + "\nCompleted checks:\n" + string.Join("\n", checks) + "\n" + string.Join("\n", traces));
                throw;
            }
            finally
            {
                Time.timeScale = 1;
                input.CancelPointer(); capture.ReleaseRope();
                capture.SelectTool(tool); capture.ropeGrade = grade;
                foreach (var animal in fixtures) if (animal != null) UnityEngine.Object.DestroyImmediate(animal.gameObject);
                foreach (var animal in originals) if (animal != null) input.area.Register(animal);
                camera.transform.position = position; camera.orthographicSize = size;
                clock.hour = hour; clock.timeRunning = running;
                nav.enabled = navigation; Time.timeScale = timeScale; EditorApplication.isPaused = paused;
            }
        }
    }
}
