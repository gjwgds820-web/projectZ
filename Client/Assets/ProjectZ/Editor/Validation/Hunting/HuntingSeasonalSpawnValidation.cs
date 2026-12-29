using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingSeasonalSpawnValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static bool Regional(HuntingWildlifeSpawner spawner) => spawner.useNativeSpecies &&
            HuntingShop.Ground(spawner.nativeMapVariant & ~1) != null;

        static bool LegacyCounts(int variant, long minute, int leaders, int total)
        {
            int expected = HuntingEncounterTable.Load().GetRow(variant, minute).BasePopulation;
            return leaders == expected && total >= expected && total <= expected * 2 - 1;
        }

        internal static bool MatchesPlan(HuntingWildlifeSpawner spawner, long minute,
            IReadOnlyList<HuntingWildlifeSpawner.SpawnChoice> plan)
        {
            int leaders = plan.Count(p => !p.isAdditional);
            if (!Regional(spawner)) return LegacyCounts(spawner.nativeMapVariant, minute, leaders, plan.Count);
            var window = HuntingGroundTable.Load().For(spawner.nativeMapVariant, minute);
            var models = plan.Select(p => p.animal.PrefabKey).ToArray();
            return leaders == models.Distinct().Count() && window.Matches(models) &&
                plan.All(p => p.draw.TotalWeight == 100 && window.Entries.Any(e =>
                    e.Model == p.animal.PrefabKey && e.ProfileId == p.animal.NativeSpeciesId && e.Chance == p.draw.Weight));
        }

        internal static bool MatchesActors(HuntingWildlifeSpawner spawner, long minute)
        {
            if (spawner.Spawned.Count != spawner.BasePopulation + spawner.AdditionalPopulation) return false;
            if (!Regional(spawner)) return LegacyCounts(spawner.nativeMapVariant, minute, spawner.BasePopulation, spawner.Spawned.Count);
            var window = HuntingGroundTable.Load().For(spawner.nativeMapVariant, minute);
            var profiles = HuntingSpeciesTable.Load();
            var ids = spawner.Spawned.Select(a => a.GetComponent<HuntingCaptureTarget>().NativeSpeciesId).ToArray();
            return ids.Distinct().Count() == spawner.BasePopulation &&
                ids.All(id => window.Entries.Any(e => e.ProfileId == id)) &&
                window.Matches(ids.Select(id => profiles.Get(id).VisualPrefabKey));
        }

        internal sealed class DepartureFixture : IDisposable
        {
            public readonly GameObject root;
            public readonly HuntingDayNightCycle clock;
            public readonly HuntingSession session;
            public readonly HuntingRopeCapture capture;
            public readonly HuntingWildlifeSpawner spawner;
            public readonly HuntingWildlifeArea area;
            public DepartureFixture(HuntingWildlifeSpawner source)
            {
                // StartHunt discovers participants through FindObjectsByType, which excludes
                // DontSave objects. Use ordinary scene visibility and dispose synchronously.
                root = new GameObject("DepartureFailureFixture");
                root.SetActive(false);
                SceneManager.MoveGameObjectToScene(root, source.gameObject.scene);
                clock = root.AddComponent<HuntingDayNightCycle>(); clock.hour = 12;
                session = root.AddComponent<HuntingSession>();
                typeof(HuntingSession).GetField("saveReturnedAnimals", Private).SetValue(session, false);
                area = root.AddComponent<HuntingWildlifeArea>();
                area.map = source.area.map;
                area.obstacleClearance = source.area.obstacleClearance;
                area.maxStepHeight = source.area.maxStepHeight;
                area.extraSeaWidth = source.area.extraSeaWidth;
                area.deepSeaDistance = source.area.deepSeaDistance;
                area.navigationHeight = source.area.navigationHeight;
                area.fleeSpeedMultiplier = source.area.fleeSpeedMultiplier;
                area.refugeRoot = source.area.refugeRoot;
                var input = root.AddComponent<HuntingCaptureInput>();
                var sourceInput = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
                input.area = area;
                input.targetCamera = sourceInput != null ? sourceInput.targetCamera : Camera.main;
                input.curvedWorld = sourceInput != null ? sourceInput.curvedWorld : null;
                typeof(HuntingCaptureInput).GetField("session", Private).SetValue(input, session);
                capture = root.AddComponent<HuntingRopeCapture>();
                typeof(HuntingSession).GetField("capture", Private).SetValue(session, capture);
                spawner = root.AddComponent<HuntingWildlifeSpawner>();
                spawner.area = area; spawner.catalog = source.catalog; spawner.tableJson = source.tableJson;
                spawner.huntingSession = session; spawner.nativeMapVariant = source.nativeMapVariant;
                spawner.fixedSeed = 111; spawner.logSpawnDetails = false;
                root.SetActive(true);
            }
            public void Dispose() { if (root != null) UnityEngine.Object.DestroyImmediate(root); }
        }

        [MenuItem("Tools/Project Z/Hunting/Validate Departure Failure Recovery (Play Mode)")]
        public static void ValidateDepartureFailures()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter HuntingGround Play mode first.");
            var source = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            if (source == null || source.area == null || source.catalog == null || source.tableJson == null)
                throw new InvalidOperationException("HuntingGround wildlife setup is required.");
            var checks = new List<string>();
            void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks.Add("PASS " + message); }
            float previousScale = Time.timeScale;
            bool previousPause = EditorApplication.isPaused;
            int liveCount = source.Spawned.Count, liveRegistered = source.area.Animals.Count;
            var liveClock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            double liveMinutes = liveClock != null ? liveClock.TotalMinutes : 0;
            var discardedRoots = new List<GameObject>();
            var invalidTable = new TextAsset("{broken") { hideFlags = HideFlags.DontSave };
            try
            {
                EditorApplication.isPaused = true;
                Time.timeScale = 1;
                using (var fixture = new DepartureFixture(source))
                {
                    double initialMinutes = fixture.clock.TotalMinutes;
                    float assignedHour = fixture.session.DepartureHour;
                    var gearRngField=typeof(HuntingFieldGear).GetField("nativeRandom",Private);
                    object initialGearRng=gearRngField.GetValue(fixture.capture.FieldGear);
                    int initialGearVariant=fixture.capture.FieldGear.NativeMapVariant;
                    bool initialLightFlag=fixture.capture.FieldGear.NativeLightPulseEnabled;
                    Check(fixture.session.CanStart && UnityEngine.Object
                        .FindObjectsByType<HuntingWildlifeSpawner>(FindObjectsSortMode.None).Contains(fixture.spawner),
                        "Departure fixture is ready and discoverable by the production participant search");
                    fixture.spawner.tableJson = invalidTable;
                    Check(!fixture.session.StartHunt() && !string.IsNullOrEmpty(fixture.session.StartError)
                        && fixture.session.StartError == fixture.spawner.PreparationError,
                        "Invalid table rejects departure with a visible error");
                    Check(fixture.session.Phase == HuntingSessionPhase.Preparing && fixture.clock.TotalMinutes == initialMinutes
                        && !fixture.capture.IsLoadoutLocked && !fixture.capture.CaptureCapacityLocked && fixture.spawner.Spawned.Count == 0,
                        "Plan failure preserves preparation, clock, equipment and population");
                    Check(ReferenceEquals(initialGearRng,gearRngField.GetValue(fixture.capture.FieldGear))
                        && fixture.capture.FieldGear.NativeMapVariant==initialGearVariant && fixture.capture.FieldGear.NativeLightPulseEnabled==initialLightFlag,
                        "Invalid plan cannot replace live equipment RNG or map-entry flag");
                    fixture.spawner.tableJson = source.tableJson;
                    int calls = 0;
                    Func<GameObject, Transform, GameObject> failure = (prefab, parent) =>
                    {
                        if (!discardedRoots.Contains(parent.parent.gameObject)) discardedRoots.Add(parent.parent.gameObject);
                        if (++calls == 3) throw new InvalidOperationException("Injected third-animal creation failure");
                        return UnityEngine.Object.Instantiate(prefab, parent);
                    };
                    typeof(HuntingWildlifeSpawner).GetField("SpawnFactory", Private).SetValue(fixture.spawner, failure);
                    Check(!fixture.session.StartHunt() && calls == 3 && fixture.session.StartError.Contains("third-animal"),
                        "Mid-instantiation failure reaches caller without starting the hunt");
                    Check(fixture.session.Phase == HuntingSessionPhase.Preparing && fixture.clock.TotalMinutes == initialMinutes
                        && !fixture.capture.IsLoadoutLocked && !fixture.capture.CaptureCapacityLocked,
                        "Partial creation failure preserves phase, calendar and equipment");
                    Check(ReferenceEquals(initialGearRng,gearRngField.GetValue(fixture.capture.FieldGear))
                        && fixture.capture.FieldGear.NativeMapVariant==initialGearVariant && fixture.capture.FieldGear.NativeLightPulseEnabled==initialLightFlag,
                        "Partial preparation cannot replace live equipment RNG or map-entry flag");
                    Check(fixture.spawner.enabled && fixture.spawner.Spawned.Count == 0 && fixture.area.Animals.Count == 0
                        && fixture.root.transform.Find("Spawned_Wildlife") == null
                        && discardedRoots.All(item => item == null || !item.activeInHierarchy),
                        "Partial roots and registrations are removed; spawner remains retryable");
                    typeof(HuntingWildlifeSpawner).GetField("SpawnFactory", Private).SetValue(fixture.spawner, null);
                    Check(fixture.session.StartHunt() && fixture.session.StartError == null
                        && fixture.session.Phase == HuntingSessionPhase.Hunting && fixture.session.DepartureHour == assignedHour,
                        "A valid retry keeps the same assigned hour after both prior failures");
                    Check(fixture.spawner.Spawned.Count > 0 && fixture.area.Animals.Count == fixture.spawner.Spawned.Count
                        && fixture.capture.IsLoadoutLocked && fixture.capture.CaptureCapacityLocked,
                        "Success activates the full population before locking departure");
                    object committedRng=typeof(HuntingWildlifeSpawner).GetField("sessionRandom",Private).GetValue(fixture.spawner);
                    Check(committedRng!=null && ReferenceEquals(committedRng,gearRngField.GetValue(fixture.capture.FieldGear))
                        && fixture.spawner.Spawned.All(actor=>ReferenceEquals(committedRng,typeof(HuntingWildlifeAgent).GetField("nativeRandom",Private).GetValue(actor))),
                        "Successful commit shares the same native RNG between actors and their own field equipment");
                    int committedVariant=fixture.spawner.nativeMapVariant;
                    bool committedFlag=fixture.capture.FieldGear.NativeLightPulseEnabled;float committedHour=fixture.clock.hour;
                    Check(fixture.capture.FieldGear.NativeMapVariant==committedVariant,"Commit stores the map variant used for entry");
                    fixture.clock.hour=committedHour<21?23:12;fixture.spawner.nativeMapVariant=committedVariant^1;
                    fixture.spawner.BuildPlan(WildlifeTable.Parse(source.tableJson.text),new System.Random(91),(long)initialMinutes);
                    Check(fixture.capture.FieldGear.NativeMapVariant==committedVariant && fixture.capture.FieldGear.NativeLightPulseEnabled==committedFlag,
                        "Changing current hour, Inspector variant and inspecting a plan cannot change the committed light gate");
                    fixture.clock.hour=committedHour;fixture.spawner.nativeMapVariant=committedVariant;
                    int population = fixture.spawner.Spawned.Count;
                    Check(!fixture.session.StartHunt() && fixture.spawner.Spawned.Count == population,
                        "Repeated departure cannot produce another population");
                }
                using (var fixture = new DepartureFixture(source))
                {
                    fixture.session.enabled = false;
                    typeof(HuntingWildlifeSpawner).GetMethod("ConnectSession", Private).Invoke(fixture.spawner, null);
                    Check(fixture.spawner.Spawned.Count > 0 && fixture.session.Phase == HuntingSessionPhase.Preparing
                        && !fixture.capture.IsLoadoutLocked, "Disabled session uses the existing free-play spawn path");
                }
                var nativeTable = WildlifeTable.Parse(source.tableJson.text);
                foreach (var group in nativeTable.Groups.Values) { group.Count = 100; group.Duplicates = false; }
                var adapted = source.BuildPlan(nativeTable, new System.Random(92), 0);
                Check(adapted.Count > 0, "Unused legacy counts cannot reject the active seasonal plan");
                bool legacyRejected = false;
                try { nativeTable.ValidateLegacyFixedCounts(); } catch (FormatException) { legacyRejected = true; }
                Check(legacyRejected, "Legacy no-replacement constraints remain available through an explicit validator");
                Check(source.Spawned.Count == liveCount && source.area.Animals.Count == liveRegistered
                    && (liveClock == null || liveClock.TotalMinutes == liveMinutes),
                    "Disposable fixtures leave live population and calendar unchanged; player archive saving disabled");
            }
            finally
            {
                foreach (var item in discardedRoots) if (item != null) UnityEngine.Object.DestroyImmediate(item);
                UnityEngine.Object.DestroyImmediate(invalidTable);
                Time.timeScale = previousScale;
                EditorApplication.isPaused = previousPause;
            }
            string report = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation/HuntingDepartureFailure_Unity_Validation.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(report));
            File.WriteAllText(report, "PASS: " + checks.Count + " disposable-fixture departure checks.\n"
                + "No player session completion, calendar advance or archive write.\n" + string.Join("\n", checks) + "\n");
            Debug.Log("[Hunting][Departure] PASS " + checks.Count + " failure/retry checks.");
        }

        [MenuItem("Tools/Project Z/Hunting/Validate Seasonal Spawn Plans")]
        public static void Validate()
        {
            var source = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            if (source == null || source.tableJson == null || source.area == null)
                throw new InvalidOperationException("Open HuntingGround with its wildlife spawner first.");
            var table = WildlifeTable.Parse(source.tableJson.text);
            var checks = new List<string>();
            void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks.Add("PASS " + message); }
            int originalSpawned = source.Spawned.Count;
            var originalRng = typeof(HuntingWildlifeSpawner).GetField("sessionRandom",Private).GetValue(source);
            var cursorField=typeof(NdsHuntingRandom).GetField("cursor",Private);
            var originalCursor=originalRng==null?null:(int[])((int[])cursorField.GetValue(originalRng)).Clone();
            var input=UnityEngine.Object.FindObjectsByType<HuntingCaptureInput>(FindObjectsSortMode.None).FirstOrDefault(candidate=>candidate.area==source.area);
            var gear=input!=null?input.GetComponent<HuntingRopeCapture>()?.FieldGear:null;
            var gearRngField=typeof(HuntingFieldGear).GetField("nativeRandom",Private);
            object originalGearRng=gear!=null?gearRngField.GetValue(gear):null;
            int originalMapVariant=gear!=null?gear.NativeMapVariant:0;bool originalLightFlag=gear!=null&&gear.NativeLightPulseEnabled;
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            double originalMinutes = clock != null ? clock.TotalMinutes : 0;
            int openingSeeds = source.useNativeSpecies ? 12 : 0;
            if (source.useNativeSpecies)
            {
                for (int seed = 0; seed < openingSeeds; ++seed)
                {
                    var first = source.BuildFirstHuntPlan(table, new System.Random(seed));
                    var ids = first.Select(a => a.animal.NativeSpeciesId).ToArray();
                    Check(ids.SequenceEqual(new[] { 8, 13 }),
                        $"First hunt seed {seed} has one rabbit and one zebra");
                    Check(first.All(a => a.animal.Habitat == WildlifeHabitat.Land && a.animal.CaptureRank == 1 &&
                        a.animal.RopeResistanceType == 1 && a.animal.MaxHp >= 200 && a.animal.MaxHp <= 230 &&
                        a.animal.CaptureStage == NdsCaptureStage.InTraining && !source.area.IsBeyondOriginalMap(a.position)),
                        $"First hunt seed {seed} has only beginner land animals in the playable area");
                    var start = new Vector3(first[0].group.CenterX - first[0].group.MinSpacing * .5f, 0, first[0].group.CenterZ);
                    Check(first.Take(2).All(a => HuntingWildlifeArea.HorizontalDistanceSquared(a.position, start) < 36)
                        && !ReferenceEquals(first[0].animal, first[1].animal),
                        $"First hunt seed {seed} places both animals near the opening view");
                    var path = new List<Vector3>();
                    Check(source.area.TryGetNearestRefuge(first[0].position, WildlifeRefugeKind.Cave, out var cave)
                        && source.area.TryCreateRefugeRoute(first[0].position, cave, path)
                        && path.Count > 0 && (path[path.Count - 1] - cave.point).sqrMagnitude < .001f,
                        $"First hunt seed {seed} has a walkable escape route ending inside the rock cave");
                    if (seed != 0) continue;
                    var replay = source.BuildFirstHuntPlan(table, new System.Random(seed));
                    Check(first.Select(a => (a.animal.Id, a.animal.MaxHp, a.rarity, a.position, a.yaw))
                        .SequenceEqual(replay.Select(a => (a.animal.Id, a.animal.MaxHp, a.rarity, a.position, a.yaw))),
                        "The first hunt session seed reproduces the group, stats and positions");
                }
                for (int hp = 200; hp <= 230; hp += 10)
                {
                    var grade = NdsRopeGrade.DigiAlpha;
                    var rope = new NdsRopeState(grade, NdsRopeRules.DamageRate(grade, NdsCaptureStage.InTraining, 1, hp));
                    int damage = 0;
                    for (int tick = 0; tick < 3 * NdsRopeRules.TicksPerSecond && damage < hp && !rope.IsBroken; ++tick)
                        damage += rope.Step(96 * 4096, 0, 1, false);
                    Check(!rope.IsBroken && damage >= hp, "Starter rope can exhaust opening animal with HP " + hp);
                }
                int originalGround = source.nativeMapVariant;
                try
                {
                    foreach (var ground in HuntingShop.Offers.Where(offer => offer.Ground))
                    for (int night = 0; night <= 1; night++)
                    for (int season = 0; season < NdsEncounterRules.SeasonsPerYear; season++)
                    {
                        int variant = source.nativeMapVariant = ground.Variant + night;
                        long start = (long)season * NdsEncounterRules.MinutesPerDay * NdsEncounterRules.DaysPerSeason
                            + (night == 0 ? 12 : 22) * 60;
                        var plan = source.BuildPlan(table, new System.Random(87 + variant * 4 + season), start);
                        Check(MatchesPlan(source, start, plan) && plan.All(choice =>
                            choice.animal.Habitat == choice.group.Habitat && !source.area.IsBeyondOriginalMap(choice.position)),
                            $"Ground {variant} season {season} follows its roster and each animal's spawn surface");
                    }
                }
                finally { source.nativeMapVariant = originalGround; }
            }
            for (int season = 0; season < 4; season++)
            {
                long time = season * 11520L + 600;
                for (int seed = 1; seed <= 12; seed++)
                {
                    var plan = source.BuildPlan(table, new System.Random(seed), time);
                    var repeat = source.BuildPlan(table, new System.Random(seed), time);
                    Check(MatchesPlan(source, time, plan), $"Season {season} seed {seed}: seasonal population and groups");
                    Check(plan.Count == repeat.Count && plan.Zip(repeat, (a, b) =>
                        a.animal.Id == b.animal.Id && ZooGrades.Valid(a.rarity) && a.rarity == b.rarity &&
                        a.position == b.position && a.seed == b.seed && a.yaw == b.yaw).All(x => x),
                        $"Season {season} seed {seed}: complete plan reproduces from seed");
                    for (int i = 0; i < plan.Count; i++)
                    {
                        var choice = plan[i];
                        Check(choice.animal.Habitat == choice.group.Habitat && !source.area.IsBeyondOriginalMap(choice.position),
                            $"Season {season} seed {seed} slot {i}: initial habitat and map bounds");
                        if (choice.isAdditional)
                            Check(i > 0 && (Regional(source) || !plan[i - 1].isAdditional) && choice.baseSlot == plan[i - 1].baseSlot
                                && (source.useNativeSpecies
                                    ? choice.animal.NativeSpeciesId == plan[i - 1].animal.NativeSpeciesId
                                        && (Regional(source) || choice.animal.NativeSpeciesId != NdsEncounterRules.DuplicateExcludedSpecies)
                                        && !ReferenceEquals(choice.animal,plan[i - 1].animal)
                                    : choice.animal == plan[i - 1].animal && choice.draw == plan[i - 1].draw),
                                $"Season {season} seed {seed} slot {i}: exact same species without probability reroll");
                        for (int j = 0; j < i; j++)
                        {
                            float gap = Mathf.Max(choice.group.MinSpacing, plan[j].group.MinSpacing,
                                choice.BodyRadius + plan[j].BodyRadius + .2f);
                            if (HuntingWildlifeArea.HorizontalDistanceSquared(choice.position, plan[j].position) < gap * gap)
                                throw new InvalidOperationException("Seasonal plan contains overlapping initial animals.");
                        }
                    }
                }
            }
            Check(source.Spawned.Count == originalSpawned && ReferenceEquals(originalRng,typeof(HuntingWildlifeSpawner).GetField("sessionRandom",Private).GetValue(source))
                && (originalCursor==null || originalCursor.SequenceEqual((int[])cursorField.GetValue(originalRng)))
                && (gear==null || (ReferenceEquals(originalGearRng,gearRngField.GetValue(gear))
                    && gear.NativeMapVariant==originalMapVariant && gear.NativeLightPulseEnabled==originalLightFlag))
                && (clock == null || clock.TotalMinutes == originalMinutes),
                "Plan inspection does not change live actors, calendar, RNG cursors, equipment RNG or map-entry flag");
            string report = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation/HuntingSeasonalSpawn_Unity_Validation.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(report));
            File.WriteAllText(report, $"PASS: {checks.Count} assertions across 48 seasonal and {openingSeeds} first hunt seeds.\n"
                + "Scene navigation/catalog/table integration; native species ID and separately initialized extras verified. Not a full playthrough.\n"
                + string.Join("\n", checks) + "\n");
            Debug.Log($"[Hunting][SeasonalSpawns] PASS {checks.Count} assertions across 48 seasonal and {openingSeeds} first hunt seeds.");
        }
    }
}
