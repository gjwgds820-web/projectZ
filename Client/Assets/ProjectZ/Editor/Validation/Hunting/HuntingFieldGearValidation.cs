using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingFieldGearValidation
    {
        [MenuItem("Tools/Project Z/Wildlife/Validate Bait and Wires (Play Mode)")]
        public static void Run() => Validate();

        public static int Validate()
        {
            int checks = HuntingEquipmentValidation.ValidateFieldPlacement();
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(message);
                checks++;
            }
            Check(Enum.GetValues(typeof(HuntingFieldItemKind)).Length == 22, "Native field catalog retains all22 entries.");
            Check(HuntingFieldGear.FoodKinds.Count == 4 && HuntingFieldGear.BaitKinds.Count == 8
                && HuntingFieldGear.TrapKinds.Count == 8 && HuntingFieldGear.WireKinds.Count == 6,
                "Food, support, trap and wire categories retain the verified catalog.");
            Check((int)HuntingFieldItemKind.PoisonMeat == 1 && (int)HuntingFieldItemKind.NormalAlpha == 8,
                "Existing serialized field item IDs are preserved across the merge.");
            Check(HuntingFieldGear.NativeDamage(HuntingFieldItemKind.SparkAlpha, 90, 1) == 0
                && HuntingFieldGear.NativeDamage(HuntingFieldItemKind.SparkAlpha, 200, 1) == 40
                && HuntingFieldGear.NativeDamage(HuntingFieldItemKind.SparkAlpha, 200, 3) == 0,
                "Spark damage preserves native integer division and family resistance.");

            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var capture = input.GetComponent<HuntingRopeCapture>();
            var area = input.area;
            var originalGear = capture.FieldGear;
            var originals = area.Animals.ToArray();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float timeScale = Time.timeScale;
            var host = new GameObject("WireReplacementValidation") { hideFlags = HideFlags.DontSave };
            var gear = host.AddComponent<HuntingFieldGear>();
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false;
                foreach (var animal in originals) area.Unregister(animal);
                gear.Initialize(area, input.curvedWorld, clock);
                gear.SetStock(HuntingFieldItemKind.NormalAlpha, 3);
                Vector3 firstStart = default, firstEnd = default;
                var points = area.GetSpawnPoints(WildlifeHabitat.Land);
                for (int slot = 0; slot < 2; slot++)
                {
                    bool placed = false;
                    foreach (var start in points)
                    {
                        for (int axis = 0; axis < 12 && !placed; axis++)
                        {
                            float angle = axis * Mathf.PI / 6;
                            var aim = start + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle))
                                * gear.WireLength(HuntingFieldItemKind.NormalAlpha);
                            if (!gear.TryPreviewWire(HuntingFieldItemKind.NormalAlpha, start, aim, out var end)
                                || !gear.TryPlace(HuntingFieldItemKind.NormalAlpha, start, aim, out _)) continue;
                            if (slot == 0) { firstStart = start; firstEnd = end; }
                            placed = true;
                        }
                        if (placed) break;
                    }
                    Check(placed, "A safe wire lane is available for slot " + slot);
                }
                var center = (firstStart + firstEnd) * .5f;
                var direction = firstEnd - firstStart;
                var across = new Vector3(-direction.z, 0, direction.x).normalized;
                Check(!gear.IsWireStartOccupied(center), "The oldest wire can be replaced in its existing location.");
                Check(gear.BeginWireAttempt(HuntingFieldItemKind.NormalAlpha, out _) && gear.PlacedCount == 1
                    && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == 1
                    && !gear.BlocksMovement(center - across, center + across, .1f),
                    "Starting a third wire removes the oldest immediately without spending stock.");
                Check(!gear.TryPlace(HuntingFieldItemKind.NormalAlpha, firstStart, firstStart, out var invalid)
                    && invalid == HuntingFieldPlacementResult.WireTooShort && gear.PlacedCount == 1
                    && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == 1,
                    "An invalid or cancelled replacement does not restore the native discarded slot.");
                Check(gear.TryPlace(HuntingFieldItemKind.NormalAlpha, firstStart, firstEnd, out _)
                    && gear.PlacedCount == 2 && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == 0
                    && gear.IsWireStartOccupied(center),
                    "A valid same-location replacement consumes exactly one item and retains the new wire.");
                Check(!gear.BeginWireAttempt(HuntingFieldItemKind.NormalAlpha, out var empty)
                    && empty == HuntingFieldPlacementResult.NoStock && gear.PlacedCount == 2,
                    "An empty inventory cannot begin a replacement or erase an existing wire.");
                Debug.Log($"[Wildlife][FieldGear] PASS {checks} placement, catalog and replacement checks.");
                return checks;
            }
            finally
            {
                gear.ClearPlacedItems();
                UnityEngine.Object.DestroyImmediate(host);
                if (originalGear != null) originalGear.Initialize(area, input.curvedWorld, clock);
                foreach (var animal in originals) if (animal != null) area.Register(animal);
                clock.timeRunning = running; Time.timeScale = timeScale; EditorApplication.isPaused = paused;
            }
        }
    }
}
