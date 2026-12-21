using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Production handler integration against the independent original state4/state5
    // traces. Full locomotion/common scheduling is checked by the separate actor suite.
    public static class HuntingFieldEventBoundaryValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags All = Private | BindingFlags.Public;
        static object Call(object subject, string method, params object[] args)
            => subject.GetType().GetMethods(Private).Single(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(subject, args);
        static T Get<T>(object subject, string field) => (T)subject.GetType().GetField(field, Private).GetValue(subject);
        static void Put(object subject, string field, object value) => subject.GetType().GetField(field, Private).SetValue(subject, value);
        [MenuItem("Tools/Project Z/Wildlife/Validate Field Event Boundaries (Play Mode)")]
        public static void Run() => Validate();
        public static int Validate()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play and start a hunt first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (spawner == null || input == null || clock == null) throw new InvalidOperationException("A hunting scene is required.");
            var area = spawner.area;
            var originals = area.Animals.ToArray();
            var capture = input.GetComponent<HuntingRopeCapture>();
            var originalGear = capture.FieldGear;
            var point = area.GetSpawnPoints(WildlifeHabitat.Land).First();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float scale = Time.timeScale;
            var host = new GameObject("NativeFieldEventBoundaryValidation") { hideFlags = HideFlags.DontSave };
            var gear = host.AddComponent<HuntingFieldGear>();
            var kit = new HuntingGunKit(100);
            HuntingWildlifeAgent actor = null, neighbor = null;
            HuntingCaptureTarget target = null;
            var itemType = typeof(HuntingFieldGear).GetNestedType("PlacedItem", BindingFlags.NonPublic);
            var items = Get<IList>(gear, "items");
            int checks = 0;
            void Check(bool ok, string why) { checks++; if (!ok) throw new InvalidOperationException("Field event boundary: " + why); }
            void Fresh()
            {
                gear.ClearPlacedItems();
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                if (neighbor != null) UnityEngine.Object.DestroyImmediate(neighbor.gameObject);
                neighbor = null;
                actor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                target = actor.GetComponent<HuntingCaptureTarget>();
                target.captureStage = NdsCaptureStage.Champion;
                target.maxHp = 90;
                target.gunResistanceClass = target.sleepResistanceClass = target.stunResistanceClass = 1;
                Call(actor, "SetNativeRandom", new NdsHuntingRandom(173));
            }
            void Dispatch(HuntingWildlifeAgent subject)
            {
                Call(subject, "TickGunFollowup", 1f / 60);
                Call(subject, "TickNativeParentCounters");
            }
            void Tick()
            {
                gear.Tick(1f / 60); Dispatch(actor);
                if (neighbor != null) Dispatch(neighbor);
            }
            object Item(HuntingFieldItemKind kind, Vector3 where, int portions = 16)
            {
                var item = Activator.CreateInstance(itemType, true);
                itemType.GetField("kind").SetValue(item, kind);
                itemType.GetField("start").SetValue(item, where); itemType.GetField("end").SetValue(item, where);
                itemType.GetField("remaining").SetValue(item, float.PositiveInfinity);
                itemType.GetField("foodPortions").SetValue(item, portions);
                return item;
            }
            int Portions(object meal) => (int)itemType.GetField("foodPortions").GetValue(meal);
            int Fullness(HuntingWildlifeAgent subject) => Get<int>(subject, "fullness");
            bool Eating(HuntingWildlifeAgent subject) => (bool)subject.GetType().GetProperty("IsNativeEating", Private).GetValue(subject);
            void QueueField(int code, HuntingFieldItemKind kind, float offset)
            {
                float unit = (float)Call(gear, "WorldDistance", 1f);
                var source = actor.SurfacePosition + Vector3.right * (offset * unit);
                var item = Item(kind, source);
                Call(gear, "ApplyBombEvent", item, code, source);
            }
            void QueueEvent(int code)
            {
                if (code == 46)
                {
                    var recipient = target;
                    Call(actor, "QueueNativeActorEvent", 46, (Action)(() => Call(kit, "ApplyHit", recipient, HuntingGunId.HandAlpha)));
                }
                else QueueField(53, HuntingFieldItemKind.BlastTrap, 0);
            }
            object StartMeal(int portions)
            {
                Put(actor, "fullness", 0); Put(actor, "wantsHuntingFood", true);
                float unit = (float)Call(gear, "WorldDistance", 1f);
                var item = Item(HuntingFieldItemKind.Meat, actor.SurfacePosition + Vector3.right * (16 * unit), portions);
                items.Add(item); Call(gear, "ApplyItem", item);
                Check(!Eating(actor), "idle food selection enters approach before state5");
                Call(gear, "ApplyItem", item);
                Check(Eating(actor), "production food contact starts state5");
                var entries = (IDictionary)itemType.GetField("meals").GetValue(item);
                var state = entries[actor];
                // Match the controlled oracle initial state5/frame0/counter0.
                ((NdsFoodAnimationClock)state.GetType().GetField("animation").GetValue(state)).Reset();
                return item;
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, input.curvedWorld, clock);
                Fresh(); HuntingRopeValidation.BeginNaturalRest(actor);
                var fatigue = Get<NdsWildlifeFatigue>(actor, "fatigue");
                typeof(NdsWildlifeFatigue).GetProperty("Value", All).SetValue(fatigue, 9 * (fatigue.Maximum / 10));
                Check(actor.IsSleeping, "natural sleep4 is prepared");
                Call(actor, "QueueNativeActorEvent", 46, (Action)(() => Call(kit, "ApplyHit", target, HuntingGunId.SleepAlpha)));
                Dispatch(actor);
                Check(actor.IsShotStopped && actor.FatigueTicks == 7 * (actor.FatigueMaximumTicks / 10),
                    "sleep4 event46 executes Sleep80% before the original70% clamp");
                foreach (int code in new[] { 53, 55, 58 })
                    foreach (bool inRange in new[] { false, true })
                    {
                        Fresh(); HuntingRopeValidation.BeginNaturalRest(actor);
                        fatigue = Get<NdsWildlifeFatigue>(actor, "fatigue");
                        int before = 9 * (fatigue.Maximum / 10);
                        typeof(NdsWildlifeFatigue).GetProperty("Value", All).SetValue(fatigue, before);
                        target.blindResistanceClass = 3;
                        QueueField(code, code == 55 ? HuntingFieldItemKind.FlashBomb
                            : code == 58 ? HuntingFieldItemKind.SleepTrap : HuntingFieldItemKind.BlastTrap, inRange ? 0 : 1000);
                        Dispatch(actor);
                        Check(actor.FatigueTicks == (inRange ? 7 * (fatigue.Maximum / 10) : before),
                            "sleep4 event" + code + " range=" + inRange + " clamps only after range acceptance");
                        Check(inRange ? !actor.IsSleeping : actor.IsSleeping,
                            "sleep4 event" + code + " changes rest state only after acceptance");
                    }
                foreach (bool incomingGun in new[] { false, true })
                {
                    Fresh(); Put(actor, "foodDecisionTicks", 60); Put(actor, "wantsHuntingFood", false);
                    int seed = 1;
                    while (new NdsHuntingRandom(seed).NextRaw(178) % 100 >= 90) seed++;
                    var actualRandom = new NdsHuntingRandom(seed);
                    var expectedRandom = new NdsHuntingRandom(seed);
                    Call(actor, "SetNativeRandom", actualRandom);
                    float unit = (float)Call(gear, "WorldDistance", 1f);
                    var food = Item(HuntingFieldItemKind.Meat, actor.SurfacePosition + Vector3.right * (16 * unit));
                    items.Add(food);
                    if (incomingGun)
                    {
                        QueueEvent(46);
                        expectedRandom.NextScaled(32767); expectedRandom.NextScaled(32767);
                    }
                    else expectedRandom.NextRaw(178);
                    Call(gear, "TickNativeFoodActor", actor);
                    HuntingRopeValidation.Step(actor, 1f / 60);
                    Call(gear, "TickNativeFoodAnimation", actor);
                    Check(Get<int>(actor, "foodDecisionTicks") == (incomingGun ? 60 : 0),
                        "idle food counter advances only after input queries allow its branch");
                    Check(Get<bool>(actor, "followingFood") == !incomingGun && actor.IsShotStopped == incomingGun,
                        "same-update46 preempts food selection; absent46 selects its approach");
                    Check(actualRandom.NextRaw(0) == expectedRandom.NextRaw(0)
                        && actualRandom.NextRaw(178) == expectedRandom.NextRaw(178)
                        && actualRandom.NextRaw(179) == expectedRandom.NextRaw(179),
                        "same-update46/food61 preserves native RNG stream consumption");
                }

                // Exact original fresh-frame1 boundary: standard species25/31.
                foreach (int code in new[] { 46, 53 })
                    foreach (var scenario in new[] { "final", "nonfinal", "inactive_early", "inactive_bite", "full_early", "full_bite", "latched_inactive" })
                    {
                        Fresh();
                        int initialPortions = scenario == "final" ? 1 : 16;
                        var meal = StartMeal(initialPortions);
                        int boundary = scenario.EndsWith("early") ? 25 : scenario == "latched_inactive" ? 27 : 26;
                        if (scenario.StartsWith("inactive")) itemType.GetField("foodPortions").SetValue(meal, 0);
                        if (scenario.StartsWith("full")) Put(actor, "fullness", 255);
                        for (int tick = 1; tick < boundary; tick++) Tick();
                        if (scenario == "latched_inactive") itemType.GetField("foodPortions").SetValue(meal, 0);
                        Check(Eating(actor), scenario + ": state5 persists before its boundary");
                        QueueEvent(code); Tick();
                        bool dropped = scenario == "final" || scenario == "inactive_bite" || scenario == "full_bite";
                        Check((code == 46 ? actor.IsShotStopped : actor.IsNativeBombReacting) == !dropped,
                            scenario + "/event" + code + ": original fresh-frame1 early-return decision");
                        Check(Get<int>(actor, "pendingNativeActorEventCode") == -1,
                            scenario + ": event slot is consumed whether queried or swallowed");
                        int expectedFullness = scenario == "full_bite" ? 256 : scenario == "full_early" ? 255
                            : scenario == "inactive_bite" || scenario == "inactive_early" ? 0 : 1;
                        Check(Fullness(actor) == expectedFullness, scenario + ": original bite-before-fullness-test amount");
                        if (scenario == "full_bite") Check(Portions(meal) == 15, "already-full freshframe1 still consumes its positive stage bite before idle");
                        if (dropped) Check(!Eating(actor), scenario + ": final/inactive bite returns idle before event queries");
                    }
                // One animal empties the shared source while the other is still
                // in frame0. Inactive storage must survive until that eater's frame1.
                Fresh(); var shared = StartMeal(1);
                neighbor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                neighbor.GetComponent<HuntingCaptureTarget>().captureStage = NdsCaptureStage.Champion;
                Put(neighbor, "fullness", 0); Put(neighbor, "wantsHuntingFood", true);
                Call(gear, "ApplyItem", shared); Call(gear, "ApplyItem", shared);
                var meals = (IDictionary)itemType.GetField("meals").GetValue(shared);
                Check(meals.Count == 2 && Eating(neighbor), "two production meals share one source");
                var secondMeal = meals[neighbor];
                ((NdsFoodAnimationClock)secondMeal.GetType().GetField("animation").GetValue(secondMeal)).Reset();
                var firstMeal = meals[actor];
                var firstClock = (NdsFoodAnimationClock)firstMeal.GetType().GetField("animation").GetValue(firstMeal);
                firstClock.Advance(10d / 60);
                for (int i = 0; i < 16; i++) Tick();
                Check(Portions(shared) == 0 && gear.PlacedCount == 0 && !Eating(actor) && Eating(neighbor),
                    "source deactivation removes its placement while the second eater remains in state5");
                for (int i = 0; i < 9; i++) Tick();
                Check(Eating(neighbor), "second eater waits through its pre-consumption update25 despite inactive food");
                Tick();
                Check(!Eating(neighbor) && Fullness(neighbor) == 0 && items.Count == 0,
                    "second eater exits only at freshframe1 update26 and inactive source storage is released");
                Debug.Log("[Wildlife][FieldEventBoundary] PASS " + checks + " production handler assertions.");
                return checks;
            }
            finally
            {
                gear.ClearPlacedItems();
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                if (neighbor != null) UnityEngine.Object.DestroyImmediate(neighbor.gameObject);
                UnityEngine.Object.DestroyImmediate(host);
                foreach (var original in originals) if (original != null) area.Register(original);
                if (originalGear != null) originalGear.Initialize(area, input.curvedWorld, clock);
                clock.timeRunning = running; Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
