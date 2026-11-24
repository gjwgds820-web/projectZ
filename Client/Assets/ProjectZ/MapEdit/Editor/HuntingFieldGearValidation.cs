using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingFieldGearValidation
    {
        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("ProjectZ/Wildlife/Validate Bait and Wires (Play Mode)")]
        public static void Run() => Validate();

        public static int Validate()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var area = spawner.area;
            var existingGear = (HuntingFieldGear)typeof(HuntingWildlifeArea).GetField("fieldGear", InstanceFields).GetValue(area);
            var originals = area.Animals.ToArray();
            bool paused = EditorApplication.isPaused, clockRunning = clock.timeRunning;
            float timeScale = Time.timeScale, hour = clock.hour;
            var host = new GameObject("Field Gear Validation");
            var gear = host.AddComponent<HuntingFieldGear>();
            var stepGear = typeof(HuntingFieldGear).GetMethod("Tick", InstanceFields);
            var surfaceField = typeof(HuntingWildlifeAgent).GetField("surfacePoint", InstanceFields);
            HuntingWildlifeAgent animal = null;
            int checks = 0;

            void Check(bool condition, string description)
            {
                if (!condition) throw new InvalidOperationException(description);
                checks++;
            }
            void Step(float seconds = .02f) => stepGear.Invoke(gear, new object[] { seconds });
            void RemoveAnimal()
            {
                if (animal != null) UnityEngine.Object.DestroyImmediate(animal.gameObject);
                animal = null;
            }
            HuntingCaptureTarget Spawn(Vector3 at)
            {
                RemoveAnimal();
                animal = HuntingRopeValidation.Create(spawner, at, WildlifeHabitat.Land, "Rabbit");
                surfaceField.SetValue(animal, at);
                return animal.GetComponent<HuntingCaptureTarget>();
            }
            void Place(HuntingFieldItemKind kind, Vector3 start, Vector3 end)
            {
                int before = gear.Remaining(kind);
                Check(gear.TryPlace(kind, start, end, out var result) && result == HuntingFieldPlacementResult.Placed,
                    $"Could not place {kind}: {result}");
                Check(gear.Remaining(kind) == before - 1, $"{kind} placement must spend exactly one item.");
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 12; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, dayNight: clock);
                var land = area.GetSpawnPoints(WildlifeHabitat.Land);
                var sea = area.GetSpawnPoints(WildlifeHabitat.Sea).First();
                var alpha = gear.WireLength(HuntingFieldItemKind.NormalAlpha);
                var beta = gear.WireLength(HuntingFieldItemKind.NormalBeta);
                Check(HuntingFieldGear.FoodKinds.Count == 4 && HuntingFieldGear.WireKinds.Count == 6,
                    "All four foods and six wires must be available.");
                Check(HuntingFieldGear.BaitKinds.Count == 8 && !HuntingFieldGear.IsWire(HuntingFieldItemKind.Decoy),
                    "The bait picker includes the four support tools without treating them as wires.");
                Check(Mathf.Abs(beta - 2 * alpha) < .001f && alpha > 0, "Beta wire maximum must be twice the alpha maximum.");

                var lane = FindLane(area, land, beta);
                int meatStock = gear.Remaining(HuntingFieldItemKind.Meat);
                int wireStock = gear.Remaining(HuntingFieldItemKind.NormalAlpha);
                Check(!gear.TryPlace(HuntingFieldItemKind.Meat, sea, sea, out var waterFood)
                    && waterFood == HuntingFieldPlacementResult.InvalidSurface && gear.Remaining(HuntingFieldItemKind.Meat) == meatStock,
                    "Food placed on water must be rejected without spending an item.");
                Check(!gear.TryPlace(HuntingFieldItemKind.NormalAlpha, sea, sea + Vector3.right, out var waterWire)
                    && waterWire == HuntingFieldPlacementResult.InvalidSurface && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == wireStock,
                    "Wire placed on water must be rejected without spending an item.");
                Check(!gear.TryPlace(HuntingFieldItemKind.NormalAlpha, lane.origin, lane.origin + lane.direction * (alpha * .25f), out var shortWire)
                    && shortWire == HuntingFieldPlacementResult.WireTooShort && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == wireStock,
                    "A wire shorter than the native minimum scaled to .6 tiles must be rejected without spending an item.");
                Spawn(lane.origin);
                Check(!gear.TryPlace(HuntingFieldItemKind.NormalAlpha, lane.origin, lane.origin + lane.direction * alpha, out var occupiedWire)
                    && occupiedWire == HuntingFieldPlacementResult.Overlap && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == wireStock,
                    "A wire cannot start under a visible animal.");
                RemoveAnimal();

                var perpendicularToLane = new Vector3(lane.direction.z, 0, -lane.direction.x);
                bool BlocksAcross(float along)
                {
                    var center = lane.origin + lane.direction * along;
                    return SampleLand(area, center, out center)
                        && gear.BlocksMovement(center - perpendicularToLane * 1.4f, center + perpendicularToLane * 1.4f, .25f);
                }
                Spawn(lane.origin + lane.direction * (beta * .75f));
                Place(HuntingFieldItemKind.NormalBeta, lane.origin, lane.origin + lane.direction * beta);
                Check(BlocksAcross(beta * .25f) && !BlocksAcross(beta * .95f),
                    "A wire must stop before an animal and preserve its valid leading section.");
                RemoveAnimal();
                var secondLane = FindLane(area, land, beta, lane.origin);
                Place(HuntingFieldItemKind.NormalAlpha, secondLane.origin, secondLane.origin + secondLane.direction * alpha);
                int sparkStock = gear.Remaining(HuntingFieldItemKind.SparkAlpha);
                Check(!gear.TryPlace(HuntingFieldItemKind.SparkAlpha, lane.origin, lane.origin, out var failedReplacement)
                    && failedReplacement == HuntingFieldPlacementResult.WireTooShort && gear.PlacedCount == 2
                    && gear.Remaining(HuntingFieldItemKind.SparkAlpha) == sparkStock && BlocksAcross(beta * .25f),
                    "A failed third placement must preserve both wires and their stock.");
                Place(HuntingFieldItemKind.SparkAlpha, lane.origin, lane.origin + lane.direction * alpha);
                Check(gear.PlacedCount == 2 && !BlocksAcross(beta * .25f), "A third valid wire replaces the oldest active slot.");
                Step(11f);

                Place(HuntingFieldItemKind.Meat, lane.origin, lane.origin);
                Check(!gear.TryPlace(HuntingFieldItemKind.Meat, lane.origin, lane.origin, out var overlap)
                    && overlap == HuntingFieldPlacementResult.Overlap && gear.Remaining(HuntingFieldItemKind.Meat) == meatStock - 1,
                    "Overlapping food must not spend stock.");
                Spawn(lane.origin);
                animal.ApplyFieldHold(1);
                Step();
                Check(gear.PlacedCount == 1 && !animal.IsFieldLured, "An immobilized animal must neither eat nor be lured.");
                Spawn(lane.origin);
                Step();
                Check(gear.PlacedCount == 0 && !animal.IsFieldPoisoned && !animal.IsFieldStunned,
                    "Ordinary food must be consumed only when an eligible animal reaches it.");

                var fartherFood = lane.fartherFood;
                Spawn(lane.origin);
                Place(HuntingFieldItemKind.Meat, fartherFood, fartherFood);
                Step();
                Check(!animal.IsFieldLured, "Ordinary meat must not attract beyond its range.");
                Step(60);
                Check(gear.PlacedCount == 0, "Discarded food must expire.");
                Place(HuntingFieldItemKind.LargeMeat, fartherFood, fartherFood);
                for (int second = 0; second < 8 && !animal.IsFieldLured; second++) Step(1.02f);
                Check(animal.IsFieldLured && !animal.IsCaptureAttemptActive, "Large meat must attract from farther away.");
                surfaceField.SetValue(animal, fartherFood);
                Step();
                Check(gear.PlacedCount == 0 && !animal.IsFieldPoisoned, "Large meat is consumed without a negative effect.");

                var poisonTarget = Spawn(lane.origin);
                float beforePoison = poisonTarget.Hp;
                Place(HuntingFieldItemKind.PoisonMeat, lane.origin, lane.origin);
                Step();
                HuntingRopeValidation.Step(animal, 7.1f);
                Check(gear.PlacedCount == 0 && animal.IsFieldPoisoned && Mathf.Abs(poisonTarget.Hp - beforePoison + 2.7f) < .01f,
                    "Eaten poison meat must deal its first HP-scaled damage after startup and one tick interval.");
                Spawn(lane.origin);
                Place(HuntingFieldItemKind.ParalysisMeat, lane.origin, lane.origin);
                Step();
                Check(gear.PlacedCount == 0 && animal.IsFieldStunned, "Eaten paralysis meat must stun the animal.");
                RemoveAnimal();

                foreach (var kind in HuntingFieldGear.WireKinds)
                {
                    float length = gear.WireLength(kind);
                    var center = lane.origin + lane.direction * (length * .5f);
                    var perpendicular = new Vector3(lane.direction.z, 0, -lane.direction.x);
                    area.TrySampleSurface(center - perpendicular * 1.4f, out var from, out _);
                    area.TrySampleSurface(center + perpendicular * 1.4f, out var to, out _);
                    Place(kind, lane.origin, lane.origin + lane.direction * length);
                    bool normal = kind == HuntingFieldItemKind.NormalAlpha || kind == HuntingFieldItemKind.NormalBeta;
                    Check(gear.BlocksMovement(from, to, .25f) == normal, $"Only normal wires should block movement: {kind}.");
                    if (normal)
                    {
                        Check(!gear.BlocksMovement(from + Vector3.up, to + Vector3.up, .25f),
                            "Wire should not block a different vertical level.");
                    }
                    else
                    {
                        var target = Spawn(from);
                        float hp = target.Hp;
                        Step();
                        surfaceField.SetValue(animal, to);
                        Step();
                        if (kind == HuntingFieldItemKind.MagnetAlpha || kind == HuntingFieldItemKind.MagnetBeta)
                        {
                            Check(animal.IsFieldHeld && target.Hp == hp, "Sweeping across a magnet wire must hold without damage.");
                            HuntingRopeValidation.Step(animal, 26.9f);
                            Check(animal.IsFieldHeld, "A susceptible animal should still be held just before 27 seconds.");
                            HuntingRopeValidation.Step(animal, .2f);
                            Check(!animal.IsFieldHeld, "Both magnet variants must finish the hold after 27 seconds.");
                        }
                        else
                        {
                            float damage = hp * .2f;
                            Check(Mathf.Abs(hp - target.Hp - damage) < .001f, "Both spark variants should damage the susceptible rabbit by 20%.");
                            surfaceField.SetValue(animal, from);
                            Step();
                            Check(Mathf.Abs(hp - target.Hp - damage) < .001f, "A spark wire must not hit the same animal twice.");
                        }
                        RemoveAnimal();
                    }
                    Step(9f);
                    Check(gear.PlacedCount == 1, "A wire must remain active for roughly ten seconds.");
                    Step(1.02f);
                    Check(gear.PlacedCount == 0 && !gear.BlocksMovement(from, to, .25f), "Wire expiry must release the ground.");
                }

                int remaining = gear.Remaining(HuntingFieldItemKind.ParalysisMeat);
                for (int i = 0; i < remaining; i++)
                {
                    Place(HuntingFieldItemKind.ParalysisMeat, lane.origin, lane.origin);
                    Step(60);
                }
                Check(!gear.TryPlace(HuntingFieldItemKind.ParalysisMeat, lane.origin, lane.origin, out var empty)
                    && empty == HuntingFieldPlacementResult.NoStock && gear.PlacedCount == 0,
                    "An empty stock cannot spawn more food.");

                var animalPoint = lane.origin + lane.direction * .65f;
                Spawn(animalPoint);
                Place(HuntingFieldItemKind.DecoyEv, lane.origin, lane.origin);
                var marker = host.GetComponentsInChildren<LineRenderer>().First(line => line.gameObject.name == "Moving Decoy EV");
                var startTip = marker.GetPosition(0);
                Step(.55f);
                Check(gear.PlacedCount == 1 && animal.IsFieldLured && Vector3.Distance(startTip, marker.GetPosition(0)) > .1f,
                    "A moving decoy changes location and lures an eligible animal without being eaten.");
                Step(35f);
                Check(gear.PlacedCount == 0, "A decoy expires after its field lifetime.");

                int lampStock = gear.Remaining(HuntingFieldItemKind.YellowLight);
                Check(!gear.TryPlace(HuntingFieldItemKind.YellowLight, lane.origin, lane.origin, out var tooBright)
                    && tooBright == HuntingFieldPlacementResult.NightOnly && gear.Remaining(HuntingFieldItemKind.YellowLight) == lampStock,
                    "A lamp cannot deploy in daylight or spend an item.");
                clock.hour = 22;
                Spawn(animalPoint);
                Check(animal.IsSleeping, "The night-lure fixture must start asleep.");
                Place(HuntingFieldItemKind.BlueLight, lane.origin, lane.origin);
                Step(.55f);
                Check(animal.IsSleeping && !animal.IsFieldLured, "The blue lamp does not wake the yellow lamp's target class.");
                Place(HuntingFieldItemKind.YellowLight, lane.origin, lane.origin);
                for (int attempt = 0; attempt < 12 && !animal.IsFieldLured; attempt++) Step(.55f);
                Check(gear.PlacedCount == 1 && animal.IsFieldLured && !animal.IsSleeping,
                    "The matching lamp replaces the previous lamp and wakes a nearby night follower.");
                Step(82f);
                HuntingRopeValidation.Step(animal, 1.1f);
                Check(gear.PlacedCount == 0 && !animal.IsFieldLured && animal.IsSleeping,
                    "An expired lamp lets night followers return to their usual sleep.");
                Debug.Log($"[Wildlife][FieldGear] PASS {checks} checks");
                return checks;
            }
            finally
            {
                RemoveAnimal();
                UnityEngine.Object.DestroyImmediate(host);
                if (existingGear != null) area.RegisterFieldGear(existingGear);
                foreach (var original in originals) if (original != null) area.Register(original);
                clock.hour = hour; clock.timeRunning = clockRunning; clock.ApplyLighting();
                Time.timeScale = timeScale; EditorApplication.isPaused = paused;
            }
        }

        static (Vector3 origin, Vector3 direction, Vector3 fartherFood) FindLane(HuntingWildlifeArea area,
            System.Collections.Generic.IReadOnlyList<Vector3> points, float length, Vector3? separateFrom = null)
        {
            foreach (var origin in points)
            {
                if (separateFrom.HasValue &&
                    HuntingWildlifeArea.HorizontalDistanceSquared(origin, separateFrom.Value) <= 4 * length * length) continue;
                for (int axis = 0; axis < 6; axis++)
                {
                    var direction = Quaternion.Euler(0, axis * 60, 0) * Vector3.right;
                    if (!SampleLand(area, origin + direction * length, out var end) || !area.IsSegmentSafe(origin, end)) continue;
                    bool landLane = true;
                    for (float travel = .25f; travel < length; travel += .25f)
                        if (!area.IsPointSafe(origin + direction * travel, WildlifeHabitat.Land)) { landLane = false; break; }
                    if (!landLane) continue;
                    var perpendicular = new Vector3(direction.z, 0, -direction.x);
                    bool CanCross(float travel)
                    {
                        var center = origin + direction * travel;
                        return SampleLand(area, center - perpendicular * 1.4f, out var from)
                            && SampleLand(area, center + perpendicular * 1.4f, out var to)
                            && area.IsSegmentSafe(from, to);
                    }
                    if (!CanCross(length * .25f) || !CanCross(length * .5f)) continue;
                    foreach (var food in points)
                    {
                        float distance = (food - origin).sqrMagnitude;
                        if (distance > 49 && distance < 100 && area.IsSegmentSafe(origin, food))
                            return (origin, direction, food);
                    }
                }
            }
            throw new InvalidOperationException("No land lane found for testing both wire lengths.");
        }

        static bool SampleLand(HuntingWildlifeArea area, Vector3 point, out Vector3 surface)
            => area.TrySampleSurface(point, out surface, out var habitat) && habitat == WildlifeHabitat.Land;
    }
}
