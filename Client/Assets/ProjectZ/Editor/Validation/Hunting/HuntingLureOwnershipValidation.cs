using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Production locomotion and owner restoration, against the110 independent
    // native ownership traces. Controller pulses/probability have separate suites.
    public static class HuntingLureOwnershipValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static object Call(object value, string name, params object[] args)
            => value.GetType().GetMethods(Private).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(value, args);
        static T Get<T>(object value, string name) => (T)value.GetType().GetField(name, Private).GetValue(value);
        static void Put(object value, string name, object data) => value.GetType().GetField(name, Private).SetValue(value, data);
        static bool Flag(HuntingWildlifeAgent actor, bool light) => (bool)Call(actor, "IsSupportLure", light);
        static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        static NdsHuntingRandom DecisionRandom(out NdsHuntingRandom expected)
        {
            for (int seed = 1; seed < 10000; seed++)
            {
                var test = new NdsHuntingRandom(seed);
                if (!NdsRoamingRules.SelectDestination(test.NextScaled(32767))) continue;
                test.NextScaled(32767); expected = test; return new NdsHuntingRandom(seed);
            }
            throw new InvalidOperationException("No native idle decision seed.");
        }
        [MenuItem("Tools/Project Z/Wildlife/Validate Lure Ownership (Play Mode)")]
        public static void Run() => Validate();
        public static int Validate()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play and start a hunt first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (spawner == null || input == null || clock == null) throw new InvalidOperationException("A hunting scene is required.");
            var area = spawner.area; var originals = area.Animals.ToArray();
            var capture = input.GetComponent<HuntingRopeCapture>(); var originalGear = capture.FieldGear;
            bool paused = EditorApplication.isPaused, running = clock.timeRunning; float scale = Time.timeScale;
            var host = new GameObject("NativeLureOwnershipValidation") { hideFlags = HideFlags.DontSave };
            var gear = host.AddComponent<HuntingFieldGear>();
            HuntingWildlifeAgent actor = null; int checks = 0;
            Vector3 start = default, destination = default, food = default;
            void Check(bool ok, string why) { checks++; if (!ok) throw new InvalidOperationException("Lure ownership: " + why); }
            void Fresh()
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                actor = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                Call(actor, "SetNativeRandom", new NdsHuntingRandom(173));
                actor.GetComponent<HuntingCaptureTarget>().captureStage = NdsCaptureStage.Champion;
                Put(actor, "wantsHuntingFood", true); Put(actor, "fullness", 0);
            }
            bool Attach(bool light) => (bool)Call(actor, "ApplySupportLure", light ? start : destination, 1f, light);
            try
            {
                EditorApplication.isPaused = true; clock.timeRunning = false; Time.timeScale = 1;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, input.curvedWorld, clock);
                float unit = (float)Call(gear, "WorldDistance", 1f);
                bool found = false;
                foreach (var point in area.GetSpawnPoints(WildlifeHabitat.Land))
                {
                    foreach (var direction in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                    {
                        if (!area.TrySampleSurface(point + direction * (64 * unit), out var end, out _) || !area.IsSegmentSafe(point, end)) continue;
                        if (!area.TrySampleSurface(point - direction * (32 * unit), out var opposite, out _) || !area.IsSegmentSafe(point, opposite)) continue;
                        var path = new List<Vector3>();
                        if (!area.TryCreateRouteTo(point, end, path)) continue;
                        start = point; destination = end; food = opposite; found = true; break;
                    }
                    if (found) break;
                }
                Check(found, "actual map has a navigable64px decoy corridor and separate food approach");
                foreach (bool lightFirst in new[] { false, true })
                {
                    Fresh(); Check(Attach(lightFirst) && Attach(!lightFirst), "both support handlers accept either attachment order");
                    Check(Flag(actor, true) && Flag(actor, false), "light and decoy flags coexist");
                    Call(actor, "ClearFieldLure"); Call(actor, "FollowHuntingFood", food, 1f);
                    Check(Get<bool>(actor, "followingFood") && Flag(actor, true) && Flag(actor, false), "food selection preserves both flags");
                    Check((int)Call(actor.GetComponent<HuntingCaptureTarget>(), "GetGearResistanceClass", 1) == 1, "light vulnerability persists while food owns the approach");
                    float before = FlatDistance(actor.SurfacePosition, destination);
                    for (int tick = 0; tick < 12; tick++) HuntingRopeValidation.Step(actor, 1f / 60);
                    Check(FlatDistance(actor.SurfacePosition, destination) < before - .001f, "real navigation advances toward the decoy instead of the food goal");
                    Check(FlatDistance(Get<Vector3>(actor, "lurePoint"), destination) < unit / 128,
                        "movement prefix uses the decoy's current source coordinates");
                    Check(Get<bool>(actor, "followingFood") && Flag(actor, true), "decoy motion does not clear food pointer or light flag");
                    Call(actor, "SetNativeEating", true); Call(actor, "SetNativeDecoySource", destination, false);
                    Vector3 eatingPosition = actor.SurfacePosition;
                    for (int tick = 0; tick < 4; tick++) HuntingRopeValidation.Step(actor, 1f / 60);
                    Check(Flag(actor, false) && FlatDistance(actor.SurfacePosition, eatingPosition) < .00001f,
                        "ended decoy flag waits while native eating suppresses the movement prefix");
                    Call(actor, "SetNativeEating", false);
                    HuntingRopeValidation.Step(actor, 1f / 60);
                    Check(!Flag(actor, false) && Flag(actor, true), "next movement clears only the inactive decoy flag");
                    Check(FlatDistance(Get<Vector3>(actor, "lurePoint"), actor.SurfacePosition) < unit,
                        "inactive decoy sets the destination to self without teleporting");
                }
                foreach (bool fast in new[] { false, true })
                {
                    Fresh(); Check(Attach(true), "light attaches for arrival update ordering");
                    // Controlled native state2/3 at its saved goal. Advance the
                    // real actor, not the CompleteLightDestination helper.
                    Put(actor, "lurePoint", actor.SurfacePosition);
                    Put(actor, "roamingMode", fast ? NdsRoamingMode.FastWalk : NdsRoamingMode.Walk);
                    Put(actor, "lightFastDestination", fast);
                    Put(actor, "nativeMovementEnteredThisTick", false);
                    int before = actor.FatigueTicks;
                    HuntingRopeValidation.Step(actor, 1f / 60);
                    Check(actor.FatigueTicks == before + (fast ? 1 : 0),
                        "arrival executes new idle(+1) or light-rest(paused) update, not old locomotion fatigue");
                    Check(fast ? Get<int>(actor, "lightRestTicks") == 0 : Get<int>(actor, "lightRestTicks") >= 180,
                        "walk arrival enters full-duration19; fast arrival enters idle1");
                }
                foreach (bool outside in new[] { false, true })
                {
                    Fresh(); Check(Attach(true), "light attaches before idle expiry test");
                    Vector3 oldGoal = Get<Vector3>(actor, "lurePoint");
                    Call(actor, "ClearFieldLure");
                    if (outside) Put(actor, "supportLightSource", start + Vector3.right * (129 * unit));
                    else Call(actor, "SetNativeLightSourceActive", false);
                    var random = DecisionRandom(out var expected); Call(actor, "SetNativeRandom", random);
                    Check((bool)Call(actor, "ChooseRoamingState", 1f / 60), "expired/out-of-range light keeps a native movement state");
                    Check(!Flag(actor, true) && FlatDistance(Get<Vector3>(actor, "roamingDestination"), oldGoal) < .00001f,
                        "expiry/outside clears only light and retains the previous destination");
                    Check(random.NextRaw(178) == expected.NextRaw(178) && random.NextRaw(179) == expected.NextRaw(179),
                        "expiry/outside consumes only the idle gate and mode draw, without new coordinate draws");
                }
                Debug.Log("[Wildlife][LureOwnership] PASS " + checks + " production owner/route assertions.");
                return checks;
            }
            finally
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                gear.ClearPlacedItems(); UnityEngine.Object.DestroyImmediate(host);
                foreach (var original in originals) if (original != null) area.Register(original);
                if (originalGear != null) originalGear.Initialize(area, input.curvedWorld, clock);
                clock.timeRunning = running; Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
