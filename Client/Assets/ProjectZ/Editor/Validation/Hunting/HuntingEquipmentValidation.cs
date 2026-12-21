using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    /// <summary>Behavioral regression checks, not proof of NDS special-equipment parity.</summary>
    public static class HuntingEquipmentValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static HuntingGunFireState Spend(HuntingGunKit kit, double now)
            => (HuntingGunFireState)typeof(HuntingGunKit).GetMethod("TrySpendCartridge", Private).Invoke(kit, new object[] { now });
        static bool Hit(HuntingGunKit kit, HuntingCaptureTarget target, HuntingGunId id)
            => (bool)typeof(HuntingGunKit).GetMethod("ApplyHit", Private).Invoke(kit, new object[] { target, id });

        static Vector2 FindAim(HuntingCaptureInput input, bool overUI)
        {
            var rect = input.targetCamera.pixelRect;
            var candidates = from y in Enumerable.Range(1, 19)
                             from x in Enumerable.Range(1, 19)
                             let point = new Vector2(rect.xMin + rect.width * x / 20f, rect.yMin + rect.height * y / 20f)
                             orderby (point - rect.center).sqrMagnitude
                             select point;
            foreach (var point in candidates)
                if (input.IsOverUI(point) == overUI) return point;
            throw new InvalidOperationException(overUI
                ? "Gun validation requires a visible HUD area to check blocked aim."
                : "Gun validation requires an unobstructed point inside the hunting view.");
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Gun Inventory and Cadence")]
        public static void ValidateGunContractsMenu() => ValidateGunContracts();

        public static int ValidateGunContracts()
        {
            int checks = 0;
            void Check(bool ok, string label)
            {
                if (!ok) throw new InvalidOperationException(label);
                checks++;
            }
            foreach (var id in HuntingGunKit.All)
            {
                var kit = new HuntingGunKit(2);
                kit.Select(id);
                double interval = HuntingGunKit.RetryIntervalTicks(id) / 60d;
                Check(Spend(kit, 100) == HuntingGunFireState.Fired && kit.Ammo == 1, $"{id}: one cartridge per trigger");
                Check(Spend(kit, 100 + interval - .0001) == HuntingGunFireState.CoolingDown && kit.Ammo == 1,
                    $"{id}: rejected retry leaves stock intact");
                Check(Spend(kit, 100 + interval) == HuntingGunFireState.Fired && kit.Ammo == 0,
                    $"{id}: exact retry boundary accepts a shot");
                double emptyRetry = 100 + interval + interval;
                Check(Spend(kit, emptyRetry - .0001) == HuntingGunFireState.CoolingDown && kit.Ammo == 0,
                    $"{id}: depleted inventory still respects the native retry interval");
                Check(Spend(kit, emptyRetry) == HuntingGunFireState.Empty && kit.Ammo == 0,
                    $"{id}: depleted inventory never becomes negative");
                Check(Spend(kit, emptyRetry + .0001) == HuntingGunFireState.CoolingDown && kit.Ammo == 0,
                    $"{id}: an empty trigger also starts the shared retry timer");
            }
            Check(HuntingGunKit.CooldownTicks(HuntingGunId.HandAlpha) == 30
                && HuntingGunKit.CooldownTicks(HuntingGunId.RapidAlpha) == 5
                && HuntingGunKit.CooldownTicks(HuntingGunId.ScatterAlpha) == 60,
                "Reported native retry families use 30, 5, and 60 ticks");
            foreach (var id in HuntingGunKit.All)
                for (int nativeClass = 0; nativeClass < 4; nativeClass++)
                    Check(HuntingGunKit.StopTicks(id, nativeClass) == (1 + (int)id % 2) * 60 * System.Math.Max(1, nativeClass),
                        $"{id}: native class{nativeClass} maps to its stop duration");
            for (int nativeClass = 0; nativeClass < 4; nativeClass++)
                for (int coin = 0; coin < 2; coin++)
                    Check(HuntingGunKit.StatusApplies(nativeClass, coin) == (nativeClass <= 1 || nativeClass == 2 && coin == 0),
                        $"Native status class{nativeClass} coin{coin} acceptance");
            var inventory = new HuntingGunKit(3);
            Spend(inventory, 50);
            inventory.Select(HuntingGunId.HandBeta);
            Check(inventory.Ammo == 3 && inventory.CooldownRemaining(50) > .51f,
                "Switching weapons retains independent stock and the shared retry timer");
            Check(Spend(inventory, 50) == HuntingGunFireState.CoolingDown && inventory.Ammo == 3,
                "Switching cannot bypass the native shared cooldown");
            inventory.Select(HuntingGunId.HandAlpha);
            Check(inventory.Ammo == 2 && inventory.CooldownRemaining(50) > .49f,
                "Switching back cannot reset the shared retry counter");
            Check(!inventory.Select((HuntingGunId)(-1)) && inventory.Selected == HuntingGunId.HandAlpha
                && inventory.AmmoFor((HuntingGunId)999) == 0, "Invalid selection does not mutate inventory");
            Check(Spend(inventory, double.NaN) == HuntingGunFireState.Unavailable
                && Spend(inventory, double.PositiveInfinity) == HuntingGunFireState.Unavailable
                && inventory.Ammo == 2, "Non-finite clock input cannot consume stock");
            inventory.SetAmmo(HuntingGunId.HandAlpha, -5);
            Check(inventory.Ammo == 0 && new HuntingGunKit(-10).Ammo == 0, "Negative stock is clamped at zero");
            Check(HuntingGunKit.PelletCount(HuntingGunId.ScatterAlpha) == 7
                && HuntingGunKit.PelletCount(HuntingGunId.StunScatterBeta) == 7, "Native scatter handler evaluates center plus six jitter samples");
            Debug.Log($"[Wildlife][GunContracts] PASS {checks} checks. Special-effect/native-ID parity remains unverified.");
            return checks;
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Gun Effects (Play Mode)")]
        public static void ValidateGunPlayMenu() => ValidateGunPlay();

        public static int ValidateGunPlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play and start a hunt first.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (input == null || spawner == null || clock == null) throw new InvalidOperationException("A hunting scene is required.");
            using var scope = new HuntingLoadoutValidationScope(input.GetComponent<HuntingRopeCapture>());
            var area = spawner.area;
            var originals = area.Animals.ToArray();
            var point = area.GetSpawnPoints(WildlifeHabitat.Land).First();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float scale = Time.timeScale, hour = clock.hour, originalPadding = input.pickPaddingPixels;
            HuntingWildlifeAgent actor = null;
            int checks = 0;
            void Check(bool ok, string label)
            {
                if (!ok) throw new InvalidOperationException(label);
                checks++;
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 12; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                actor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                var target = actor.GetComponent<HuntingCaptureTarget>();
                var kit = new HuntingGunKit(10, new System.Random(173));
                float hp = target.Hp;
                Check(Hit(kit, target, HuntingGunId.HandAlpha) && actor.IsShotStopped && target.Hp == hp,
                    "An ordinary shot stops movement without damaging capture HP");
                Check(Hit(kit, target, HuntingGunId.SleepAlpha)
                    && actor.FatigueTicks == 8 * (actor.FatigueMaximumTicks / 10) && !actor.IsFieldSleeping && target.Hp == hp,
                    "The sleep gun sets native fatigue80%, retaining the initial shot stop rather than fixed sleep");
                Check(Hit(kit, target, HuntingGunId.StunBeta) && actor.IsShotStopped && !actor.IsFieldStunned,
                    "The stun gun queues paralysis after the native shot stop");
                typeof(HuntingWildlifeAgent).GetMethod("ClearShotStop", Private).Invoke(actor, null);
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(actor.IsFieldStunned, "Pending paralysis begins after the shot stop expires");
                HuntingRopeValidation.Step(actor, 30);
                Check(!actor.IsFieldStunned, "Native paralysis expires within its20-29second range");

                int StopRemaining() => (int)typeof(HuntingWildlifeAgent).GetProperty("GunStopTicksRemaining", Private).GetValue(actor);
                int StopAccumulated() => (int)typeof(HuntingWildlifeAgent).GetProperty("GunStopAccumulatedTicks", Private).GetValue(actor);
                void ClearStop() => typeof(HuntingWildlifeAgent).GetMethod("ClearShotStop", Private).Invoke(actor, null);
                target.gunResistanceClass = 1;
                ClearStop();
                Check(Hit(kit, target, HuntingGunId.HandAlpha) && StopRemaining() == 60 && StopAccumulated() == 60,
                    "The first alpha impact initializes both native stop counters to60");
                HuntingRopeValidation.Step(actor, .5f);
                Check(StopRemaining() == 30 && StopAccumulated() == 60,
                    "Thirty elapsed updates decrease only the remaining timer");
                Check(Hit(kit, target, HuntingGunId.HandAlpha) && StopRemaining() == 120 && StopAccumulated() == 120,
                    "A repeat impact resets the timer to the full accumulated120ticks, not90");
                for (int repeat = 0; repeat < 20; repeat++) Hit(kit, target, HuntingGunId.HandBeta);
                Check(StopRemaining() == 900 && StopAccumulated() == 900, "Repeated gun stops saturate at the native900tick cap");
                ClearStop();
                target.stunResistanceClass = 1; target.sleepResistanceClass = 3;
                Check(Hit(kit, target, HuntingGunId.StunAlpha) && Hit(kit, target, HuntingGunId.SleepAlpha),
                    "A later immune sleep hit still replaces the prior stun outcome");
                HuntingRopeValidation.Step(actor, StopRemaining() / 60f);
                Check(actor.IsShotStopped && StopRemaining() == 0 && !actor.IsFieldStunned,
                    "The final common decrement reaches zero while the immune-sleep state9 still owns that update");
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(!actor.IsShotStopped && !actor.IsFieldStunned, "The next native transition expires the immune sleep stop without starting the replaced stun");
                ClearStop();
                Check(Hit(kit, target, HuntingGunId.StunAlpha) && Hit(kit, target, HuntingGunId.HandAlpha),
                    "A later normal impact overwrites the pending stun with native fast-walk");
                HuntingRopeValidation.Step(actor, StopRemaining() / 60f);
                Check(actor.IsShotStopped && StopRemaining() == 0 && !actor.IsFieldStunned,
                    "The overwritten normal-gun outcome waits through the state9 zero-counter update");
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(!actor.IsFieldStunned && actor.IsFastWalking && !actor.IsCaptureAttemptActive,
                    "Normal gun follow-up enters fast-walk without forcing a refuge escape");

                Canvas.ForceUpdateCanvases();
                var aim = FindAim(input, false);
                var blockedAim = FindAim(input, true);
                var time = Time.timeAsDouble;
                int stock = kit.Ammo;
                Check(kit.Fire(input, new Vector2(float.NaN, aim.y), time).State == HuntingGunFireState.InvalidAim
                    && kit.Ammo == stock, "Non-finite aim cannot consume ammunition");
                Check(kit.Fire(input, input.targetCamera.pixelRect.min - Vector2.one * 10, time).State == HuntingGunFireState.InvalidAim
                    && kit.Ammo == stock, "Off-viewport aim cannot consume ammunition");
                Check(kit.Fire(input, blockedAim, time).State == HuntingGunFireState.InvalidAim
                    && kit.Ammo == stock, "A pointer over the HUD cannot fire or consume ammunition");
                Time.timeScale = 0;
                Check(kit.Fire(input, aim, time).State == HuntingGunFireState.Unavailable && kit.Ammo == stock,
                    "Paused gameplay cannot spend a cartridge");
                Time.timeScale = 1;
                kit.Select(HuntingGunId.ScatterAlpha);
                // Deliberately overlap every valid pellet sample with one target;
                // this exercises duplicate-event suppression through actual Fire.
                input.pickPaddingPixels = 100000;
                target.gunResistanceClass = 1;
                typeof(HuntingWildlifeAgent).GetMethod("ClearShotStop", Private).Invoke(actor, null);
                var shot = kit.Fire(input, aim, time);
                Check(!actor.IsShotStopped && (int)typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private).GetValue(actor) == 46,
                    "Fire queues event46 and does not apply a gun impact before the native actor tick");
                HuntingRopeValidation.Step(actor, 1f / 60);
                int stoppedTicks = (int)typeof(HuntingWildlifeAgent).GetProperty("GunStopTicksRemaining", Private).GetValue(actor);
                input.pickPaddingPixels = originalPadding;
                Check(shot.Target == target && stoppedTicks == 59,
                    "Overlapping scatter pellets apply one60-tick stop, whose receipt update immediately decrements the parent timer to59");
                Check(shot.Fired && kit.Ammo == 9 && kit.PendingProjectileCount == 0,
                    $"A native scatter trigger consumes one cartridge and queues at most one impact per animal: state={shot.State}, ammo={kit.Ammo}, pending={kit.PendingProjectileCount}, message={shot.Message}");
                kit.CancelPending();
                Check(kit.PendingProjectileCount == 0, "Consumed native event slots leave no projectile collision queue");
                HuntingRopeValidation.Step(actor, StopRemaining() / 60f);
                Check(actor.IsShotStopped && StopRemaining() == 0,
                    "The actual scatter stop retains state9 through its final parent decrement");
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(!actor.IsShotStopped, "The next actual transition completes the scatter gun stop before the HP fixture begins");
                Check(target.ApplyFieldDamage(10000) > 0 && target.Hp == 0 && !target.IsReadyForCollection
                    && actor.IsCaptureAttemptActive,
                    "Field damage depletes HP and enters the actual capture-attempt state8 without creating READY");
                for (int tick = 0; tick < 15; tick++) HuntingRopeValidation.Step(actor, 1f / 60);
                Check(actor.IsNativeReadyTransitionActive && !target.IsReadyForCollection,
                    "The native state10 timer reaches zero without permitting collection in the same update");
                HuntingRopeValidation.Step(actor, 1f / 60);
                Check(target.IsReadyForCollection && !actor.IsNativeReadyTransitionActive
                    && !Hit(kit, target, HuntingGunId.HandAlpha) && !Hit(kit, target, HuntingGunId.SleepAlpha),
                    "Only the actual state11 READY entry rejects further normal and sleep gun effects");
                Debug.Log($"[Wildlife][GunEffects] PASS {checks} checks. Actual Fire queue, targeting guards, cadence and READY rejection completed; this does not establish full NDS parity.");
                return checks;
            }
            finally
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                foreach (var original in originals) if (original != null) area.Register(original);
                clock.hour = hour; clock.timeRunning = running; clock.ApplyLighting();
                input.pickPaddingPixels = originalPadding;
                Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Field Placement (Play Mode)")]
        public static void ValidateFieldPlacementMenu() => ValidateFieldPlacement();

        public static int ValidateFieldPlacement()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play and start a hunt first.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (input == null || clock == null) throw new InvalidOperationException("A hunting scene is required.");
            var capture = input.GetComponent<HuntingRopeCapture>();
            using var scope = new HuntingLoadoutValidationScope(capture);
            var originalGear = capture.FieldGear;
            var area = input.area;
            var originals = area.Animals.ToArray();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float scale = Time.timeScale, hour = clock.hour;
            var fixture = new GameObject("FieldPlacementValidation") { hideFlags = HideFlags.DontSave };
            var gear = fixture.AddComponent<HuntingFieldGear>();
            int checks = 0;
            void Check(bool ok, string label)
            {
                if (!ok) throw new InvalidOperationException(label);
                checks++;
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 12; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                gear.Initialize(area, input.curvedWorld);
                var points = area.GetSpawnPoints(WildlifeHabitat.Land);
                var point = points.First(p => area.IsSegmentSafe(p, p));
                gear.SetStock(HuntingFieldItemKind.Meat, 2);
                Check(!gear.TryPlace(HuntingFieldItemKind.Meat, new Vector3(float.NaN, 0, 0), point, out var result)
                    && result == HuntingFieldPlacementResult.InvalidSurface && gear.Remaining(HuntingFieldItemKind.Meat) == 2,
                    "Invalid world coordinates cannot consume a field item");
                Check(gear.TryPlace(HuntingFieldItemKind.Meat, point, point, out result)
                    && result == HuntingFieldPlacementResult.Placed && gear.Remaining(HuntingFieldItemKind.Meat) == 1
                    && gear.PlacedCount == 1, "Successful placement consumes one item");
                gear.SetStock(HuntingFieldItemKind.PoisonMeat, 2);
                Check(!gear.TryPlace(HuntingFieldItemKind.PoisonMeat, point, point, out result)
                    && result == HuntingFieldPlacementResult.Overlap && gear.Remaining(HuntingFieldItemKind.PoisonMeat) == 2,
                    "Different item types cannot overlap, and rejected placement preserves stock");
                gear.Tick(gear.ItemLifetimeSeconds + .1f);
                Check(gear.PlacedCount == 1 && gear.Remaining(HuntingFieldItemKind.Meat) == 1,
                    "Uneaten native food survives60seconds without refunding its stock");
                gear.ClearPlacedItems();

                gear.SetStock(HuntingFieldItemKind.LightAlpha, 2);
                gear.SetNativeMapVariant(0);
                Check(gear.TryPlace(HuntingFieldItemKind.LightAlpha, point, point, out result)
                    && gear.Remaining(HuntingFieldItemKind.LightAlpha) == 1, "Daytime light placement is permitted by the native controller");
                clock.hour = 22;
                Check(!gear.NativeLightPulseEnabled && !gear.TryPlace(HuntingFieldItemKind.LightBeta, point, point, out result)
                    && result == HuntingFieldPlacementResult.CapacityFull, "Light activation retains its entry-map snapshot and only one light can exist");
                for (int tick = 0; tick < 4859; tick++) gear.Tick(1f / 60);
                Check(gear.PlacedCount == 1, "Light remains active through update4859 even with emission disabled");
                gear.Tick(1f / 60);
                Check(gear.PlacedCount == 0, "Light expires exactly at its native4860update lifetime");
                gear.ClearPlacedItems();
                clock.hour = 12;

                gear.SetStock(HuntingFieldItemKind.NormalAlpha, 2);
                Check(!gear.TryPlace(HuntingFieldItemKind.NormalAlpha, point, point, out result)
                    && result == HuntingFieldPlacementResult.WireTooShort && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == 2,
                    "A zero-length wire is rejected without consuming stock");
                bool placed = false;
                Vector3 start = default, end = default;
                foreach (var candidate in points)
                {
                    for (int direction = 0; direction < 12 && !placed; direction++)
                    {
                        float angle = direction * Mathf.PI / 6;
                        var aim = candidate + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * gear.WireLength(HuntingFieldItemKind.NormalAlpha);
                        if (!gear.TryPreviewWire(HuntingFieldItemKind.NormalAlpha, candidate, aim, out var preview)) continue;
                        if (!gear.TryPlace(HuntingFieldItemKind.NormalAlpha, candidate, aim, out result)) continue;
                        start = candidate; end = preview; placed = true;
                    }
                    if (placed) break;
                }
                Check(placed && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == 1 && gear.PlacedCount == 1,
                    "A valid wire consumes one item after its full segment is validated");
                Vector3 center = (start + end) * .5f, along = end - start;
                var across = new Vector3(-along.z, 0, along.x).normalized;
                Check(!gear.BlocksMovement(center - across, center + across, .1f)
                    && gear.IsWireStartOccupied(center), "Wire response is resolved at the actual native movement candidate, without a pre-emptive capsule barrier; overlapping placement remains blocked");
                gear.ClearPlacedItems();
                Check(gear.PlacedCount == 0 && gear.Remaining(HuntingFieldItemKind.NormalAlpha) == 1
                    && !gear.BlocksMovement(center - across, center + across, .1f),
                    "End-of-hunt cleanup clears collision and preserves spent inventory");
                Debug.Log($"[Wildlife][FieldPlacement] PASS {checks} checks. Field item catalog/tuning still require native verification.");
                return checks;
            }
            finally
            {
                gear.ClearPlacedItems();
                UnityEngine.Object.DestroyImmediate(fixture);
                if (originalGear != null) originalGear.Initialize(area, input.curvedWorld);
                foreach (var original in originals) if (original != null) area.Register(original);
                clock.hour = hour; clock.timeRunning = running; clock.ApplyLighting();
                Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
