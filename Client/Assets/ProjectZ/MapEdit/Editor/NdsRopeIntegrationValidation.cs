using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class NdsRopeIntegrationValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        [MenuItem("ProjectZ/Wildlife/Validate Rope Integration Audit (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
            Directory.CreateDirectory("../Document/Validation");
            var table = WildlifeTable.Parse(File.ReadAllText(WildlifeTableEditor.JsonSourcePath));
            var checks = new List<string>();
            void Check(bool pass, string description) { if (!pass) throw new Exception(description); checks.Add(description); }
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var capture = input.GetComponent<HuntingRopeCapture>(); var camera = input.targetCamera;
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var nav = camera.GetComponent<HuntingCameraController>();
            var originals = input.area.Animals.ToArray(); var fixtures = new List<HuntingWildlifeAgent>();
            var position = camera.transform.position; float zoom = camera.orthographicSize, hour = clock.hour, scale = Time.timeScale;
            var originalRect = camera.rect;
            bool paused = EditorApplication.isPaused, running = clock.timeRunning, navigation = nav.enabled;
            var tool = capture.tool; var grade = capture.ropeGrade; int countBefore = capture.Collected.Count;
            var hud = capture.GetComponent<HuntingCaptureHUD>();
            var status = (UnityEngine.UI.Text)typeof(HuntingCaptureHUD).GetField("ropeStatus", Private).GetValue(hud);
            var updateHud = typeof(HuntingCaptureHUD).GetMethod("LateUpdate", Private);
            Vector2 Center(HuntingWildlifeAgent a) { input.TryScreenBounds(a, out var rect, out _); return rect.center; }
            Vector2 PullPoint(HuntingWildlifeAgent a, Vector2 direction, float distance)
                => HuntingRopeValidation.PullPoint(input, capture, a, direction, distance);
            Vector2 SafePullDirection(HuntingWildlifeAgent a, float seconds)
                => new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down }.First(direction =>
                    input.area.IsSegmentSafe(a.SurfacePosition, a.SurfacePosition
                        + HuntingRopeValidation.WorldDirection(camera, direction) * (capture.RopePullSpeed * seconds)));
            void Draw(IReadOnlyList<Vector2> path)
            { input.BeginPointer(path[0]); foreach (var p in path) input.MovePointer(p); input.EndPointer(path[path.Count - 1]); }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 22; clock.timeRunning = false; nav.enabled = false;
                capture.ReleaseRope(); capture.SelectTool(HuntingCaptureTool.Rope); capture.ropeGrade = NdsRopeGrade.DigiAlpha;
                var map = input.area.map;
                var adjacentOffset = map.CellPosition(Vector2Int.right) - map.CellPosition(Vector2Int.zero);
                float tileSpacing = map.transform.TransformVector(adjacentOffset).magnitude;
                Check(Mathf.Abs(capture.RopeBreakDistance - 3 * tileSpacing) < .0001f,
                    "The distance limit equals three adjacent hex-center intervals");
                Check(originals.Length == 10 && originals.Count(x => x.habitat == WildlifeHabitat.Land) == 7,
                    "Runtime spawns 7 land and 3 sea animals");
                foreach (var original in originals)
                {
                    var profile = original.GetComponent<HuntingCaptureTarget>();
                    var row = table.Animals[original.animalId];
                    Check(profile.maxHp == row.MaxHp && profile.strength == row.Strength
                        && profile.captureResistance == row.CaptureResistance && profile.ropeResistanceType == row.RopeResistanceType
                        && original.FleeSpeedMultiplier == row.FleeMultiplier, original.animalId + " runtime stats match JSON");
                    input.area.Unregister(original);
                }
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p => input.area.Refuges.Min(r => (r.point-p).sqrMagnitude)).First();
                var a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a);
                input.area.TryGetNearest(start + Vector3.right * 4, WildlifeHabitat.Land, out var second);
                var b = HuntingRopeValidation.Create(spawner, second, WildlifeHabitat.Land, "Fox"); fixtures.Add(b);
                camera.orthographicSize = 11; camera.transform.position = (start + second) * .5f + Vector3.up * .7f - camera.transform.forward * 30;
                var target = a.GetComponent<HuntingCaptureTarget>(); var other = b.GetComponent<HuntingCaptureTarget>();
                input.TryScreenBounds(a, out var firstBody, out _);
                input.TryScreenBounds(b, out var secondBody, out _);
                var min = Vector2.Min(firstBody.min, secondBody.min);
                var max = Vector2.Max(firstBody.max, secondBody.max);
                var path = HuntingRopeGestureValidation.Shape((min + max) * .5f, (max - min) * .75f, 360, 60, false, false);
                Draw(path);
                Check(target.IsBound && other.IsBound && capture.MarkedTargets.Count == 2, "One enclosure marks both animals");
                input.BeginPointer(Center(a)); Check(capture.BoundTarget == target && capture.IsPulling, "Retouch chooses the first marked animal");
                input.EndPointer(Center(a)); input.BeginPointer(Center(b));
                Check(capture.BoundTarget == other && target.IsBound, "Switching the grip preserves the other marker");
                capture.SelectTool(HuntingCaptureTool.Hand); capture.SelectTool(HuntingCaptureTool.Rope);
                Check(target.IsBound && other.IsBound && !capture.IsPulling, "Tool changes end the grip and preserve both markers");
                input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                capture.TickRope(2f/60);
                Check(target.RopeFleeSpeedMultiplier == .5f && a.FleeSpeedMultiplier == 2, "Taut movement is half of 2x fleeing, i.e. base movement speed");
                var attached = target.AttachedRope; float worn = attached.remaining, hpAfterPull = target.Hp;
                input.EndPointer(capture.PointerPosition);
                capture.SelectTool(HuntingCaptureTool.Hand); capture.SelectTool(HuntingCaptureTool.Rope);
                Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                Check(ReferenceEquals(attached, capture.RopeState) && capture.RopeState.remaining == worn && target.Hp == hpAfterPull, "Regrab, tool switch and redraw preserve rope durability and HP");
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                input.MovePointer(PullPoint(a, Vector2.right, 20)); capture.TickRope(1f/60);
                float recoveryStart=capture.RopeState.remaining;
                capture.TickRope(.5f);
                Check(capture.RopeState.remaining > recoveryStart && capture.RopeState.remaining-recoveryStart <= 18 && target.Hp == hpAfterPull, "Slack recovers at 10% per second without damaging HP");
                input.EndPointer(capture.PointerPosition);
                Check(target.RopeFleeSpeedMultiplier == 1, "Releasing restores normal fleeing speed");
                input.BeginPointer(Center(a));
                var anchor = a.SurfacePosition; a.animator.Update(.2f);
                Check(a.SurfacePosition == anchor, "Animation pose does not shift the mechanical rope anchor");
                float initialReach = 0;
                foreach (float size in new[] { 7f, 15f })
                {
                    camera.orthographicSize = size;
                    camera.rect = size == 7f ? originalRect : new Rect(.1f, .1f, .8f, .8f);
                    input.MovePointer(PullPoint(a, Vector2.right, 50));
                    if (size == 7f) initialReach = capture.RopeLength;
                    capture.TickRope(1f / 60);
                    Check(capture.RopeState.phase == NdsRopePhase.Taut && Mathf.Abs(capture.RopeLength - initialReach) < .001f,
                        "Same world endpoints give the same reach and tension at zoom " + size);
                }
                camera.rect = originalRect; camera.orthographicSize = 11;
                // Find a diagonal on level ground so the projected endpoint retains the requested length.
                var limit = Enumerable.Range(0, 12).Select(i => (i + .5f) * Mathf.PI / 6f)
                    .Select(angle => PullPoint(a, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), 160))
                    .First(screen => input.TryRopeWorldPoint(screen, a.SurfacePosition.y, out var world)
                        && Mathf.Abs(Vector3.Distance(a.SurfacePosition, world) - capture.RopeBreakDistance) < .000003f);
                input.MovePointer(limit);
                Check(target.IsBound && Mathf.Abs(capture.RopeLength - capture.RopeBreakDistance) < .000003f,
                    "Exactly the maximum world reach diagonally does not trigger an early break");
                input.EndPointer(PullPoint(a, Vector2.right, 161));
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched,
                    "Fast stretch-and-release breaks before a simulation tick");
                Check(other.IsBound, "A broken rope only clears its own target marker");

                Draw(HuntingRopeValidation.Loop(input, a));
                input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 159.5f));
                capture.TickRope(1f / 120f);
                // Simulate a projection change after pointer input and before the remaining
                // half of the native tick. Pull motion could otherwise shrink this reach.
                var cameraBeforeStretch = camera.transform.position;
                float shift = capture.WorldDistance(160.4f) - capture.RopeLength;
                camera.transform.position += camera.transform.right * shift;
                var positionBeforePull = a.transform.position;
                Check(input.TryRopeWorldPoint(capture.PointerPosition, a.SurfacePosition.y, out var worldPointer)
                    && Vector3.Distance(a.SurfacePosition, worldPointer) > capture.RopeBreakDistance,
                    "The rope crosses the maximum world distance between native ticks");
                capture.TickRope(1f / 120f);
                camera.transform.position = cameraBeforeStretch;
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                    && a.transform.position == positionBeforePull, "A fractional pull frame checks reach before moving the animal");

                Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                var hpBeforeHold = target.Hp;
                for (int i = 0; i < 610 && capture.IsPulling; i++) capture.TickRope(1f/60);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted,
                    "A held grip can deplete Digi Alpha without continuous movement");
                Check(target.Hp > hpBeforeHold - 3f && other.IsBound, "Stationary tension spends durability without continuous HP loss");
                updateHud.Invoke(hud, null);
                Check(status.gameObject.activeInHierarchy && status.text == "ROPE SNAPPED  |  DURABILITY 0%",
                    "A wear snap stays visible above the animal with its cause");
                var fill = (UnityEngine.UI.Image)typeof(HuntingCaptureHUD).GetField("durability", Private).GetValue(hud);
                Check(fill.rectTransform.anchorMax.x == 0, "A broken rope empties the durability gauge");
                // Keep the second actor out of collision tests, preserving its marker.
                input.area.Unregister(b);
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                    var direction = SafePullDirection(a, 4f / fps);
                    for (int i = 0; i < 4; i++)
                    {
                        var before = a.SurfacePosition;
                        input.MovePointer(PullPoint(a, direction, 100));
                        capture.TickRope(1f/fps);
                        float moved = Vector3.ProjectOnPlane(a.SurfacePosition - before, Vector3.up).magnitude;
                        Check(Mathf.Abs(moved - capture.RopePullSpeed / fps) < .001f,
                            fps + " FPS frame " + i + " moves continuously in world units: " + moved.ToString("F3"));
                    }
                    input.EndPointer(capture.PointerPosition);
                }
                input.BeginPointer(Center(a)); target.Pull(capture,10000);
                var exhaustedPosition = a.transform.position;
                var pullDirection = SafePullDirection(a, 1f / 120);
                input.MovePointer(PullPoint(a, pullDirection, 100)); capture.TickRope(1f/120);
                Check(target.IsExhausted && target.IsBeingDragged && a.transform.position != exhaustedPosition,
                    "HP zero animal remains draggable with fractional frame motion");
                Check(capture.RopeState.remaining < capture.RopeState.maximum, "HP zero does not stop rope wear");
                input.EndPointer(capture.PointerPosition);
                input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 164));
                Check(!target.IsBound && !capture.IsPulling && target.IsExhausted
                    && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched && target.LastSnapLength > capture.RopeBreakDistance,
                    "Overstretch still snaps an exhausted target and records its reach");
                updateHud.Invoke(hud, null);
                Check(status.gameObject.activeInHierarchy
                    && status.text == $"ROPE SNAPPED  |  DIST {target.LastSnapLength:0.00}/{capture.RopeBreakDistance:0.00}",
                    "Distance snap stays visible below READY with the measured reach");
                capture.SelectTool(HuntingCaptureTool.Hand);
                input.BeginPointer(Center(a));
                Check(target.IsCollected && capture.Collected.Count == countBefore+1, "Hand collects on press without waiting for release or a hold timer");
                input.EndPointer(Center(a));
                Check(capture.Collected.Count == countBefore+1, "Hand release does not duplicate the collection");
                File.WriteAllText("../Document/Validation/HuntingRope_IntegrationAudit_Validation.txt", "PASS: " + checks.Count + " checks\n" + string.Join("\n",checks));
            }
            catch (Exception e) { File.WriteAllText("../Document/Validation/HuntingRope_IntegrationAudit_Validation.txt", "FAIL: " + e + "\n" + string.Join("\n",checks)); throw; }
            finally
            {
                input.CancelPointer(); capture.ReleaseRope(); capture.SelectTool(tool); capture.ropeGrade = grade;
                var records = (List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected",Private).GetValue(capture);
                records.RemoveRange(countBefore, records.Count-countBefore);
                foreach (var a in fixtures) if (a != null) UnityEngine.Object.DestroyImmediate(a.gameObject);
                foreach (var a in originals) if (a != null) input.area.Register(a);
                camera.transform.position=position; camera.orthographicSize=zoom; camera.rect=originalRect; clock.hour=hour; clock.timeRunning=running;
                nav.enabled=navigation; Time.timeScale=scale; EditorApplication.isPaused=paused;
            }
        }
    }
}
