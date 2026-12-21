using System;
using System.Linq;
using System.Collections.Generic;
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
            var a = go.GetComponent<HuntingWildlifeAgent>() ?? go.AddComponent<HuntingWildlifeAgent>();
            var target = go.GetComponent<HuntingCaptureTarget>() ?? go.AddComponent<HuntingCaptureTarget>();
            var data = WildlifeTable.Parse(s.tableJson.text).Animals.Values.First(row => row.PrefabKey == "Rabbit");
            target.Configure(data);
            target.fleeMultiplier = 2;
            a.animalId = "Validation_Rabbit"; a.area = s.area; a.habitat = data.Habitat;
            a.dayNightCycle = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            a.animator = go.GetComponentInChildren<Animator>(); a.animator.runtimeAnimatorController = b.controller;
            go.SetActive(true);
            typeof(HuntingWildlifeAgent).GetMethod("Start", Flags).Invoke(a, null);
            return a;
        }
        static void Rest(HuntingWildlifeAgent animal)
        {
            var fatigue = (NdsWildlifeFatigue)typeof(HuntingWildlifeAgent).GetField("fatigue", Flags).GetValue(animal);
            fatigue.Advance((fatigue.Maximum + 1) / 60d, NdsFatigueActivity.Idle, false, () => 19);
            Step(animal, 0);
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Touch Capture (Play Mode)")]
        public static void ValidatePlay()
        {
            Require(EditorApplication.isPlaying, "Enter Play mode.");
            var s = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            Require(s != null && s.area != null, "Expected hunting spawner and area.");
            var area = s.area; var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            Require(input != null && clock != null && input.targetCamera != null, "Expected capture input, clock and camera.");
            Require(clock.Session == null || clock.Session.Phase == HuntingSessionPhase.Hunting, "Start hunting before running input validation.");
            var rope = input.GetComponent<HuntingRopeCapture>();
            Require(rope != null, "Expected production rope/hand controller.");
            using var loadout = new HuntingLoadoutValidationScope(rope, true);
            var previousTool = rope != null ? rope.tool : HuntingCaptureTool.Hand;
            var cam = input.targetCamera; var controller = cam.GetComponent<HuntingCameraController>();
            Require(controller != null, "Expected hunting camera controller.");
            var actors = area.Animals.ToArray();
            var collected = (List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected", Flags).GetValue(rope);
            var originalCollected = collected.ToArray();
            bool paused = EditorApplication.isPaused, run = clock.timeRunning, enabled = controller.enabled;
            float hour = clock.hour, zoom = cam.orthographicSize, originalTimeScale = Time.timeScale;
            Vector3 cameraPosition = cam.transform.position;
            HuntingWildlifeAgent a = null, b = null, emptyHp = null;
            try
            {
                if (rope != null) rope.SelectTool(HuntingCaptureTool.Hand);
                EditorApplication.isPaused = true; clock.timeRunning = false; clock.hour = 12; controller.enabled = false; Time.timeScale = 1;
                // Preserve the user's catch while leaving room for a disposable hand-collection fixture.
                collected.Clear();
                Require(rope.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
                    "The native enclosure controller requires its actual rope loadout slot.");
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

                // Camera dragging is the MOVE tool. HAND acts on press and cannot be undone by a later drag.
                rope.SelectTool(HuntingCaptureTool.Move);
                input.BeginPointer(tap); input.MovePointer(tap + Vector2.right * 80);
                Require(!input.EndPointer(tap + Vector2.right * 80) && !a.IsCaptureAttemptActive, "MOVE disturbed an animal.");
                input.BeginPointer(tap); input.CancelPointer();
                Require(!input.EndPointer(tap) && !a.IsCaptureAttemptActive, "Cancelled MOVE gesture disturbed an animal.");
                rope.SelectTool(HuntingCaptureTool.Hand);
                input.BeginPointer(new Vector2(-100, -100));
                Require(!input.EndPointer(new Vector2(-100, -100)) && !a.IsCaptureAttemptActive, "Off-screen hand press disturbed an animal.");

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

                // Clock changes do not force sleep. Fatigue creates two independent resting fixtures.
                clock.hour = 22; Step(a, 0); Step(b, 0);
                Require(!a.IsSleeping && !b.IsSleeping, "Night incorrectly forced natural rest.");
                Rest(a); Rest(b);
                Require(a.IsSleeping && b.IsSleeping, "Fatigue fixtures did not rest.");
                input.BeginPointer(tap);
                Require(!a.IsCaptureAttemptActive, "Sampling HAND input changed the actor before its native phase.");
                HuntingRopeValidation.StepNativeInput(input);
                Require(input.LastTarget == a && !a.IsCaptureAttemptActive && a.CaptureAttemptCount == 0 && a.IsSleeping,
                    "NonREADY HAND33 changed logical rest/flee instead of presentation alone.");
                input.MovePointer(tap + Vector2.right * 80); input.CancelPointer();
                Require(!input.EndPointer(tap + Vector2.right * 80) && a.CaptureAttemptCount == 0,
                    "A dragged/cancelled HAND gesture created an escape or a duplicate action.");

                // HP0 from direct/native poison-style damage is not a capture state.
                // Repeated unsuccessful HAND presses must never manufacture8->10->11.
                area.Unregister(a);
                area.Unregister(b); // No overlapping picker candidate in this disposable slot.
                emptyHp = Create(s, other, "CaptureValidation_HandHpZero");
                emptyHp.moveSpeed = 0;
                var emptyTarget = emptyHp.GetComponent<HuntingCaptureTarget>();
                typeof(HuntingCaptureTarget).GetMethod("ApplyDamage", Flags).Invoke(emptyTarget, new object[] { emptyTarget.maxHp });
                cam.transform.position = emptyHp.SurfacePosition + Vector3.up * .7f - cam.transform.forward * 30;
                for (int tick = 0; tick < 300; tick++)
                {
                    if (tick % 30 == 0)
                    {
                        Require(input.TryScreenBounds(emptyHp, out var emptyBounds, out _), "HP0 hand fixture is not visible.");
                        Require(input.FindTarget(emptyBounds.center) == emptyHp, "The HP0 HAND press would pick another animal.");
                        input.BeginPointer(emptyBounds.center); input.EndPointer(emptyBounds.center);
                    }
                    HuntingRopeValidation.StepNativeInput(input);
                    Require(emptyTarget.Hp == 0 && !emptyTarget.NativeReadyFlag && !emptyHp.IsCaptureAttemptActive
                        && !emptyHp.IsNativeReadyTransitionActive && !emptyTarget.IsCollected,
                        "NonREADY HAND manufactured capture progression at tick" + tick);
                }
                UnityEngine.Object.DestroyImmediate(emptyHp.gameObject); emptyHp = null;
                area.Register(a); area.Register(b);
                cam.transform.position = beforeUI;

                // The actual enclosure35, rather than a rejected HAND33, starts escape.
                rope.SelectTool(HuntingCaptureTool.Rope);
                HuntingRopeValidation.Draw(input, HuntingRopeValidation.Loop(input, a));
                Require(a.GetComponent<HuntingCaptureTarget>().IsBound && a.CaptureAttemptCount == 1,
                    "Actual enclosure did not mark exactly one sleeping target.");
                rope.SelectTool(HuntingCaptureTool.Hand);
                Require(a.IsCaptureAttemptActive && a.IsSeekingRefuge && !a.IsSleeping && !a.IsHidden, "Enclosure did not start escape.");
                Require(!b.IsCaptureAttemptActive && b.IsSleeping, "Touching A changed B.");
                Require(a.RefugeKind == WildlifeRefugeKind.Cave, "Near-cave animal chose wrong refuge.");
                float speed = (float)typeof(HuntingWildlifeAgent).GetField("tripSpeed", Flags).GetValue(a);
                Require(Mathf.Approximately(speed, a.moveSpeed * 2), "Native flee mode must use twice base speed.");
                var indicator = input.GetComponent<HuntingCaptureIndicator>(); indicator.Refresh();
                Require(indicator.VisibleCount == 0, "A bound target should show the rope HUD without a duplicate unbound alert.");
                input.BeginPointer(tap);
                HuntingRopeValidation.StepNativeInput(input);
                Require(a.CaptureAttemptCount == 1, "Repeated HAND press restarted escape.");
                Require(!input.EndPointer(tap) && a.CaptureAttemptCount == 1, "Release dispatched a second HAND action.");
                for (int i = 0; i < 1500 && !a.IsHidden; i++) Step(a, .05f);
                Require(a.IsHidden && !a.IsSleeping && a.DistanceTravelled > 3, "A did not enter the cave or retained natural rest while hidden.");
                Require(!a.BeginCaptureAttempt(), "Hidden animal accepted capture.");
                indicator.Refresh(); Require(indicator.VisibleCount == 0, "Hidden animal kept the alert visible.");
                Require(!input.TryScreenBounds(a, out _, out _), "Hidden animal remained selectable.");
                Require(!b.IsCaptureAttemptActive, "Other animal changed during A escape.");
                // Exhausted B is collected immediately on press; release/cancel must not collect twice.
                var targetB = b.GetComponent<HuntingCaptureTarget>();
                targetB.ApplyFieldDamage(targetB.maxHp);
                Require(targetB.Hp == 0 && !targetB.IsReadyForCollection && !targetB.Collect(),
                    "HP subtraction incorrectly bypassed the native state8 ->10 ->11 readiness path.");
                for (int tick = 1; tick <= 15; tick++)
                {
                    Step(b, 1f / 60);
                    Require(b.IsNativeReadyTransitionActive && !targetB.NativeReadyFlag,
                        "Collection fixture left native state10 early at update" + tick);
                }
                Step(b, 1f / 60);
                Require(targetB.NativeReadyFlag && targetB.IsReadyForCollection && !b.IsNativeReadyTransitionActive,
                    "Collection fixture did not enter native READY11 after state10's15 parent updates.");
                cam.transform.position = b.SurfacePosition + Vector3.up * .7f - cam.transform.forward * 30;
                Require(input.TryScreenBounds(b, out var collectBounds, out _), "No collection fixture bounds.");
                input.BeginPointer(collectBounds.center);
                Require(!targetB.IsCollected, "HAND input collected before the post-loadout phase.");
                HuntingRopeValidation.StepNativeInput(input);
                Require(targetB.IsCollected && !b.gameObject.activeSelf && collected.Count == 1,
                    "Ready target was not collected in the native HAND phase after press.");
                input.CancelPointer();
                Require(!input.EndPointer(collectBounds.center) && collected.Count == 1, "Release/cancel collected twice.");
                Debug.Log("[Wildlife][Capture][PASS] Curved picking; MOVE/UI/off-screen rejection; nonREADY HAND presentation only including300 HP0 ticks; actual enclosure fatigue wake and2x flee; cave entry; hidden exclusion; READY collection on press without duplicate.");
            }
            finally
            {
                input.CancelPointer();
                collected.Clear(); collected.AddRange(originalCollected);
                if (rope != null) rope.SelectTool(previousTool);
                if (a != null) UnityEngine.Object.DestroyImmediate(a.gameObject);
                if (b != null) UnityEngine.Object.DestroyImmediate(b.gameObject);
                if (emptyHp != null) UnityEngine.Object.DestroyImmediate(emptyHp.gameObject);
                foreach (var actor in actors) if (actor != null && actor.isActiveAndEnabled) area.Register(actor);
                clock.hour = hour; clock.timeRunning = run;
                cam.orthographicSize = zoom; cam.transform.position = cameraPosition;
                controller.enabled = enabled; Time.timeScale = originalTimeScale; EditorApplication.isPaused = paused;
            }
        }
    }
}
