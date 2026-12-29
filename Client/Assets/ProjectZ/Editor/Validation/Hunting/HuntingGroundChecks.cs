using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Spawn = ProjectZ.MapEdit.HuntingWildlifeSpawner.SpawnChoice;

namespace ProjectZ.MapEdit.Editor
{
    // Run without -quit. The test never opens a player's park or commits a hunt.
    [InitializeOnLoad]
    public static class HuntingGroundChecks
    {
        const string Key = "ProjectZ.Checks.HuntingGrounds";
        const string Scene = "Assets/ProjectZ/Scenes/HuntingGround.unity";
        const string Preview = "ProjectZ.ParkSample.Folder";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const int Seeds = 12;
        const int Noon = 13 * 60;

        static HuntingGroundChecks()
        {
            if (Application.isBatchMode && SessionState.GetBool(Key, false))
                EditorApplication.update += Observe;
        }

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Hunting grounds: " + reason);
        }

        // Exercise a data-only balance change without writing to a real workbook.
        internal static void CheckBalanceTable()
        {
            var source = Resources.Load<TextAsset>(HuntingGroundTable.ResourcePath);
            var doc = JsonUtility.FromJson<HuntingGroundTable.Document>(source.text);
            var current = HuntingGroundTable.Parse(source.text);
            Check(doc.Ground.Length == 6 && doc.Ground.Count(g => g.Enabled != 0) == 3, "three live and three planned maps");
            foreach (var future in doc.Ground.Where(g => g.Enabled == 0))
            {
                bool blocked = false;
                try { current.For(future.GroundId, 0); }
                catch (InvalidOperationException) { blocked = true; }
                Check(blocked && HuntingShop.Ground(future.GroundId) == null, "unreleased ground " + future.GroundId);
            }

            // A rabbit caught in Maple Forest must still live in grassland.
            var maple = doc.Ground.Single(g => g.GroundId == 2);
            maple.MinSpecies = maple.MaxSpecies = 2;
            maple.MinAnimals = maple.MaxAnimals = 5;
            maple.MinGroup = 2;
            maple.MaxGroup = 3;
            foreach (var row in doc.Encounter.Where(e => e.GroundId == 2))
            {
                int value = row.Model == "Rabbit" || row.Model == "Fox" ? 100 : 0;
                row.SpringDay = row.SpringNight = row.SummerDay = row.SummerNight =
                    row.AutumnDay = row.AutumnNight = row.WinterDay = row.WinterNight = value;
            }
            var changed = HuntingGroundTable.Parse(JsonUtility.ToJson(doc)).For(2, 0);
            var draw = changed.Draw(new System.Random(1));
            var species = HuntingSpeciesTable.Load();
            var models = draw.SelectMany(h => Enumerable.Repeat(species.Get(h.profileId).VisualPrefabKey, h.count)).ToArray();
            Check(changed.Matches(models) && models.Length == 5 && models.Contains("Rabbit") && models.Contains("Fox") &&
                ZooSpecies.EnvironmentFor("Rabbit") == ProjectZ.MapAuthoring.HabitatEnvironment.Grassland, "independent zoo habitat");
            doc.Encounter.Single(e => e.GroundId == 2 && e.Model == "Rabbit").SpringNight = 99;
            bool rejected = false;
            try { HuntingGroundTable.Parse(JsonUtility.ToJson(doc)); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "incompatible inclusion total rejected");
            Debug.Log("ZL_GROUND_BALANCE PASS | 3 future maps locked, alternate 2 species / 5 animals, 0/100 percent, independent pens and invalid totals");
        }

