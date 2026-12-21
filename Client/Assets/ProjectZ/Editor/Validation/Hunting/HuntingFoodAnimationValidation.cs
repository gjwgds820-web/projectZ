using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Isolated production FieldGear meal/Tick integration. This does not substitute
    // a simulated food handler for production code and does not alter scene assets.
    public static class HuntingFoodAnimationValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags All = Private | BindingFlags.Public;
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Food Animation (Play Mode)")]
        public static void Run() => Validate();
        public static int Validate()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play and start a hunt first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (spawner == null || input == null || clock == null || spawner.area == null)
                throw new InvalidOperationException("A running hunting scene is required.");
            var area = spawner.area;
            var originals = area.Animals.ToArray();
            var capture = input.GetComponent<HuntingRopeCapture>();
            var originalGear = capture.FieldGear;
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float scale = Time.timeScale;
            var host = new GameObject("NativeFoodAnimationValidation") { hideFlags = HideFlags.DontSave };
            var gear = host.AddComponent<HuntingFieldGear>();
            HuntingWildlifeAgent actor = null;
            HuntingCaptureTarget target = null;
            var agentType = typeof(HuntingWildlifeAgent);
            var itemType = typeof(HuntingFieldGear).GetNestedType("PlacedItem", BindingFlags.NonPublic);
            var items = (IList)typeof(HuntingFieldGear).GetField("items", Private).GetValue(gear);
            var apply = typeof(HuntingFieldGear).GetMethod("ApplyItem", Private);
            var ownerField = typeof(HuntingCaptureTarget).GetField("owner", Private);
            object item = null;
            int checks = 0;
            void Check(bool condition, string message)
            {
                checks++;
                if (!condition) throw new InvalidOperationException("Food animation: " + message);
            }
            void SetAgent(string name, object value) => agentType.GetField(name, Private).SetValue(actor, value);
            void SetTarget(string name, int value) => typeof(HuntingCaptureTarget).GetProperty(name, All).SetValue(target, value);
            int Portions() => (int)itemType.GetField("foodPortions").GetValue(item);
            int Fullness() => (int)agentType.GetField("fullness", Private).GetValue(actor);
            int Meals() => ((IDictionary)itemType.GetField("meals").GetValue(item)).Count;
            bool Eating() => (bool)agentType.GetProperty("IsNativeEating", Private).GetValue(actor);
            void DestroyActor()
            {
                // The marked-state fixture supplies a source pointer only. It does
                // not register a live rope or mutate the real capture controller.
                if (target != null) ownerField.SetValue(target, null);
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                actor = null; target = null;
            }
            void Fresh(int first, int second, bool marked = false, bool hasBite = true, int portions = 16,
                NdsCaptureStage stage = NdsCaptureStage.Champion)
            {
                gear.ClearPlacedItems(); DestroyActor();
                var point = area.GetSpawnPoints(WildlifeHabitat.Land).First();
                actor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                target = actor.GetComponent<HuntingCaptureTarget>(); target.captureStage = stage;
                SetTarget("FoodFirstFrameTicks", marked ? 25 : first);
                SetTarget("FoodSecondFrameTicks", marked ? 31 : second);
                SetTarget("FoodFrameCount", 2);
                SetTarget("MarkedFoodFirstFrameTicks", first);
                SetTarget("MarkedFoodSecondFrameTicks", second);
                SetTarget("MarkedFoodFrameCount", hasBite ? 2 : 1);
                if (marked) ownerField.SetValue(target, capture);
                SetAgent("fullness", 0); SetAgent("wantsHuntingFood", true);
                float unit = (float)typeof(HuntingFieldGear).GetMethod("WorldDistance", Private).Invoke(gear, new object[] { 1f });
                item = Activator.CreateInstance(itemType, true);
                itemType.GetField("kind").SetValue(item, HuntingFieldItemKind.Meat);
                var food = actor.SurfacePosition + Vector3.right * (16 * unit);
                itemType.GetField("start").SetValue(item, food);
                itemType.GetField("end").SetValue(item, food);
                itemType.GetField("remaining").SetValue(item, float.PositiveInfinity);
                itemType.GetField("foodPortions").SetValue(item, portions);
                items.Add(item);
                Check(!(bool)apply.Invoke(gear, new[] { item }), "idle contact selects an approach without consuming the object");
                Check(Meals() == 0 && !Eating(), "first contact enters approach before eating");
                Check(!(bool)apply.Invoke(gear, new[] { item }), "the next arrival update retains the food object");
                Check(Meals() == 1 && Eating(), "arrival enters production meal state before sprite animation");
                typeof(HuntingFieldGear).GetMethod("TickNativeFoodAnimation", All).Invoke(gear, new object[] { actor });
                Check(Portions() == portions && Fullness() == 0, "no immediate contact bite");
            }
            void StepTicks(int count) { for (int i = 0; i < count; i++) gear.Tick(1f / 60); }
            void CheckCadence(int first, int second, bool marked)
            {
                Fresh(first, second, marked);
                int fatigueBefore = actor.FatigueTicks;
                // Fresh has already executed state5 entry update (tick1), including
                // its SDK advance. The actor consumes frame1 on tick first+1.
                int firstBite = first + 1;
                int last = firstBite + 2 * (first + second);
                for (int tick = 2; tick <= last; tick++)
                {
                    gear.Tick(1f / 60);
                    int expected = tick < firstBite ? 0 : 1 + (tick - firstBite) / (first + second);
                    Check(Portions() == 16 - expected, $"{first}/{second} marked={marked} portions at tick{tick}");
                    Check(Fullness() == expected, $"{first}/{second} marked={marked} fullness at tick{tick}");
                    Check(actor.FatigueTicks == fatigueBefore + expected, "partial bite adds one fatigue only at entry");
                }
                Check(Meals() == 1, "meal remains through repeated frame1 and frame0");
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, input.curvedWorld, clock);
                CheckCadence(25, 31, false); // entry-inclusive standard species:26,82,138
                CheckCadence(31, 31, false); // entry-inclusive Cockatrimon/Akatorimon:32,94,156
                CheckCadence(31, 37, true);  // entry-inclusive marked exceptions:32,100,168
                Fresh(31, 0, true, false); // GranKuwagamon marked sequence has frame0 only.
                StepTicks(300);
                Check(Portions() == 16 && Fullness() == 0 && Meals() == 1, "single-frame marked animation never bites");
                Check(actor.FatigueTicks == 0, "single-frame animation adds no eating fatigue");

                Fresh(25, 31);
                StepTicks(24); Check(Portions() == 16, "interruption fixture reaches pre-bite boundary");
                var interruptedMeal = ((IDictionary)itemType.GetField("meals").GetValue(item))[actor];
                var interruptedClock = (NdsFoodAnimationClock)interruptedMeal.GetType().GetField("animation").GetValue(interruptedMeal);
                long interruptedTicks = interruptedClock.ElapsedTicks;
                actor.enabled = false;
                StepTicks(1); Check(Meals() == 0 && Portions() == 16, "disabled actor cancels meal without bite");
                Check(interruptedClock.ElapsedTicks == interruptedTicks, "disabled cleanup does not advance the detached meal SDK clock");
                actor.enabled = true; area.Register(actor); SetAgent("wantsHuntingFood", true);
                apply.Invoke(gear, new[] { item });
                if (Meals() == 0) apply.Invoke(gear, new[] { item });
                Check(Meals() == 1, "reactivation approaches and then reacquires the meal");
                typeof(HuntingFieldGear).GetMethod("TickNativeFoodAnimation", All).Invoke(gear, new object[] { actor });
                StepTicks(24); Check(Portions() == 16, "reacquired meal starts a new frame0 duration");
                StepTicks(1); Check(Portions() == 15, "reacquired meal bites on entry-inclusive tick26 (25 following updates)");
                gear.ClearPlacedItems(); Check(!Eating() && gear.PlacedCount == 0, "clearing food ends eating state");

                Fresh(25, 31); StepTicks(24);
                DestroyActor(); StepTicks(1);
                Check(Meals() == 0 && Portions() == 16 && gear.PlacedCount == 1,
                    "destroyed actor releases its meal reference without consuming or deleting the food");

                Fresh(25, 31, portions: 4, stage: NdsCaptureStage.Mega);
                int fatigue = actor.FatigueTicks;
                StepTicks(25);
                Check(Portions() == 1 && Fullness() == 3 && actor.FatigueTicks == fatigue + 1,
                    "Mega partial bite consumes3 and adds one fatigue");
                StepTicks(55); Check(Portions() == 1, "final portion waits until next frame1 entry");
                StepTicks(1);
                Check(Portions() == 0 && Fullness() == 4 && actor.FatigueTicks == fatigue + 1,
                    "last portion adds fullness but no eating fatigue");
                Check(gear.PlacedCount == 0 && !Eating(), "last portion removes deployed food and exits eating");

                Fresh(25, 31, portions: 32, stage: NdsCaptureStage.Mega);
                SetAgent("fullness", 17);
                StepTicks(25);
                Check(Fullness() == 20 && Portions() == 29, "native bite can exceed maximum fullness without clamping");
                Check(Meals() == 0 && !Eating(), "maximum fullness terminates the meal");
                Debug.Log($"[Wildlife][NativeFoodAnimation] PASS {checks} actual FieldGear meal/Tick checks; native duration patterns, persistent bound state, interruption reset, partial/final portions.");
                return checks;
            }
            finally
            {
                gear.ClearPlacedItems(); DestroyActor();
                UnityEngine.Object.DestroyImmediate(host);
                if (originalGear != null) originalGear.Initialize(area, input.curvedWorld, clock);
                foreach (var original in originals) if (original != null) area.Register(original);
                clock.timeRunning = running; Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}