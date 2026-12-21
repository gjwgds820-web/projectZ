using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Executes the production ApplyItem handler with isolated actors. Placement and
    // wire collision are covered by HuntingFieldGearValidation, not this fixture.
    public static class HuntingFieldEffectsValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static NdsHuntingRandom RandomForPercentile(int percentile)
        {
            // A raw value can be reachable later in a stream without appearing as
            // the very first draw of any seed. Reproduce that reachable state.
            for (int seed = 1; seed <= 103; seed++)
            {
                var search = new NdsHuntingRandom(seed);
                for (int draws = 0; draws < 1000; draws++)
                {
                    if (search.NextScaled(32767) % 100 != percentile) continue;
                    var replay = new NdsHuntingRandom(seed);
                    for (int i = 0; i < draws; i++) replay.NextScaled(32767);
                    return replay;
                }
            }
            throw new InvalidOperationException("No reachable native stream state for percentile " + percentile);
        }
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Field States (Play Mode)")]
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
            var originalTool = capture.tool;
            var catches = (System.Collections.Generic.List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected", Private).GetValue(capture);
            var originalCatches = catches.ToArray();
            var point = area.GetSpawnPoints(WildlifeHabitat.Land).First();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float scale = Time.timeScale;
            var host = new GameObject("NativeFieldStateValidation") { hideFlags = HideFlags.DontSave };
            var gear = host.AddComponent<HuntingFieldGear>();
            HuntingWildlifeAgent actor = null, neighbor = null;
            int checks = 0;
            void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); checks++; }
            HuntingCaptureTarget Fresh(int seed = 173, NdsHuntingRandom nativeRandom = null)
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                actor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                typeof(HuntingWildlifeAgent).GetMethod("SetNativeRandom", Private).Invoke(actor, new object[] { nativeRandom ?? new NdsHuntingRandom(seed) });
                // Native integer bomb damage is zero below 100 HP: isolate status effects.
                var target = actor.GetComponent<HuntingCaptureTarget>();
                target.maxHp = 90;
                target.foodResistanceClass = target.sleepResistanceClass = target.stunResistanceClass = target.blindResistanceClass = 1;
                return target;
            }
            // Handler isolation: consume the production actor event slot at each
            // native tick without advancing unrelated navigation/fatigue. Full Area
            // scheduling is exercised by the separate runner/timeline fixtures.
            void TickField(float seconds)
            {
                while (seconds > .0000001f)
                {
                    float step = Mathf.Min(seconds, 1f / 60); seconds -= step;
                    gear.Tick(step);
                    foreach (var subject in new[] { actor, neighbor })
                    {
                        if (subject == null) continue;
                        typeof(HuntingWildlifeAgent).GetMethod("TickGunFollowup", Private).Invoke(subject, new object[] { step });
                        typeof(HuntingWildlifeAgent).GetMethod("TickNativeParentCounters", Private).Invoke(subject, null);
                    }
                }
            }
            int lastFoodPortions = 0;
            bool Pulse(HuntingFieldItemKind kind, float offsetUnits = 0)
            {
                var itemType = typeof(HuntingFieldGear).GetNestedType("PlacedItem", BindingFlags.NonPublic);
                var item = Activator.CreateInstance(itemType, true);
                itemType.GetField("kind").SetValue(item, kind);
                float worldUnit = (float)typeof(HuntingFieldGear).GetMethod("WorldDistance", Private).Invoke(gear, new object[] { 1f });
                Vector3 point = actor.SurfacePosition + Vector3.right * (offsetUnits * worldUnit);
                itemType.GetField("start").SetValue(item, point);
                itemType.GetField("end").SetValue(item, point);
                if (HuntingFieldGear.IsWire(kind))
                {
                    itemType.GetField("wireSlot").SetValue(item, 0);
                    itemType.GetField("start").SetValue(item, point - new Vector3(32, 0, 32) * worldUnit);
                    itemType.GetField("end").SetValue(item, point + new Vector3(32, 0, 32) * worldUnit);
                }
                itemType.GetField("age").SetValue(item, 10f);
                itemType.GetField("remaining").SetValue(item, HuntingFieldGear.NativeWireLifetimeSeconds);
                var list = (System.Collections.IList)typeof(HuntingFieldGear).GetField("items", Private).GetValue(gear);
                itemType.GetField("foodPortions").SetValue(item, HuntingFieldGear.FoodPortions(kind));
                list.Add(item);
                try
                {
                    bool bomb = kind == HuntingFieldItemKind.BlastTrap || kind == HuntingFieldItemKind.SleepTrap
                        || kind == HuntingFieldItemKind.StunTrap || kind == HuntingFieldItemKind.FlashBomb;
                    bool removed;
                    if (bomb)
                    {
                        var controller = (NdsBombController)typeof(HuntingFieldGear).GetField("bombController", Private).GetValue(gear);
                        itemType.GetField("remaining").SetValue(item, float.PositiveInfinity);
                        itemType.GetField("bombSlot").SetValue(item, controller.TryPlace(HuntingFieldGear.BombSubtype(kind)));
                        int ticks = kind == HuntingFieldItemKind.FlashBomb ? 258 : 264;
                        for (int tick = 0; tick < ticks; tick++)
                        {
                            TickField(1f / 60);
                            var damaged = actor.GetComponent<HuntingCaptureTarget>();
                            if (actor.IsNativeBombReacting && damaged.Hp == 0)
                                Check(!damaged.NativeReadyFlag && !damaged.IsReadyForCollection && !damaged.Collect(),
                                    "HP0 bomb reaction does not set native READY or permit Hand collection");
                        }
                        if (kind == HuntingFieldItemKind.SleepTrap || kind == HuntingFieldItemKind.StunTrap)
                            Check(!actor.IsFieldStunned && actor.FatigueTicks == 0,
                                "Controller event58 at264 does not bypass the original state15 reaction");
                        for (int tick = 0; tick < 1000 && actor.IsNativeBombReacting; tick++) TickField(1f / 60);
                        Check(!actor.IsNativeBombReacting, "The original reaction state reaches its completion callback");
                        removed = true; // Pool release and actor completion are independently checked.
                    }
                    else
                    {
                        removed = (bool)typeof(HuntingFieldGear).GetMethod("ApplyItem", Private).Invoke(gear, new[] { item });
                        if (HuntingFieldGear.FoodPortions(kind) > 0)
                            {
                            typeof(HuntingFieldGear).GetMethod("ApplyItem", Private).Invoke(gear, new[] { item });
                            typeof(HuntingFieldGear).GetMethod("TickNativeFoodAnimation", Private).Invoke(gear, new object[] { actor });
                            for (int tick = 0; tick < actor.GetComponent<HuntingCaptureTarget>().FoodFirstFrameTicks; tick++) TickField(1f / 60);
                            }
                    }
                    lastFoodPortions = (int)itemType.GetField("foodPortions").GetValue(item);
                    return removed;
                }
                finally
                {
                    if (HuntingFieldGear.FoodPortions(kind) > 0)
                        typeof(HuntingWildlifeAgent).GetMethod("SetNativeEating", Private).Invoke(actor, new object[] { false });
                    list.Remove(item);
                    ((NdsBombController)typeof(HuntingFieldGear).GetField("bombController", Private).GetValue(gear)).Clear();
                    typeof(HuntingFieldGear).GetField("nativeTickCarry", Private).SetValue(gear, 0d);
                }
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, input.curvedWorld, clock);
                int foodSeed = 0;
                for (int seed = 1; seed < 10000; seed++)
                {
                    var rng = new NdsHuntingRandom(seed);
                    if (rng.NextRaw(178) % 100 < 90 && rng.NextRaw(178) % 100 >= 90) { foodSeed = seed; break; }
                }
                Check(foodSeed > 0, "Native food fixture includes a success then a failed interest roll");
                Fresh(foodSeed);
                var decision = typeof(HuntingWildlifeAgent).GetMethod("TickHuntingFoodDecision", Private);
                var interest = typeof(HuntingWildlifeAgent).GetProperty("WantsHuntingFood", Private);
                decision.Invoke(actor, new object[] { 1f, true });
                Check(!(bool)interest.GetValue(actor), "Food interest does not roll during the first60ticks");
                decision.Invoke(actor, new object[] { 1f / 60, true });
                Check((bool)interest.GetValue(actor), "Food interest rolls at update61");
                decision.Invoke(actor, new object[] { 61f / 60, true });
                Check((bool)interest.GetValue(actor), "A later failed food roll preserves successful interest");
                var itemType = typeof(HuntingFieldGear).GetNestedType("PlacedItem", BindingFlags.NonPublic);
                var list = (System.Collections.IList)typeof(HuntingFieldGear).GetField("items", Private).GetValue(gear);
                float unit = (float)typeof(HuntingFieldGear).GetMethod("WorldDistance", Private).Invoke(gear, new object[] { 1f });
                object Food(float distance, HuntingFieldItemKind kind)
                {
                    var food = Activator.CreateInstance(itemType, true);
                    itemType.GetField("kind").SetValue(food, kind);
                    var position = actor.SurfacePosition + Vector3.right * (distance * unit);
                    itemType.GetField("start").SetValue(food, position); itemType.GetField("end").SetValue(food, position);
                    itemType.GetField("remaining").SetValue(food, float.PositiveInfinity);
                    itemType.GetField("foodPortions").SetValue(food, HuntingFieldGear.FoodPortions(kind));
                    if (HuntingFieldGear.IsWire(kind))
                    {
                        itemType.GetField("wireSlot").SetValue(food, 0);
                        itemType.GetField("start").SetValue(food, position - new Vector3(32, 0, 32) * unit);
                        itemType.GetField("end").SetValue(food, position + new Vector3(32, 0, 32) * unit);
                    }
                    if (kind == HuntingFieldItemKind.NormalMine || kind == HuntingFieldItemKind.HugeMine)
                    {
                        var mines = (NdsMineController)typeof(HuntingFieldGear).GetField("mineController", Private).GetValue(gear);
                        itemType.GetField("mineSlot").SetValue(food, mines.TryPlace(kind == HuntingFieldItemKind.HugeMine ? 1 : 0));
                        mines.Tick(); // This fixture starts at native armed state3.
                    }
                    list.Add(food); return food;
                }
                var nearFood = Food(32, HuntingFieldItemKind.Meat);
                var farFood = Food(64, HuntingFieldItemKind.LargeMeat);
                Check(ReferenceEquals(typeof(HuntingFieldGear).GetMethod("NearestFood", Private).Invoke(gear, new object[] { actor }), nearFood),
                    "Native food selection chooses the nearest, not the last placed or larger item");
                list.Clear();
                typeof(HuntingWildlifeAgent).GetField("fullness", Private).SetValue(actor, 0);
                var meal = Food(16, HuntingFieldItemKind.Meat);
                var applyItem = typeof(HuntingFieldGear).GetMethod("ApplyItem", Private);
                int bite = (int)typeof(HuntingWildlifeAgent).GetProperty("FoodBiteSize", Private).GetValue(actor);
                Check(!(bool)applyItem.Invoke(gear, new[] { meal }) && (int)itemType.GetField("foodPortions").GetValue(meal) == 16,
                    "First food contact selects approach without immediately consuming a portion");
                applyItem.Invoke(gear, new[] { meal });
                typeof(HuntingFieldGear).GetMethod("TickNativeFoodAnimation", Private).Invoke(gear, new object[] { actor });
                for (int tick = 0; tick < actor.GetComponent<HuntingCaptureTarget>().FoodFirstFrameTicks; tick++) TickField(1f / 60);
                Check((int)itemType.GetField("foodPortions").GetValue(meal) == 16 - bite,
                    "Normal food consumes one stage bite at native animation frame1");
                gear.ClearPlacedItems();
                typeof(HuntingWildlifeAgent).GetField("fullness", Private).SetValue(actor, 0);
                meal = Food(16, HuntingFieldItemKind.LargeMeat);
                Check(!(bool)applyItem.Invoke(gear, new[] { meal }) && (int)itemType.GetField("foodPortions").GetValue(meal) == 32,
                    "Large food starts with32 portions before its eating animation advances");
                applyItem.Invoke(gear, new[] { meal });
                typeof(HuntingFieldGear).GetMethod("TickNativeFoodAnimation", Private).Invoke(gear, new object[] { actor });
                for (int tick = 0; tick < actor.GetComponent<HuntingCaptureTarget>().FoodFirstFrameTicks; tick++) TickField(1f / 60);
                Check((int)itemType.GetField("foodPortions").GetValue(meal) == 32 - bite,
                    "Large food shares the same native animation bite size");
                gear.ClearPlacedItems();
                area.Unregister(actor);
                gear.SetStock(HuntingFieldItemKind.Meat, 11);
                foreach (var position in area.GetSpawnPoints(WildlifeHabitat.Land))
                {
                    gear.TryPlace(HuntingFieldItemKind.Meat, position, position, out _);
                    if (gear.PlacedCount == 10) break;
                }
                Check(gear.PlacedCount == 10 && gear.Remaining(HuntingFieldItemKind.Meat) == 1,
                    "All10 native food slots can be filled with one inventory unit per placement");
                Check(!gear.TryPlace(HuntingFieldItemKind.Meat, point, point, out var fullResult)
                    && fullResult == HuntingFieldPlacementResult.CapacityFull && gear.Remaining(HuntingFieldItemKind.Meat) == 1,
                    "An eleventh food is rejected before inventory consumption");
                TickField(120);
                Check(gear.PlacedCount == 10, "Uneaten food persists beyond the former60-second lifetime");
                gear.ClearPlacedItems();
                gear.SetStock(HuntingFieldItemKind.NormalMine, 11);
                foreach (var position in area.GetSpawnPoints(WildlifeHabitat.Land))
                {
                    gear.TryPlace(HuntingFieldItemKind.NormalMine, position, position, out _);
                    if (gear.PlacedCount == 10) break;
                }
                Check(gear.PlacedCount == 10 && !gear.TryPlace(HuntingFieldItemKind.HugeMine, point, point, out var mineFull)
                    && mineFull == HuntingFieldPlacementResult.CapacityFull,
                    "The two mine variants share10 native deployment slots");
                TickField(120);
                Check(gear.PlacedCount == 10 && gear.Remaining(HuntingFieldItemKind.NormalMine) == 1,
                    "Armed mines persist until triggered and do not replenish inventory");
                gear.ClearPlacedItems();
                gear.SetStock(HuntingFieldItemKind.CaptureTrap, 2);
                Check(gear.TryPlace(HuntingFieldItemKind.CaptureTrap, point, point, out _)
                    && !gear.TryPlace(HuntingFieldItemKind.DigiPrison, point, point, out var trapFull)
                    && trapFull == HuntingFieldPlacementResult.CapacityFull,
                    "Capture tools share the single active native trap controller");
                TickField(120);
                Check(gear.PlacedCount == 1, "An untriggered capture trap has no60-second expiration");
                gear.ClearPlacedItems(); area.Register(actor);
                Fresh();
                Check(Pulse(HuntingFieldItemKind.SleepTrap) && actor.FatigueTicks == 8 * (actor.FatigueMaximumTicks / 10)
                    && !actor.IsFieldSleeping && !actor.IsShotStopped, "Sleep bomb uses native fatigue without requiring a prior gun stop");
                var target = Fresh(); target.sleepResistanceClass = 3;
                Check(Pulse(HuntingFieldItemKind.SleepTrap) && actor.FatigueTicks == 0, "Immune sleep class rejects bomb fatigue");
                Fresh();
                Check(Pulse(HuntingFieldItemKind.StunTrap) && actor.IsFieldStunned && !actor.IsShotStopped,
                    "Stun bomb starts native paralysis after its original damage reaction, without a gun stop");
                Check((float)typeof(HuntingWildlifeAgent).GetField("fieldStun", Private).GetValue(actor) == 20 + new NdsHuntingRandom(173).NextRaw(178) % 10,
                    "Stun bomb uses native raw178 modulo10 for duration");
                target = Fresh(); target.stunResistanceClass = 3;
                Check(Pulse(HuntingFieldItemKind.StunTrap) && !actor.IsFieldStunned, "Immune stun class rejects bomb paralysis");
                foreach (var fatalKind in new[] { HuntingFieldItemKind.BlastTrap, HuntingFieldItemKind.SleepTrap, HuntingFieldItemKind.StunTrap })
                {
                    target = Fresh(); target.maxHp = 1000;
                    Check(Pulse(fatalKind) && target.Hp == 0 && target.IsExhausted,
                        fatalKind + ": original integer damage can deplete HP");
                    Check(!target.NativeReadyFlag && !target.IsReadyForCollection && !target.Collect(),
                        fatalKind + ": HP0 reaction completion enters idle/status without inventing READY");
                    if (fatalKind == HuntingFieldItemKind.SleepTrap)
                        Check(actor.FatigueTicks == 8 * (actor.FatigueMaximumTicks / 10), "HP0 does not suppress the native sleep-bomb outcome");
                    if (fatalKind == HuntingFieldItemKind.StunTrap)
                        Check(actor.IsFieldStunned && actor.IsNativeBombFollowupActive, "HP0 does not suppress state17 after the stun-bomb reaction");
                }
                // Exercise the actual state8 ->10 ->11 path, then queue the
                // production field handler. Readiness rejects tools such as gun/food,
                // but is not a blanket gate for native bomb events53/55/58.
                foreach (int readyState in new[] { 10, 11 })
                    foreach (int eventId in new[] { 53, 55, 58 })
                        foreach (bool inRange in new[] { false, true })
                        {
                            target = Fresh();
                            Check(target.ApplyFieldDamage(10000) > 0 && !target.NativeReadyFlag,
                                "HP subtraction starts flee without immediately setting READY");
                            HuntingRopeValidation.Step(actor, 1f / 60);
                            Check(actor.IsNativeReadyTransitionActive && !target.NativeReadyFlag,
                                "Actual flee8 HP0 enters state10 before field-event test");
                            if (readyState == 11)
                            {
                                for (int tick = 0; tick < 20 && !target.NativeReadyFlag; tick++) HuntingRopeValidation.Step(actor, 1f / 60);
                                Check(target.NativeReadyFlag && !actor.IsNativeReadyTransitionActive,
                                    "Actual state10 completion enters READY11");
                            }
                            target.blindResistanceClass = target.stunResistanceClass = 3;
                            var placed = Activator.CreateInstance(itemType, true);
                            var eventKind = eventId == 55 ? HuntingFieldItemKind.FlashBomb
                                : eventId == 58 ? HuntingFieldItemKind.StunTrap : HuntingFieldItemKind.BlastTrap;
                            itemType.GetField("kind").SetValue(placed, eventKind);
                            Vector3 eventPoint = actor.SurfacePosition + Vector3.right * (inRange ? 0 : 1000 * unit);
                            typeof(HuntingFieldGear).GetMethod("ApplyBombEvent", Private).Invoke(gear,
                                new object[] { placed, eventId, eventPoint });
                            HuntingRopeValidation.Step(actor, 1f / 60);
                            string boundary = "state" + readyState + "/event" + eventId + "/range=" + inRange;
                            if (inRange)
                            {
                                Check(!target.NativeReadyFlag && !actor.IsNativeReadyTransitionActive,
                                    boundary + ": accepted transition clears state10 timer or state11 READY");
                                Check(eventId == 53 ? actor.IsNativeBombReacting : !actor.IsFieldStunned && !actor.IsFieldBlinded,
                                    boundary + ": damage enters15; immune status still exits readiness to idle");
                            }
                            else
                                Check(readyState == 10 ? actor.IsNativeReadyTransitionActive : target.NativeReadyFlag,
                                    boundary + ": range rejection preserves the original readiness state");
                        }
                var flashPredictor = RandomForPercentile(69);
                flashPredictor.NextScaled(32767);
                target = Fresh(nativeRandom: RandomForPercentile(69)); target.maxHp = 1000;
                float beforeFlash = target.Hp;
                Check(Pulse(HuntingFieldItemKind.FlashBomb) && actor.IsFieldBlinded,
                    "Flash accepts percentile69 for resistance1");
                Check((float)typeof(HuntingWildlifeAgent).GetField("fieldBlind", Private).GetValue(actor) == 10 + flashPredictor.NextScaled(20),
                    "Flash uses the native scaled duration after the percentile stream");
                Check(target.Hp == beforeFlash, "Flash event55 never applies explosion HP damage even above100 maximum HP");
                Fresh(nativeRandom: RandomForPercentile(70));
                Check(Pulse(HuntingFieldItemKind.FlashBomb) && !actor.IsFieldBlinded, "Flash rejects percentile70 at its boundary");
                target = Fresh(nativeRandom: RandomForPercentile(0)); target.blindResistanceClass = 3;
                Check(Pulse(HuntingFieldItemKind.FlashBomb) && !actor.IsFieldBlinded, "Immune flash class rejects percentile0");
                target = Fresh(); target.maxHp = 1000; float beforeBomb = target.Hp;
                Check(Pulse(HuntingFieldItemKind.BlastTrap, 96.01f) && target.Hp == beforeBomb,
                    "An explosion outside its96-unit radius leaves HP unchanged");
                Check(Pulse(HuntingFieldItemKind.BlastTrap, 95.99f) && target.Hp < beforeBomb,
                    "An explosion inside its96-unit radius damages HP");
                target = Fresh(nativeRandom: RandomForPercentile(69)); target.maxHp = 1000;
                Check(Pulse(HuntingFieldItemKind.FlashBomb, 256.01f) && !actor.IsFieldBlinded,
                    "Flash beyond256units does not roll or apply its status");
                Check(Pulse(HuntingFieldItemKind.FlashBomb, 255.99f) && actor.IsFieldBlinded,
                    "Flash reaches the full256-unit radius independently of ordinary explosions");
                target = Fresh(); target.maxHp = 1000;
                neighbor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                Vector3 nearby = actor.SurfacePosition + Vector3.right * (48 * unit);
                typeof(HuntingWildlifeAgent).GetField("surfacePoint", Private).SetValue(neighbor, nearby);
                neighbor.transform.position = nearby;
                var neighborTarget = neighbor.GetComponent<HuntingCaptureTarget>(); neighborTarget.maxHp = 1000;
                float originalHp = target.Hp, neighborHp = neighborTarget.Hp;
                var mine = Food(0, HuntingFieldItemKind.NormalMine);
                Check(!(bool)applyItem.Invoke(gear, new[] { mine }) && target.Hp == originalHp && neighborTarget.Hp == neighborHp,
                    "Mine contact arms the explosion without immediate HP damage");
                TickField(1f / 60);
                Check(target.Hp == originalHp && neighborTarget.Hp == neighborHp,
                    "The first native controller update only advances the mine explosion state");
                TickField(1f / 60);
                Check(target.Hp < originalHp && neighborTarget.Hp < neighborHp && gear.PlacedCount == 1,
                    "The second update damages both animals inside96units while retaining the native particle slot");
                float afterMineHp = target.Hp;
                for (int tick = 0; tick < 300 && gear.PlacedCount > 0; tick++) TickField(1f / 60);
                Check(gear.PlacedCount == 0 && target.Hp == afterMineHp,
                    "Mine particles finish before their slot is returned, without repeating damage");
                UnityEngine.Object.DestroyImmediate(neighbor.gameObject); neighbor = null;
                target = Fresh(); target.stunResistanceClass = 2;
                Check(!Pulse(HuntingFieldItemKind.SparkAlpha) && actor.IsFieldShocked && !actor.IsFieldStunned,
                    "Spark class2 enters shock even when its integer HP damage is zero");
                for (int tick = 0; tick < 29; tick++) HuntingRopeValidation.Step(actor, 1f / 60);
                Check(actor.IsFieldShocked && !actor.IsFieldStunned
                    && (int)typeof(HuntingWildlifeAgent).GetField("sparkShockTicks", Private).GetValue(actor) == 1,
                    "Direct Spark entry retains logical14 with parent timer1 after29 updates");
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(actor.IsFieldShocked && !actor.IsFieldStunned
                    && (int)typeof(HuntingWildlifeAgent).GetField("sparkShockTicks", Private).GetValue(actor) == 0,
                    "Parent update30 reaches timer0 while logical Spark14 remains");
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(!actor.IsFieldShocked && actor.IsFieldStunned, "The next FSM update transitions Spark14 to native paralysis17");
                target = Fresh(); target.stunResistanceClass = 3;
                Check(!Pulse(HuntingFieldItemKind.SparkAlpha) && !actor.IsFieldShocked && !actor.IsFieldStunned,
                    "Spark class3 is immune to the shock and paralysis chain");
                target = Fresh(); target.magnetResistanceClass = 2;
                Check(!Pulse(HuntingFieldItemKind.MagnetAlpha) && actor.IsFieldHeld,
                    "Magnet class2 is held despite its zero visual-toggle timer");
                TickField(1f / 60);
                Check(!actor.IsFieldHeld, "Magnetic hold releases when the last active wire is gone");
                target = Fresh(); target.magnetResistanceClass = 1;
                var magneticWire = Food(0, HuntingFieldItemKind.MagnetAlpha);
                itemType.GetField("remaining").SetValue(magneticWire, HuntingFieldGear.NativeWireLifetimeSeconds);
                Check(!(bool)applyItem.Invoke(gear, new[] { magneticWire }) && actor.IsFieldHeld,
                    "A live magnetic wire registers persistent ownership of the animal");
                var magneticKit = new HuntingGunKit(1);
                Check((bool)typeof(HuntingGunKit).GetMethod("ApplyHit", Private).Invoke(magneticKit,
                    new object[] { target, HuntingGunId.HandAlpha }) && !actor.IsFieldHeld,
                    "An accepted gun hit exits native magnet state without deleting the wire");
                TickField(.5f);
                Check(gear.PlacedCount == 1 && !actor.IsFieldHeld,
                    "Refreshing an already-triggered live wire cannot rebind the animal after a gun hit");
                gear.ClearPlacedItems();
                target = Fresh(); target.magnetResistanceClass = 3;
                Check(!Pulse(HuntingFieldItemKind.MagnetAlpha) && !actor.IsFieldHeld, "Magnet class3 remains immune");
                foreach (var movingWireKind in new[] { HuntingFieldItemKind.NormalAlpha, HuntingFieldItemKind.MagnetAlpha, HuntingFieldItemKind.SparkAlpha })
                {
                    gear.ClearPlacedItems();
                    point = area.GetSpawnPoints(WildlifeHabitat.Land).First(p => area.IsSegmentSafe(p, p + Vector3.right * 4)
                        && area.TrySampleSurface(p + Vector3.right * 4, out var end, out var habitat)
                        && habitat == WildlifeHabitat.Land && Mathf.Abs(end.y - p.y) < .05f);
                    target = Fresh(); target.magnetResistanceClass = target.stunResistanceClass = 1;
                    Vector3 origin = actor.SurfacePosition;
                    float separationRadius = (float)typeof(HuntingWildlifeAgent).GetProperty("SeparationRadius", Private).GetValue(actor);
                    float lineX = origin.x + Mathf.Max(1, separationRadius * 3 + .5f);
                    var activeWire = Food(0, movingWireKind);
                    float halfLength = gear.WireLength(movingWireKind) / 2;
                    itemType.GetField("start").SetValue(activeWire, new Vector3(lineX, origin.y, origin.z - halfLength));
                    itemType.GetField("end").SetValue(activeWire, new Vector3(lineX, origin.y, origin.z + halfLength));
                    itemType.GetField("remaining").SetValue(activeWire, HuntingFieldGear.NativeWireLifetimeSeconds);
                    var route = (System.Collections.Generic.List<Vector3>)typeof(HuntingWildlifeAgent).GetField("route", Private).GetValue(actor);
                    route.Clear(); route.Add(origin + Vector3.right * 4);
                    typeof(HuntingWildlifeAgent).GetField("waypoint", Private).SetValue(actor, 0);
                    typeof(HuntingWildlifeAgent).GetField("wait", Private).SetValue(actor, 0f);
                    typeof(HuntingWildlifeAgent).GetField("tripSpeed", Private).SetValue(actor, 2f);
                    typeof(HuntingWildlifeAgent).GetField("currentSpeed", Private).SetValue(actor, 2f);
                    bool Contacted() => movingWireKind == HuntingFieldItemKind.NormalAlpha
                        ? (bool)typeof(HuntingWildlifeAgent).GetProperty("IsRespondingToNormalWire", Private).GetValue(actor)
                        : movingWireKind == HuntingFieldItemKind.MagnetAlpha ? actor.IsFieldHeld : actor.IsFieldShocked;
                    Vector3 previous = origin;
                    for (int tick = 0; tick < 240 && !Contacted(); tick++)
                    {
                        gear.Tick(1f / 60); previous = actor.SurfacePosition;
                        HuntingRopeValidation.Step(actor, 1f / 60);
                    }
                    Check(Contacted() && actor.DistanceTravelled > .1f && (actor.SurfacePosition - previous).sqrMagnitude < .0000001f,
                        movingWireKind + " is reached through actual actor movement and rejects the contacting candidate before position commit");
                    Check(!gear.BlocksMovement(origin, origin + Vector3.right * 4, separationRadius),
                        "Native wire effects are reached without a generic capsule navigation barrier");
                    if (movingWireKind == HuntingFieldItemKind.NormalAlpha)
                    {
                        Check(actor.IsFastWalking, "A moving normal-wire contact enters the native fast-walk response state");
                        // Independent ARM vector: A=(0,0), B=(0,64), P=(-8,32)
                        // produces direction(-4096,0). Longer spans/offsets may
                        // legitimately normalize to zero in the original SDK.
                        int qx = Mathf.RoundToInt(origin.x / unit * 4096), qz = Mathf.RoundToInt(origin.z / unit * 4096);
                        Vector3 World(int x, int z) => new Vector3(x / 4096f * unit, origin.y, z / 4096f * unit);
                        var wireA = World(qx, qz); var wireB = World(qx, qz + 64 * 4096);
                        var knownCurrent = World(qx - 9 * 4096, qz + 32 * 4096);
                        var knownCandidate = World(qx - 8 * 4096, qz + 32 * 4096);
                        itemType.GetField("start").SetValue(activeWire, wireA); itemType.GetField("end").SetValue(activeWire, wireB);
                        typeof(HuntingWildlifeAgent).GetField("surfacePoint", Private).SetValue(actor, knownCurrent);
                        actor.transform.position = knownCurrent;
                        Check((bool)typeof(HuntingFieldGear).GetMethod("TryNativeWireContact", Private).Invoke(gear,
                            new object[] { actor, knownCandidate }), "Known native64pixel wire contact reaches the production Field-to-Agent callback");
                        Vector3 destination = (Vector3)typeof(HuntingWildlifeAgent).GetProperty("NormalWireDestination", Private).GetValue(actor);
                        Vector3 expected = World(qx - 41 * 4096, qz + 32 * 4096);
                        Check(actor.IsFastWalking && (actor.SurfacePosition - knownCurrent).sqrMagnitude < .0000001f
                            && Vector3.Distance(destination, expected) < unit * .002f,
                            $"Known original ARM direction(-4096,0) sets current-minus32native destination without teleport: actual={destination:F6}, expected={expected:F6}");
                    }
                }
                gear.ClearPlacedItems();
                Fresh(foodSeed);
                typeof(HuntingWildlifeAgent).GetField("fullness", Private).SetValue(actor, 0);
                typeof(HuntingWildlifeAgent).GetMethod("TickHuntingFoodDecision", Private).Invoke(actor, new object[] { 2f, true });
                Check(!Pulse(HuntingFieldItemKind.ParalysisMeat, 16) && lastFoodPortions > 0 && lastFoodPortions < 16 && !actor.IsFieldStunned,
                    "A paralysis-meat bite consumes portions without deleting the whole food or stunning immediately");
                HuntingRopeValidation.Step(actor, 1.99f);
                Check(!actor.IsFieldStunned, "Paralysis meat waits for two seconds");
                HuntingRopeValidation.Step(actor, .02f);
                Check(actor.IsFieldStunned, "Paralysis meat starts the queued native stun after its delay");
                point = area.GetSpawnPoints(WildlifeHabitat.Land).First(p => area.IsSegmentSafe(p, p + Vector3.right * (8 * unit))
                    && area.TrySampleSurface(p + Vector3.right * (8 * unit), out var end, out _)
                    && Mathf.Abs(end.y - p.y) < .05f);
                target = Fresh(); float trapHp = target.Hp;
                var trap = Food(8, HuntingFieldItemKind.CaptureTrap);
                capture.SelectTool(HuntingCaptureTool.Hand); catches.Clear();
                Check(!(bool)applyItem.Invoke(gear, new[] { trap }) && target.IsTrapApproaching
                    && !target.IsReadyForCollection && trapHp > 0 && !capture.TryCollect(actor),
                    "A positive-HP animal enters the trap but Hand is rejected while it approaches the center");
                Vector3 beforeApproach = actor.SurfacePosition;
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(target.IsTrapApproaching && (actor.SurfacePosition - beforeApproach).sqrMagnitude > 0
                    && target.Hp == trapHp, "Trap approach moves toward its center without dealing HP damage");
                for (int i = 0; i < 30 && target.IsTrapApproaching; i++) HuntingRopeValidation.Step(actor, 1f / 60);
                Check(target.IsTrapHeld && !target.IsTrapApproaching && target.IsReadyForCollection && target.Hp == trapHp,
                    "Reaching the trap center enables Hand collection while preserving positive HP");
                Check(capture.TryCollect(actor) && target.IsCollected && catches.Count == 1,
                    "Hand collects the centered trap target without first reducing HP to zero");
                TickField(.25f);
                Check(gear.PlacedCount == 0, "Collecting the trapped target consumes and removes the deployed trap");
                Debug.Log($"[Wildlife][NativeFieldStates] PASS {checks} production field-handler checks.");
                return checks;
            }
            finally
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                if (neighbor != null) UnityEngine.Object.DestroyImmediate(neighbor.gameObject);
                UnityEngine.Object.DestroyImmediate(host);
                if (originalGear != null) originalGear.Initialize(area, input.curvedWorld, clock);
                foreach (var original in originals) if (original != null) area.Register(original);
                catches.Clear(); catches.AddRange(originalCatches); capture.tool = originalTool;
                clock.timeRunning = running; Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
