using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class WildlifeRefugeValidation
    {
        static readonly MethodInfo Tick = typeof(HuntingWildlifeAgent).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo Start = typeof(HuntingWildlifeAgent).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
        static void Set(HuntingWildlifeAgent a, string name, object value)
            => typeof(HuntingWildlifeAgent).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(a, value);
        static void Step(HuntingWildlifeAgent a, float seconds) => Tick.Invoke(a, new object[] { seconds });
        static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("[Refuge validation] " + message); }

        [MenuItem("Tools/Project Z/Wildlife/Validate Exterior Sea and Refuges")]
        public static void ValidateNavigation()
        {
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            Require(area != null, "Open HuntingGround first.");
            area.Rebuild();
            Require(area.refugeRoot != null, "Editable refuge root is missing.");
            foreach (var zone in area.refugeRoot.GetComponentsInChildren<WildlifeRefugeZone>())
                Require(zone.TryResolve(out _), zone.name + ": " + zone.ValidationMessage);
            Require(area.ExteriorNodeCount > 0 && area.DeepSeaNodeCount > 0, "Exterior/deep sea is missing.");
            Require(area.Refuges.Any(z => z.kind == WildlifeRefugeKind.Cave), "Cave refuge is missing.");
            Require(area.Refuges.Any(z => z.kind == WildlifeRefugeKind.Forest), "Forest refuge is missing.");
            ValidateForestApproaches(area);
            var spawnPoints = area.GetSpawnPoints(WildlifeHabitat.Sea);
            Require(spawnPoints.All(p => !area.IsBeyondOriginalMap(p)), "Initial sea spawns moved off-map.");
            Require(area.TryGetNearest(new Vector3(area.OriginalMapBounds.max.x + 15, 0, 0), WildlifeHabitat.Sea, out var outside)
                && area.IsBeyondOriginalMap(outside), "No navigable surface beyond the original border.");
            var inside = spawnPoints.OrderBy(p => (p - outside).sqrMagnitude).First();
            var route = new List<Vector3>();
            Require(area.TryCreateRouteTo(inside, outside, route), "Original map cannot connect outward.");
            Require(area.TryCreateRouteTo(outside, inside, route), "Natural return route is unavailable.");
            int outwardRoutes = 0;
            for (int seed = 1; seed <= 40; seed++)
                if (area.TryCreateRoute(outside, new System.Random(seed), route) && area.IsBeyondOriginalMap(route[route.Count - 1])) outwardRoutes++;
            Require(outwardRoutes > 0, "Exterior wandering always forced animals back inward.");
            foreach (var zone in area.Refuges)
            {
                Require(area.IsPointSafe(zone.point, zone.kind == WildlifeRefugeKind.DeepSea ? WildlifeHabitat.Sea : WildlifeHabitat.Land), "Unsafe refuge: " + zone.id);
                Require(area.TryCreateRouteTo(Vector3.zero + Vector3.up * .87f, zone.point, route), "Unreachable refuge: " + zone.id);
            }
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var table = WildlifeTable.Parse(spawner.tableJson.text);
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            long minute = clock ? (long)Math.Floor(clock.TotalMinutes + 1e-8) : 0;
            for (int seed = 1; seed <= 10; seed++)
            {
                var plan = spawner.BuildPlan(table, new System.Random(seed), minute);
                Require(HuntingSeasonalSpawnValidation.MatchesPlan(spawner, minute, plan),
                    "Invalid seasonal roster, population or group size.");
                Require(plan.All(p => p.group.Habitat == p.animal.Habitat), "Initial spawn habitat disagrees with species.");
                Require(plan.All(p => !area.IsBeyondOriginalMap(p.position)), "Initial animal spawned outside the original map.");
            }
            Debug.Log("[Wildlife][Refuge][PASS] Exterior nodes=" + area.ExteriorNodeCount + "; deep-sea nodes=" + area.DeepSeaNodeCount
                + "; authored refuge zones=" + area.Refuges.Count + "; off-map wandering routes=" + outwardRoutes + "/40; 10 seeded seasonal spawn plans passed.");
        }

        static void ValidateForestApproaches(HuntingWildlifeArea area)
        {
            var treeRoot = area.map.transform.Find("Decorations/Trees_Pass01");
            Require(treeRoot != null, "The forest refuge layout needs its tree groups.");
            var trees = treeRoot.GetComponentsInChildren<Renderer>();
            var forests = area.Refuges.Where(z => z.kind == WildlifeRefugeKind.Forest).ToArray();
            foreach (var refuge in forests)
            {
                const float coverRadius = 4f;
                Require(area.IsSegmentSafe(refuge.entrance, refuge.point)
                    && area.IsSegmentSafe(refuge.point, refuge.exit), "A trunk or terrain blocks the forest approach: " + refuge.id);
                Require(trees.Count(tree => HuntingWildlifeArea.HorizontalDistanceSquared(tree.transform.position, refuge.point)
                    <= coverRadius * coverRadius) >= 2, "HidePoint needs nearby tree cover: " + refuge.id);
            }
            Debug.Log($"[Wildlife][Refuge][PASS] {forests.Length} forest approaches have clear entrance and exit segments and nearby trees.");
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Hiding and Return (Play Mode)")]
        public static void ValidatePlay()
        {
            Require(EditorApplication.isPlaying, "Enter Play mode first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var area = spawner.area;
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            float hour = clock.hour, timeScale = Time.timeScale;
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            GameObject probeObject = null, blockerObject = null;
            var liveAgents = area.Animals.ToArray();
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false; clock.hour = 12;
                foreach (var a in liveAgents) area.Unregister(a);
                foreach (var kind in new[] { WildlifeRefugeKind.Cave, WildlifeRefugeKind.Forest, WildlifeRefugeKind.DeepSea })
                {
                    Require(area.TryGetNearestRefuge(Vector3.zero, kind, out var refuge), "No " + kind + " refuge.");
                    var binding = spawner.catalog.Find("Rabbit");
                    probeObject = UnityEngine.Object.Instantiate(binding.prefab);
                    probeObject.SetActive(false); probeObject.name = "RefugeValidation_" + kind; probeObject.hideFlags = HideFlags.DontSave;
                    probeObject.transform.position = refuge.entrance;
                    var probe = probeObject.AddComponent<HuntingWildlifeAgent>();
                    probe.area = area; probe.dayNightCycle = clock; probe.habitat = kind == WildlifeRefugeKind.DeepSea ? WildlifeHabitat.Sea : WildlifeHabitat.Land;
                    probeObject.AddComponent<HuntingCaptureTarget>().captureStage = NdsCaptureStage.Champion;
                    probe.animator = probeObject.GetComponentInChildren<Animator>(); probe.animator.runtimeAnimatorController = binding.controller;
                    var collider = probeObject.AddComponent<BoxCollider>(); collider.isTrigger = true;
                    var disabledCollider = probeObject.AddComponent<SphereCollider>(); disabledCollider.enabled = false;
                    probeObject.SetActive(true); Start.Invoke(probe, null);
                    Set(probe, "wait", 120f);
                    Step(probe, 60);
                    Require(!probe.IsHidden && !probe.IsCaptureAttemptActive, "Unthreatened animal hid automatically.");
                    Require(probe.SeekRefuge(kind), "Could not seek " + kind);
                    Require(!probe.IsHidden, "Animal vanished before reaching HidePoint.");
                    for (int i = 0; i < 4500 && !probe.IsHidden; i++) Step(probe, 1f / 60f);
                    Require(probe.IsHidden && probe.DistanceTravelled > .8f, "Did not walk inside before hiding at " + kind);
                    Require(probe.GetComponentsInChildren<Renderer>(true).All(r => r.forceRenderingOff), "Hidden renderer remained visible.");
                    Require(!collider.enabled && !disabledCollider.enabled, "Hidden collider remained active.");
                    Vector3 hiddenDestination = probe.SurfacePosition;
                    int hiddenFatigue = probe.FatigueTicks;
                    float returnDelay = probe.HiddenSecondsRemaining;
                    Require(Mathf.Abs(returnDelay - 801f / 60f) < .001f, "The same species stage should have the same delay in every refuge.");
                    Step(probe, returnDelay - .05f); Require(probe.HiddenCheckCount == 0, "Return check occurred before the refuge deadline.");
                    Step(probe, 0); Require(probe.HiddenCheckCount == 0, "Paused time advanced the hidden timer.");
                    clock.hour = 21;
                    // End at the reveal boundary itself. Overshooting it must resume
                    // the remaining native updates, as the dedicated32-case fixture proves.
                    Step(probe, probe.HiddenSecondsRemaining);
                    Require(!probe.IsHidden && !probe.IsSleeping && probe.HiddenCheckCount == 1, "Clock change altered natural-fatigue return behavior.");
                    Require(probe.FatigueTicks == hiddenFatigue, "Hidden interval/reveal tick changed fatigue.");
                    Require(probe.GetComponentsInChildren<Renderer>(true).All(r => !r.forceRenderingOff), "Visibility did not restore.");
                    Require(collider.enabled && !disabledCollider.enabled, "Original collider flags did not restore.");
                    Require(HuntingWildlifeArea.HorizontalDistanceSquared(probe.SurfacePosition, hiddenDestination) < .000001f, "Return did not use the exact selected hidden destination.");
                    Step(probe, .05f);
                    Require(probe.FatigueTicks == hiddenFatigue + 3, "Three visible native updates did not resume idle fatigue exactly once.");
                    clock.hour = 12; Step(probe, 0);

                    // Explicit capture replaces automatic entry hiding.
                    Require(probe.SeekRefuge(kind), "Second refuge route failed.");
                    for (int i = 0; i < 4500 && !probe.IsHidden; i++) Step(probe, 1f / 60f);
                    Require(probe.IsHidden, "Capture-triggered hiding failed.");
                    blockerObject = new GameObject("RefugeValidation_Blocker"); blockerObject.SetActive(false);
                    blockerObject.transform.position = probe.transform.position;
                    var blocker = blockerObject.AddComponent<HuntingWildlifeAgent>(); blocker.area = area; blocker.bodyRadius = .2f;
                    blockerObject.SetActive(true);
                    Vector3 occupiedDestination = probe.SurfacePosition;
                    Step(probe, probe.HiddenSecondsRemaining + .05f);
                    Require(probe.IsHidden && probe.HiddenCheckCount == 1, "Returned into an occupied selected cell.");
                    Require((probe.SurfacePosition - occupiedDestination).sqrMagnitude < .000001f, "Occupied destination changed to another hex.");
                    UnityEngine.Object.DestroyImmediate(blockerObject); blockerObject = null;
                    Step(probe, probe.HiddenSecondsRemaining);
                    Require(!probe.IsHidden && probe.HiddenCheckCount == 2, "Did not retry after the exit became free.");
                    Require((probe.SurfacePosition - occupiedDestination).sqrMagnitude < .000001f, "Did not return to the same selected cell after it became free.");
                    Require(probe.SeekRefuge(kind), "Cleanup seek failed.");
                    for (int i = 0; i < 4500 && !probe.IsHidden; i++) Step(probe, 1f / 60f);
                    Require(probe.IsHidden, "Final cleanup probe did not hide.");
                    probe.enabled = false;
                    Require(!probe.IsHidden && collider.enabled, "Disabling a hidden agent left stale visibility/collision.");
                    UnityEngine.Object.DestroyImmediate(probeObject); probeObject = null;
                }
                Debug.Log("[Wildlife][Refuge][PASS] Cave/Forest/DeepSea: arrival hiding, capture-triggered entry, deterministic return deadlines, "
                    + "clock-independent timer, occupied destination, native selected-cell reappearance and visibility/collision cleanup passed.");
            }
            finally
            {
                if (blockerObject != null) UnityEngine.Object.DestroyImmediate(blockerObject);
                if (probeObject != null) UnityEngine.Object.DestroyImmediate(probeObject);
                foreach (var a in liveAgents) if (a != null && a.isActiveAndEnabled) area.Register(a);
                clock.hour = hour; clock.timeRunning = running; Time.timeScale = timeScale;
                EditorApplication.isPaused = paused;
            }
        }
    }
}
