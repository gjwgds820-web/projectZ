using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingWildlifeNavigationValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly MethodInfo Start = typeof(HuntingWildlifeAgent).GetMethod("Start", Private);
        static readonly MethodInfo Tick = typeof(HuntingWildlifeAgent).GetMethod("Tick", Private);
        static void Set(HuntingWildlifeAgent a, string field, object value)
            => typeof(HuntingWildlifeAgent).GetField(field, Private).SetValue(a, value);
        static Vector3 Surface(HuntingWildlifeAgent a)
            => (Vector3)typeof(HuntingWildlifeAgent).GetField("surfacePoint", Private).GetValue(a);
        static void Require(bool ok, string message)
        { if (!ok) throw new InvalidOperationException("[Navigation validation] " + message); }

        [MenuItem("Tools/Project Z/Wildlife/Validate Animal Avoidance (Play Mode)")]
        public static void ValidatePlay() => Debug.Log(Validate());

        public static string Validate()
        {
            Require(EditorApplication.isPlaying, "Enter Play mode first.");
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            Require(area != null && clock != null, "Expected the hunting area and clock.");
            var originals = area.Animals.ToArray();
            var probes = new List<HuntingWildlifeAgent>();
            var results = new List<string>();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float hour = clock.hour, originalTimeScale = Time.timeScale;

            HuntingWildlifeAgent Create(Vector3 point, string label)
            {
                var go = new GameObject("NavigationValidation_" + label);
                go.SetActive(false); go.hideFlags = HideFlags.DontSave; go.transform.position = point;
                var a = go.AddComponent<HuntingWildlifeAgent>();
                // Mirror production: Target requires an existing Agent and supplies native flee/stage values.
                var target = go.AddComponent<HuntingCaptureTarget>();
                target.fleeMultiplier = 2;
                a.area = area; a.dayNightCycle = clock; a.habitat = WildlifeHabitat.Land;
                a.bodyRadius = .65f; a.moveSpeed = 1.1f; a.randomSeed = 100 + probes.Count;
                go.SetActive(true); Start.Invoke(a, null); probes.Add(a);
                return a;
            }
            void Clear()
            {
                foreach (var a in probes) if (a != null) UnityEngine.Object.DestroyImmediate(a.gameObject);
                probes.Clear(); clock.hour = 12;
            }
            void Escape(HuntingWildlifeAgent a, WildlifeRefuge refuge)
            {
                // Seed a stale path as if both animals planned before the other arrived.
                var path = new List<Vector3>();
                Require(area.TryCreateRefugeRoute(Surface(a), refuge, path), "Static fixture route missing: " + refuge.id);
                var actual = (List<Vector3>)typeof(HuntingWildlifeAgent).GetField("route", Private).GetValue(a);
                actual.Clear(); actual.AddRange(path);
                Set(a, "currentRefuge", refuge); Set(a, "seekingRefuge", true);
                Set(a, "<IsCaptureAttemptActive>k__BackingField", true);
                Set(a, "waypoint", 0); Set(a, "wait", 0f); Set(a, "tripSpeed", a.moveSpeed * a.FleeSpeedMultiplier);
            }
            void Run(string label, HuntingWildlifeAgent[] moving, int ticks = 1200, bool allowInitialOverlap = false)
            {
                float previousSeparation = probes.Count == 2
                    ? HuntingWildlifeArea.HorizontalDistanceSquared(Surface(probes[0]), Surface(probes[1])) : 0;
                int steps = 0;
                for (; steps < ticks && moving.Any(a => !a.IsHidden); steps++)
                {
                    foreach (var a in moving)
                    {
                        if (a.IsHidden) continue;
                        var before = Surface(a);
                        int priorWaypoint = (int)typeof(HuntingWildlifeAgent).GetField("waypoint", Private).GetValue(a);
                        var priorRoute = ((List<Vector3>)typeof(HuntingWildlifeAgent).GetField("route", Private).GetValue(a)).ToArray();
                        Tick.Invoke(a, new object[] { .05f });
                        var after = Surface(a);
                        // Native hiding relocates only after visibility and collisions are disabled.
                        // The visible portion must still obey the exact path and speed budget.
                        var visibleEnd = a.IsHidden ? a.LastHideEntryPoint : after;
                        if (a.IsHidden)
                            Require(a.GetComponentsInChildren<Renderer>(true).All(r => r.forceRenderingOff)
                                && a.GetComponentsInChildren<Collider>(true).All(c => !c.enabled)
                                && area.TrySampleSurface(after, out _, out _),
                                label + ": hidden relocation exposed a renderer/collider or chose invalid ground.");
                        Require(area.IsSegmentSafe(before, visibleEnd), label + ": crossed a tree, rock, hole or cliff. "
                            + a.name + " step=" + steps + " from=" + before.ToString("F5") + " to=" + after.ToString("F5")
                            + " hidden=" + a.IsHidden + " yielding=" + a.IsYielding + " waypoint=" + priorWaypoint
                            + " route=" + string.Join("; ", priorRoute.Skip(priorWaypoint).Take(4).Select(p => p.ToString("F5"))));
                        Require(Mathf.Sqrt(HuntingWildlifeArea.HorizontalDistanceSquared(before, visibleEnd)) <= a.moveSpeed * a.FleeSpeedMultiplier * .05f + .02f,
                            label + ": teleported during recovery.");
                    }
                    if (probes.Count == 2 && probes.All(a => !a.IsHidden))
                    {
                        float d = HuntingWildlifeArea.HorizontalDistanceSquared(Surface(probes[0]), Surface(probes[1]));
                        float clearance = probes[0].bodyRadius + probes[1].bodyRadius + .12f;
                        Require(d >= clearance * clearance - .002f || (allowInitialOverlap && d >= previousSeparation - .0001f),
                            label + ": body clearance decreased into overlap.");
                        if (d >= clearance * clearance) allowInitialOverlap = false;
                        previousSeparation = d;
                    }
                }
                Require(moving.All(a => a.IsHidden), label + ": remained stuck after " + (ticks * .05f) + "s; "
                    + string.Join("; ", moving.Select(a => a.name + " at " + Surface(a) + ", remaining=" + a.RemainingWaypoints)));
                results.Add("PASS " + label + " (" + (steps * .05f).ToString("F2") + " simulated seconds)");
            }
            try
            {
                EditorApplication.isPaused = true; clock.timeRunning = false; clock.hour = 12; Time.timeScale = 1;
                foreach (var a in originals) area.Unregister(a);
                // Exact Forest_Upper_Edge regression: the long shortcut used to pass
                // .2m sampling even though a .11m subsegment clipped an excluded hex.
                var cornerFrom = new Vector3(-28.87258f, .86603f, 10.43352f);
                var cornerStep = new Vector3(-28.97655f, .86603f, 10.39762f);
                var cornerGoal = new Vector3(-31.5f, .86603f, 9.52628f);
                Require(area.TrySampleSurface(cornerFrom, out _, out _) && area.TrySampleSurface(cornerGoal, out _, out _),
                    "Forest corner regression endpoints changed; update the HuntingGround fixture.");
                Require(!area.IsSegmentSafe(cornerFrom, cornerStep) && !area.IsSegmentSafe(cornerFrom, cornerGoal)
                    && !area.IsSegmentSafe(cornerGoal, cornerFrom),
                    "Excluded forest hex corner must reject both short and long shortcuts in either direction.");
                results.Add("PASS Excluded forest hex corner: short/long/reverse segments rejected");
                var land = area.GetSpawnPoints(WildlifeHabitat.Land);
                Vector3 left = default, right = default, center = default;
                bool found = false;
                foreach (var p in land.OrderBy(p => p.sqrMagnitude))
                {
                    if (!area.TryGetNearest(p - Vector3.right * 6, WildlifeHabitat.Land, out left)
                        || !area.TryGetNearest(p + Vector3.right * 6, WildlifeHabitat.Land, out right)
                        || !area.IsSegmentSafe(left, right) || Vector3.Distance(left, right) < 10) continue;
                    center = p; found = true; break;
                }
                Require(found, "No clear land fixture corridor.");

                var first = Create(left, "HeadOnA"); var second = Create(right, "HeadOnB");
                Escape(first, new WildlifeRefuge("TestRight", WildlifeRefugeKind.Forest, Surface(second), 1));
                Escape(second, new WildlifeRefuge("TestLeft", WildlifeRefugeKind.Forest, Surface(first), 1));
                Run("Head-on fleeing pair", new[] { first, second });
                Require(first.NavigationRecoveryCount + second.NavigationRecoveryCount > 0, "Head-on fixture did not exercise recovery."); Clear();

                first = Create(left, "LargeBody"); second = Create(right, "SmallBody");
                first.bodyRadius = 1.1f; second.bodyRadius = .55f;
                Escape(first, new WildlifeRefuge("LargeRight", WildlifeRefugeKind.Forest, Surface(second), 1));
                Escape(second, new WildlifeRefuge("SmallLeft", WildlifeRefugeKind.Forest, Surface(first), 1));
                Run("Different body sizes pass safely", new[] { first, second }); Clear();

                first = Create(left, "SleeperDetour"); second = Create(center, "SleepingBlocker");
                var fatigue = (NdsWildlifeFatigue)typeof(HuntingWildlifeAgent).GetField("fatigue", Private).GetValue(second);
                fatigue.Advance((fatigue.Maximum + 1) / 60d, NdsFatigueActivity.Idle, false, () => 19);
                Tick.Invoke(second, new object[] { 0f });
                Require(second.IsSleeping, "Blocker did not enter fatigue-driven rest.");
                var blockerPosition = Surface(second);
                Escape(first, new WildlifeRefuge("PastSleeper", WildlifeRefugeKind.Forest, right, 1));
                Run("Detour around sleeping animal", new[] { first });
                Require(Surface(second) == blockerPosition, "Recovery moved a sleeping animal."); Clear();

                first = Create(left, "OccupiedGoal"); second = Create(right, "IdleAtGoal");
                Set(second, "wait", 120f);
                Escape(first, new WildlifeRefuge("OccupiedHidePoint", WildlifeRefugeKind.Forest, Surface(second), 1));
                // The idle blocker is ticked so it can complete a requested yield, but need not hide.
                int goalTicks = 0;
                for (; goalTicks < 1200 && !first.IsHidden; goalTicks++)
                {
                    var a0 = Surface(first); var b0 = Surface(second);
                    Tick.Invoke(first, new object[] { .05f }); Tick.Invoke(second, new object[] { .05f });
                    Require(area.IsSegmentSafe(a0, first.IsHidden ? first.LastHideEntryPoint : Surface(first)) && area.IsSegmentSafe(b0, second.IsHidden ? second.LastHideEntryPoint : Surface(second)), "Yield crossed static obstacles.");
                    if (!first.IsHidden) Require(HuntingWildlifeArea.HorizontalDistanceSquared(Surface(first), Surface(second)) >= 1.42f * 1.42f - .002f,
                        "Yield entered the other animal's body.");
                }
                Require(first.IsHidden && second.DistanceTravelled > 1, "Idle animal did not yield an occupied HidePoint.");
                results.Add("PASS Idle animal yields occupied HidePoint (" + (goalTicks * .05f).ToString("F2") + "s)"); Clear();

                foreach (var refuge in area.Refuges.Where(z => z.kind == WildlifeRefugeKind.Forest))
                {
                    var path = new List<Vector3>();
                    var starts = land.Where(p => Vector3.Distance(p, refuge.entrance) >= 3 && Vector3.Distance(p, refuge.entrance) < 10)
                        .OrderBy(p => Vector3.Distance(p, refuge.entrance))
                        .Where(p => area.TryCreateRefugeRoute(p, refuge, path)).Take(40).ToArray();
                    Require(starts.Length > 1, "No starts near " + refuge.id);
                    var secondStart = starts.First(p => HuntingWildlifeArea.HorizontalDistanceSquared(p, starts[0]) >= 9);
                    first = Create(starts[0], "ForestA"); second = Create(secondStart, "ForestB");
                    Escape(first, refuge); Escape(second, refuge);
                    Run("Shared forest entrance: " + refuge.id, new[] { first, second }, 1600); Clear();
                }

                first = Create(center, "OverlapA"); second = Create(center, "OverlapB");
                Escape(first, new WildlifeRefuge("OverlapLeft", WildlifeRefugeKind.Forest, left, 1));
                Escape(second, new WildlifeRefuge("OverlapRight", WildlifeRefugeKind.Forest, right, 1));
                Run("Already overlapping animals separate", new[] { first, second }, 1200, true); Clear();
                string report = "[Wildlife][Navigation] " + string.Join("\n", results);
                string reportPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
                    "../../Document/Validation/HuntingNavigation_Unity_Validation.txt"));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(reportPath));
                System.IO.File.WriteAllText(reportPath, DateTime.UtcNow.ToString("O") + " | Unity " + Application.unityVersion
                    + " | " + area.gameObject.scene.path + "\n" + report + "\n");
                return report;
            }
            finally
            {
                Clear();
                foreach (var a in originals) if (a != null && a.isActiveAndEnabled) area.Register(a);
                clock.hour = hour; clock.timeRunning = running; Time.timeScale = originalTimeScale; EditorApplication.isPaused = paused;
            }
        }
    }
}