        public static void Run()
        {
            Check(Application.isBatchMode && !EditorApplication.isPlaying, "run in a dedicated batch editor");
            var folder = Path.Combine(Application.temporaryCachePath, "ZooPreview", Guid.NewGuid().ToString("N"));
            var state = new ZooState { starterGranted = true, firstHuntRewarded = true };
            state.visits.playSeconds = (Noon - ZooVisits.Opens) * ZooVisits.SecondsPerMinute;
            typeof(HuntingInventory).GetField("latestGround", Private).SetValue(state.hunting, 4);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "ZooMain.json"), JsonUtility.ToJson(state));
            SessionState.SetString(Preview, folder);
            SessionState.SetBool(Key, true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene);
            EditorApplication.EnterPlaymode();
        }

        static void Observe()
        {
            if (!EditorApplication.isPlaying || Time.frameCount < 10) return;
            EditorApplication.update -= Observe;
            SessionState.EraseBool(Key);
            try { Verify(); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        static void Verify()
        {
            var session = Object.FindFirstObjectByType<HuntingSession>();
            var spawner = Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var camera = Object.FindFirstObjectByType<HuntingCaptureInput>().targetCamera;
            var view = camera.GetComponent<HuntingCameraController>();
            var clock = session.GetComponent<HuntingDayNightCycle>();
            var area = spawner.area;
            var table = WildlifeTable.Parse(spawner.tableJson.text);
            Check(session.gameObject.scene.path == Scene && session.Phase == HuntingSessionPhase.Preparing &&
                !session.IsFirstHunt && session.SelectedGround == 4 && spawner.useNativeSpecies, "unlocked isolated park");
            Check(Path.GetFullPath(session.ArchivePath) ==
                Path.GetFullPath(Path.Combine(SessionState.GetString(Preview, ""), "HuntingCaptures.json")),
                "archive is isolated");
            Check(camera && camera.orthographic && view && area && area.map, "game camera and hex grid");
            clock.timeRunning = false;
            spawner.logSpawnDetails = false;
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;

            // Use the existing camera, lighting, water and curved world render callbacks.
            var previous = (camera.targetTexture, RenderTexture.active, camera.orthographicSize, view.allowMapOverview);
            var rt = RenderTexture.GetTemporary(1600, 900, 24);
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            var folder = Path.GetFullPath("Builds/References/HuntMaps");
            Directory.CreateDirectory(folder);
            void Shot(string file)
            {
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, file + ".png"), image.EncodeToPNG());
                Debug.Log($"ZL_MAP_SHOT {file} focus={view.focus:F1} zoom={camera.orthographicSize:F1} time={clock.hour:F2}");
            }

            try
            {
                camera.targetTexture = rt;
                var landscape = new List<HashSet<Vector3>>();
                var observed = new HashSet<string>();
                foreach (int ground in new[] { 0, 2, 4 })
                {
                    string name = ground == 0 ? "Meadow" : ground == 2 ? "Maple" : "Lake";
                    clock.hour = Noon / 60f;
                    view.allowMapOverview = previous.allowMapOverview;
                    camera.orthographicSize = previous.orthographicSize;
                    Check(session.TrySelectGround(ground) && session.SelectedGround == ground, $"travel to {ground}");
                    clock.ApplyLighting();
                    area.Rebuild();
                    var land = new HashSet<Vector3>(area.GetSpawnPoints(WildlifeHabitat.Land));
                    var water = area.GetSpawnPoints(WildlifeHabitat.Sea);
                    var zones = area.refugeRoot.GetComponentsInChildren<WildlifeRefugeZone>();
                    foreach (var zone in zones)
                        if (!string.IsNullOrEmpty(zone.ValidationMessage))
                            Debug.Log("ZL_MAP_ZONE " + name + " " + zone.name + " " + zone.ValidationMessage);
                    Debug.Log($"ZL_MAP_HEIGHT {name} sea={Object.FindFirstObjectByType<HuntingOceanSurface>().WaterHeight:F3} " +
                        $"land={land.FirstOrDefault().y:F3} water={water.FirstOrDefault().y:F3} candidates={water.Count}");
                    Check(land.Count > 0 && water.Count > 0 && !land.Overlaps(water), name + " habitats");
                    Check(area.Refuges.Count > 0 && area.Refuges.Count == zones.Count(z => z.isActiveAndEnabled),
                        name + " all refuge entrances remain accessible");
                    Check(landscape.TrueForAll(prior => !prior.SetEquals(land)), name + " has different walkable terrain");
                    landscape.Add(land);
                    Debug.Log($"ZL_MAP_GRID {name} land={land.Count} water={water.Count} refuges={area.Refuges.Count} focus={view.focus:F1}");
                    if (ground == 0)
                    {
                        var first = spawner.BuildFirstHuntPlan(table, new System.Random(91));
                        var route = new List<Vector3>();
                        Check(first.Count == 2 && first[0].animal.NativeSpeciesId == 8 && first[1].animal.NativeSpeciesId == 13 &&
                            area.TryGetNearestRefuge(first[0].position, WildlifeRefugeKind.Cave, out var cave) &&
                            area.TryCreateRefugeRoute(first[0].position, cave, route) && route.Count > 0, "tutorial rabbit route to cave");
                    }

                    int seed = VerifyPlans(spawner, table, ground, view.focus, observed);
                    spawner.nativeMapVariant = ground;
                    spawner.fixedSeed = seed;
                    var expected = spawner.BuildPlan(table, new System.Random(seed), Noon);
                    var prepare = typeof(HuntingWildlifeSpawner).GetMethod("TryPrepareSession", Private);
                    var activate = typeof(HuntingWildlifeSpawner).GetMethod("TryActivatePrepared", Private);
                    var inputs = new object[] { (long)Noon, null };
                    bool prepared = (bool)prepare.Invoke(spawner, inputs);
                    Check(prepared, "live preparation failed " + inputs[1]);
                    try
                    {
                        var args = new object[] { null };
                        bool active = (bool)activate.Invoke(spawner, args);
                        Check(active, "activation failed " + args[0]);
                        Check(spawner.Spawned.Count == expected.Count, name + " plan count on live field");
                        for (int i = 0; i < expected.Count; i++)
                        {
                            var animal = spawner.Spawned[i];
                            var point = animal.transform.position;
                            Check(animal.isActiveAndEnabled && animal.animalId == expected[i].animal.Id &&
                                HuntingWildlifeArea.HorizontalDistanceSquared(point, expected[i].position) < .001f &&
                                area.IsPointSafe(point, animal.habitat), name + " live animal " + i);
                            animal.animator.Update(0);
                        }
                        Debug.Log($"ZL_MAP_ANIMALS {name} seed={seed} " + string.Join(", ", expected.Select(x => x.animal.PrefabKey)));
                        Shot(name);
                        view.allowMapOverview = true;
                        camera.orthographicSize = 13;
                        view.ApplyView();
                        Shot(name + "Field");

                        // Select the most populated real cluster, without moving animals for the image.
                        Vector3 focus = expected.OrderByDescending(a => expected.Count(b =>
                                HuntingWildlifeArea.HorizontalDistanceSquared(a.position, b.position) < 65))
                            .ThenBy(a => (a.position - view.focus).sqrMagnitude).First().position;
                        view.focus = new Vector3(focus.x, 0, focus.z);
                        camera.orthographicSize = view.minZoom;
                        view.ApplyView();
                        Shot(name + "Near");

                        view.allowMapOverview = true;
                        view.focus = new Vector3(4, 0, 0);
                        camera.orthographicSize = 31;
                        view.ApplyView();
                        Shot(name + "Wide");
                        if (ground == 4)
                        {
                            view.focus = new Vector3(1, 0, 0);
                            camera.orthographicSize = 14;
                            view.ApplyView();
                            clock.hour = 16.75f;
                            clock.ApplyLighting();
                            Shot("LakeDusk");
                        }
                    }
                    finally
                    {
                        typeof(HuntingWildlifeSpawner).GetMethod("RollbackPreparedSession", Private).Invoke(spawner, null);
                    }
                    Check(spawner.Spawned.Count == 0 && area.Animals.Count == 0, name + " population cleared");
                }
                Check(session.TrySelectGround(0), "return to meadow");
                Check(observed.Count == 45, "all 45 animal models sampled");
                area.Rebuild();
                Check(landscape[0].SetEquals(area.GetSpawnPoints(WildlifeHabitat.Land)), "meadow restored after switching");
                Debug.Log($"ZL_HUNT_MAPS PASS | 3 distinct grids, {24 * Seeds} plans, {observed.Count} models sampled, first cave, live spawns, revisit");
            }
            finally
            {
                (camera.targetTexture, RenderTexture.active, camera.orthographicSize, view.allowMapOverview) = previous;
                Object.Destroy(image);
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static int VerifyPlans(HuntingWildlifeSpawner spawner, WildlifeTable table, int ground, Vector3 focus,
            HashSet<string> observed)
        {
            int best = 0, bestSeed = 1;
            var encounters = HuntingGroundTable.Load();
            for (int season = 0; season < 4; season++)
            for (int night = 0; night < 2; night++)
            {
                spawner.nativeMapVariant = ground + night;
                long minute = season * NdsEncounterRules.DaysPerSeason * NdsEncounterRules.MinutesPerDay +
                    (night == 0 ? Noon : 22 * 60);
                var window = encounters.For(ground + night, minute);
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var plan = spawner.BuildPlan(table, new System.Random(seed), minute);
                    Check(window.Matches(plan.Select(a => a.animal.PrefabKey)), "seasonal group count and eligible species");
                    if (season == 0 && night == 0)
                    {
                        int score = plan.Count(x => HuntingWildlifeArea.HorizontalDistanceSquared(x.position, focus) < 72);
                        if (score > best) { best = score; bestSeed = seed; }
                    }
                    for (int i = 0; i < plan.Count; i++)
                    {
                        Spawn a = plan[i];
                        observed.Add(a.animal.PrefabKey);
                        Check(window.Entries.Any(e => e.ProfileId == a.animal.NativeSpeciesId && e.Chance == a.draw.Weight) &&
                            a.animal.Habitat == a.group.Habitat && !spawner.area.IsBeyondOriginalMap(a.position) &&
                            spawner.area.IsPointSafe(a.position, a.animal.Habitat), $"map {ground} season {season} night {night} seed {seed} {a.animal.PrefabKey}");
                        for (int j = 0; j < i; j++)
                        {
                            Spawn b = plan[j];
                            float gap = Mathf.Max(a.group.MinSpacing, b.group.MinSpacing, a.BodyRadius + b.BodyRadius + .2f);
                            Check(HuntingWildlifeArea.HorizontalDistanceSquared(a.position, b.position) >= gap * gap,
                                "overlapping spawns");
                        }
                    }
                }
            }
            return bestSeed;
        }
    }
}
