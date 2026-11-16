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
            var checks = new List<string>();
            void Check(bool pass, string description) { if (!pass) throw new Exception(description); checks.Add(description); }
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var capture = input.GetComponent<HuntingRopeCapture>(); var camera = input.targetCamera;
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var nav = camera.GetComponent<HuntingCameraController>();
            var originals = input.area.Animals.ToArray(); var fixtures = new List<HuntingWildlifeAgent>();
            var position = camera.transform.position; float zoom = camera.orthographicSize, hour = clock.hour, scale = Time.timeScale;
            bool paused = EditorApplication.isPaused, running = clock.timeRunning, navigation = nav.enabled;
            var tool = capture.tool; var grade = capture.ropeGrade; int countBefore = capture.Collected.Count;
            Vector2 Center(HuntingWildlifeAgent a) { input.TryScreenBounds(a, out var rect, out _); return rect.center; }
            void Draw(IReadOnlyList<Vector2> path)
            { input.BeginPointer(path[0]); foreach (var p in path) input.MovePointer(p); input.EndPointer(path[path.Count - 1]); }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 22; clock.timeRunning = false; nav.enabled = false;
                capture.ReleaseRope(); capture.SelectTool(HuntingCaptureTool.Rope); capture.ropeGrade = NdsRopeGrade.DigiAlpha;
                foreach (var original in originals) input.area.Unregister(original);
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p => input.area.Refuges.Min(r => (r.point-p).sqrMagnitude)).First();
                var a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a);
                input.area.TryGetNearest(start + Vector3.right * 4, WildlifeHabitat.Land, out var second);
                var b = HuntingRopeValidation.Create(spawner, second, WildlifeHabitat.Land, "Fox"); fixtures.Add(b);
                camera.orthographicSize = 11; camera.transform.position = (start + second) * .5f + Vector3.up * .7f - camera.transform.forward * 30;
                var target = a.GetComponent<HuntingCaptureTarget>(); var other = b.GetComponent<HuntingCaptureTarget>();
                var middle = (Center(a) + Center(b)) * .5f;
                var path = HuntingRopeGestureValidation.Shape(middle, new Vector2(300,180), 360, 60, false, false);
                Draw(path);
                Check(target.IsBound && other.IsBound && capture.MarkedTargets.Count == 2, "One enclosure marks both animals");
                input.BeginPointer(Center(a)); Check(capture.BoundTarget == target && capture.IsPulling, "Retouch chooses the first marked animal");
                input.EndPointer(Center(a)); input.BeginPointer(Center(b));
                Check(capture.BoundTarget == other && target.IsBound, "Switching the grip preserves the other marker");
                capture.SelectTool(HuntingCaptureTool.Hand); capture.SelectTool(HuntingCaptureTool.Rope);
                Check(target.IsBound && other.IsBound && !capture.IsPulling, "Tool changes end the grip and preserve both markers");
                input.BeginPointer(Center(a));
                float pixelScale = camera.pixelHeight / 192f;
                input.MovePointer(capture.RopeAnchor + Vector2.right * 50 * pixelScale);
                capture.TickRope(2f/60);
                Check(target.RopeFleeSpeedMultiplier == .5f, "Taut resistance command halves fleeing movement");
                input.EndPointer(capture.PointerPosition);
                Check(target.RopeFleeSpeedMultiplier == 1, "Releasing restores normal fleeing speed");
                input.BeginPointer(Center(a));
                var anchor = capture.RopeAnchor; a.animator.Update(.2f);
                Check(Vector2.Distance(anchor, capture.RopeAnchor) < .001f, "Animation pose does not shift the mechanical rope anchor");
                input.MovePointer(capture.RopeAnchor + new Vector2(96,128) * pixelScale);
                Check(target.IsBound, "Exactly 160 reference units diagonally does not trigger an early break");
                input.EndPointer(capture.RopeAnchor + Vector2.right * 161 * pixelScale);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched,
                    "Fast stretch-and-release breaks before a simulation tick");
                Check(other.IsBound, "A broken rope only clears its own target marker");
                Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                input.MovePointer(capture.RopeAnchor + Vector2.right * 50 * pixelScale);
                target.captureStage = NdsCaptureStage.Mega;
                input.EndPointer(capture.PointerPosition); input.BeginPointer(Center(a));
                input.MovePointer(capture.RopeAnchor + Vector2.right * 50 * pixelScale);
                for (int i = 0; i < 292; i++) capture.TickRope(1f/60);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted,
                    "A real held grip depletes Digi Alpha on native tick 292");
                // Keep the second actor out of collision tests, preserving its marker.
                input.area.Unregister(b);
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                    var direction = new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down }.First(dir =>
                        input.TryRopePullStep(a, capture.RopeAnchor + dir * 100 * pixelScale, 4f/fps, out var next)
                        && input.area.IsSegmentSafe(a.transform.position,next));
                    for (int i = 0; i < 4; i++)
                    {
                        var before = input.ProjectCapturePoint(a.transform.position);
                        input.MovePointer(capture.RopeAnchor + direction * 100 * pixelScale);
                        capture.TickRope(1f/fps);
                        float moved = Vector2.Distance(before,input.ProjectCapturePoint(a.transform.position)) / pixelScale;
                        Check(Mathf.Abs(moved - 180f/fps) < .04f, fps + " FPS frame " + i + " moves continuously: " + moved.ToString("F3"));
                    }
                    input.EndPointer(capture.PointerPosition);
                }
                input.BeginPointer(Center(a)); target.Pull(capture,10000);
                var exhaustedPosition = a.transform.position;
                var pullDirection = new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down }.First(dir =>
                    input.TryRopePullStep(a,capture.RopeAnchor + dir*100*pixelScale,out var next) && input.area.IsSegmentSafe(a.transform.position,next));
                input.MovePointer(capture.RopeAnchor + pullDirection*100*pixelScale); capture.TickRope(1f/120);
                Check(target.IsExhausted && target.IsBeingDragged && a.transform.position != exhaustedPosition,
                    "HP zero animal remains draggable with fractional frame motion");
                Check(capture.RopeState.remaining < capture.RopeState.maximum, "HP zero does not stop rope wear");
                input.EndPointer(capture.PointerPosition); capture.SelectTool(HuntingCaptureTool.Hand);
                input.BeginPointer(Center(a));
                Check(target.IsCollected && capture.Collected.Count == countBefore+1, "Hand collects on press without waiting for release or a hold timer");
                input.EndPointer(Center(a));
                Check(capture.Collected.Count == countBefore+1, "Hand release does not duplicate the collection");
                File.WriteAllText("../Document/HuntingRope_IntegrationAudit_Validation.txt", "PASS: " + checks.Count + " checks\n" + string.Join("\n",checks));
            }
            catch (Exception e) { File.WriteAllText("../Document/HuntingRope_IntegrationAudit_Validation.txt", "FAIL: " + e + "\n" + string.Join("\n",checks)); throw; }
            finally
            {
                input.CancelPointer(); capture.ReleaseRope(); capture.SelectTool(tool); capture.ropeGrade = grade;
                var records = (List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected",Private).GetValue(capture);
                records.RemoveRange(countBefore, records.Count-countBefore);
                foreach (var a in fixtures) if (a != null) UnityEngine.Object.DestroyImmediate(a.gameObject);
                foreach (var a in originals) if (a != null) input.area.Register(a);
                camera.transform.position=position; camera.orthographicSize=zoom; clock.hour=hour; clock.timeRunning=running;
                nav.enabled=navigation; Time.timeScale=scale; EditorApplication.isPaused=paused;
            }
        }
    }
}
