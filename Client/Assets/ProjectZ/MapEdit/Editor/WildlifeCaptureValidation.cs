using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit.Editor
{
    public static class WildlifeCaptureValidation
    {
        static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Require(bool value, string message) { if (!value) throw new InvalidOperationException("[Capture validation] " + message); }
        static void Step(HuntingWildlifeAgent a, float time) => typeof(HuntingWildlifeAgent).GetMethod("Tick", Flags).Invoke(a, new object[] { time });
        static HuntingWildlifeAgent Create(HuntingWildlifeSpawner s, Vector3 p, string name)
        {
            var b = s.catalog.Find("Rabbit");
            var go = UnityEngine.Object.Instantiate(b.prefab); go.SetActive(false);
            go.name = name; go.hideFlags = HideFlags.DontSave; go.transform.position = p;
            go.transform.localScale = Vector3.one * 1.8f;
            var a = go.AddComponent<HuntingWildlifeAgent>(); a.area = s.area;
            a.dayNightCycle = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            a.animator = go.GetComponentInChildren<Animator>(); a.animator.runtimeAnimatorController = b.controller;
            go.SetActive(true);
            typeof(HuntingWildlifeAgent).GetMethod("Start", Flags).Invoke(a, null);
            return a;
        }

        [MenuItem("ProjectZ/Wildlife/Validate Touch Capture (Play Mode)")]
        public static void ValidatePlay()
        {
            Require(EditorApplication.isPlaying, "Enter Play mode.");
            var s = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var area = s.area; var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var rope = input.GetComponent<HuntingRopeCapture>();
            var previousTool = rope != null ? rope.tool : HuntingCaptureTool.Hand;
            var cam = input.targetCamera; var controller = cam.GetComponent<HuntingCameraController>();
            var actors = area.Animals.ToArray();
            bool paused = EditorApplication.isPaused, run = clock.timeRunning, enabled = controller.enabled;
            float hour = clock.hour, zoom = cam.orthographicSize;
            Vector3 cameraPosition = cam.transform.position;
            HuntingWildlifeAgent a = null, b = null;
            try
            {
                if (rope != null) rope.SelectTool(HuntingCaptureTool.Hand);
                EditorApplication.isPaused = true; clock.timeRunning = false; clock.hour = 12; controller.enabled = false;
                foreach (var actor in actors) area.Unregister(actor);
                var cave = area.Refuges.First(r => r.kind == WildlifeRefugeKind.Cave);
                a = Create(s, cave.entrance, "CaptureValidation_A");
                Require(area.TryGetNearest(cave.entrance + Vector3.left * 7, WildlifeHabitat.Land, out var other), "No second test position.");
                b = Create(s, other, "CaptureValidation_B");
                cam.orthographicSize = 8;
                cam.transform.position = cave.entrance + Vector3.up * .7f - cam.transform.forward * 30;
                Require(input.TryScreenBounds(a, out var rect, out _), "No curved screen bounds.");
                Vector2 tap = rect.center;
                Require(input.FindTarget(tap) == a, "Projected animal A did not pick A.");

                // A drag over an animal is camera navigation, not a capture.
                input.BeginPointer(tap); input.MovePointer(tap + Vector2.right * 80);
                Require(!input.EndPointer(tap + Vector2.right * 80) && !a.IsCaptureAttemptActive, "Drag captured an animal.");
                input.BeginPointer(tap); input.CancelPointer();
                Require(!input.EndPointer(tap) && !a.IsCaptureAttemptActive, "Cancelled/multitouch gesture captured an animal.");
                input.BeginPointer(new Vector2(-100, -100));
                Require(!input.EndPointer(new Vector2(-100, -100)), "Off-screen tap captured an animal.");

                // Use the already-rendered HUD: a newly-created Graphic has depth=-1 until its first render.
                var slider = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightUI>().slider;
                var graphic = slider.GetComponentsInChildren<Graphic>().First(g => g.raycastTarget && g.depth >= 0);
                Vector2 uiPoint = RectTransformUtility.WorldToScreenPoint(null, graphic.rectTransform.TransformPoint(graphic.rectTransform.rect.center));
                Vector3 beforeUI = cam.transform.position;
                for (int i = 0; i < 8; i++)
                {
                    input.TryScreenBounds(a, out var underUI, out _);
                    var delta = underUI.center - uiPoint;
                    cam.transform.position += (cam.transform.right * delta.x + cam.transform.up * delta.y) * (2 * cam.orthographicSize / cam.pixelHeight);
                }
                input.TryScreenBounds(a, out var aligned, out _);
                Require(aligned.Contains(uiPoint), "Could not place A behind HUD for the UI test.");
                bool wasActive = a.IsCaptureAttemptActive;
                bool uiBlocked = (bool)typeof(HuntingCaptureInput).GetMethod("OverUI", Flags).Invoke(input, new object[] { uiPoint });
                input.BeginPointer(uiPoint);
                bool pointerClaimed = input.IsPointerCaptured;
                bool uiAccepted = input.EndPointer(uiPoint);
                Require(!uiAccepted && !a.IsCaptureAttemptActive, "UI tap captured the animal underneath: point=" + uiPoint + "; UI=" + uiBlocked + "; before=" + wasActive + "; claim=" + pointerClaimed + "; accepted=" + uiAccepted + "; depth=" + graphic.depth);
                cam.transform.position = beforeUI;

                // Touching a sleeping A wakes only A, and repeated taps do not reset its route.
                clock.hour = 22; Step(a, 0); Step(b, 0);
                Require(a.IsSleeping && b.IsSleeping, "Night fixture did not sleep.");
                input.BeginPointer(tap); Require(input.EndPointer(tap), "Animal tap was not accepted.");
                Require(a.IsCaptureAttemptActive && a.IsSeekingRefuge && !a.IsSleeping && !a.IsHidden, "A did not start escape.");
                Require(!b.IsCaptureAttemptActive && b.IsSleeping, "Touching A changed B.");
                Require(a.RefugeKind == WildlifeRefugeKind.Cave, "Near-cave animal chose wrong refuge.");
                float speed = (float)typeof(HuntingWildlifeAgent).GetField("tripSpeed", Flags).GetValue(a);
                Require(Mathf.Approximately(speed, a.moveSpeed * 1.5f), "Escape speed is not 1.5 times base speed.");
                var indicator = input.GetComponent<HuntingCaptureIndicator>(); indicator.Refresh();
                Require(indicator.VisibleCount == 1, "Expected an alert above A only.");
                input.BeginPointer(tap); Require(!input.EndPointer(tap) && a.CaptureAttemptCount == 1, "Repeated tap restarted capture.");
                for (int i = 0; i < 1500 && !a.IsHidden; i++) Step(a, .05f);
                Require(a.IsHidden && a.IsSleeping && a.DistanceTravelled > 3, "A failed to enter the cave before hiding.");
                Require(!a.BeginCaptureAttempt(), "Hidden animal accepted capture.");
                indicator.Refresh(); Require(indicator.VisibleCount == 0, "Hidden animal kept the alert visible.");
                Require(!input.TryScreenBounds(a, out _, out _), "Hidden animal remained selectable.");
                Require(!b.IsCaptureAttemptActive, "Other animal changed during A escape.");
                Debug.Log("[Wildlife][Capture][PASS] Curved screen picking, A-only capture, drag/UI/cancel rejection, repeated taps, night wake, 1.5x speed, A-only alert, cave entry and hidden exclusion.");
            }
            finally
            {
                input.CancelPointer();
                if (rope != null) rope.SelectTool(previousTool);
                if (a != null) UnityEngine.Object.DestroyImmediate(a.gameObject);
                if (b != null) UnityEngine.Object.DestroyImmediate(b.gameObject);
                foreach (var actor in actors) if (actor != null && actor.isActiveAndEnabled) area.Register(actor);
                clock.hour = hour; clock.timeRunning = run;
                cam.orthographicSize = zoom; cam.transform.position = cameraPosition;
                controller.enabled = enabled; EditorApplication.isPaused = paused;
            }
        }
    }
}
