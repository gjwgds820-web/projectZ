using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooBondChecks
    {
        static void Expect(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Zoo bond check failed: " + message);
        }

        [MenuItem("Tools/Project Z/Map/Validate Animal Grades and Bond")]
        public static void Run()
        {
            var scene = SceneManager.GetSceneByPath(ZooMainChecks.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ZooMainChecks.ScenePath, OpenSceneMode.Additive);
            var sandbox = EditorSceneManager.NewPreviewScene();
            string path = Path.Combine(Application.temporaryCachePath, "ZooBond-" + Guid.NewGuid().ToString("N"));
            try
            {
                var camera = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ZooMapView>()).Single();
                var fields = new SerializedObject(camera);
                var species = new ZooSpecies((WildlifeCatalog)fields.FindProperty("zooCatalog").objectReferenceValue,
                    (TextAsset)fields.FindProperty("zooTable").objectReferenceValue);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectZ/Maps/ZooMap_Main.prefab");
                var map = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, sandbox)).GetComponent<ZooMap>();
                Check(map, species, path);
                Debug.Log("Zoo bond PASS | 80/10/5/4/1, legacy migration, catch archive, sale, rename, snack, toy, cooldowns and rollback");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(sandbox);
                if (opened) EditorSceneManager.CloseScene(scene, true);
                foreach (var suffix in new[] { "", ".bak", ".damaged", ".tmp", ".hunt", ".hunt.backup", ".hunt.tmp" })
                    File.Delete(path + suffix);
            }
        }

        static void Check(ZooMap map, ZooSpecies species, string path)
        {
            var counts = Enumerable.Range(0, 100).GroupBy(ZooGrades.At).OrderBy(g => g.Key).Select(g => g.Count());
            Expect(counts.SequenceEqual(new[] {80, 10, 5, 4, 1}), "exact distribution");
            Expect(!ZooGrades.Valid(ZooRarity.Legacy) && !ZooGrades.Valid((ZooRarity)6), "valid grade range");
            long now = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            store.Load();
            store.Data.customPark = false;
            store.Data.version = 5;
            var legacy = species.Starter();
            store.Data.animals.Add(legacy);
            legacy.rarity = ZooRarity.Legacy;
            Expect(store.Save(), "legacy snapshot");
            store.Load();
            Expect(!store.Recovered && store.Data.animals.Single().rarity == species.Rule(legacy.speciesId).Rarity,
                "legacy grade preserved");
            var archive = new HuntingCaptureArchive(path + ".hunt");
            var grades = new[] {ZooRarity.Common, ZooRarity.Uncommon, ZooRarity.Rare, ZooRarity.Epic, ZooRarity.Legendary};
            var records = grades.Select(g => new HuntingRopeCapture.CaptureRecord
            {
                animalId = "nds_" + legacy.speciesId, name = "Rabbit", rarity = g, capacityCost = 1
            }).ToArray();
            Expect(archive.Append("bond-test", "HuntingGround", HuntingEndReason.Returned, records), "store hunt");
            Expect(store.Import(archive.Read(), out int skipped) && skipped == 0, "import");
            Expect(store.Import(archive.Read(), out skipped), "duplicate import");
            store.Load();
            ZooAnimal[] Returns() => store.Data.animals.Where(a => a.IsCatch).OrderBy(a => a.captureIndex).ToArray();
            var actors = Returns();
            Expect(actors.Select(a => a.rarity).SequenceEqual(grades), "archive and park grade round trip");
            Expect(actors.Select(a => a.appeal).SequenceEqual(new[] {10, 15, 20, 30, 40}), "grade scores");
            var offer = store.Offer(actors[4]);
            Expect(offer.ExtraCheck && store.Adopt(offer) == ZooAdoptionResult.NeedsConfirmation, "legendary extra check");
            Expect(store.Adopt(offer, true) == ZooAdoptionResult.Completed, "confirmed transfer");
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.First(p => p.Region.initiallyUnlocked);
            var a = actors[0];
            Expect(!store.BondWith(a, ZooBondAction.Snack), "no bonding in transit");
            Expect(herd.Place(a, pen, herd.Suggest(a, pen)) == ZooHerd.Reject.None, "place animal");
            Expect(store.Tend(a, false) && a.petted, "partial normal care");
            Expect(!store.RenameAnimal(a, "<b>test</b>") && !store.RenameAnimal(a, "   "), "invalid names rejected");
            Expect(store.RenameAnimal(a, "  보리  ") && a.name == "보리", "valid name");
            long prevMeal = a.lastMealAt;
            now += 60;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Expect(!store.BondWith(a, ZooBondAction.Snack) && a.affection == 0 && a.lastMealAt == prevMeal &&
                    a.lastSnackAt == 0, "snack rolls back");
                Expect(!store.RenameAnimal(a, "라라") && a.name == "보리", "rename rolls back");
            }
            Expect(store.BondWith(a, ZooBondAction.Snack) && a.Fullness(now) == 100 &&
                   !store.BondWith(a, ZooBondAction.Snack) && store.BondWith(a, ZooBondAction.Ball) &&
                   !store.BondWith(a, ZooBondAction.Ball) && a.affection == 3 && a.petted && !a.fed, "separate cooldowns");
            store.Load();
            Expect(!store.Recovered && !store.BondWith(a, ZooBondAction.Ball), "stale animal rejected");
            a = Returns()[0];
            Expect(a.name == "보리" && a.namedByPlayer && a.petted && a.affection == 3 &&
                   Returns()[1].affection == 0 && store.Data.departures.Single().rarity == ZooRarity.Legendary, "individual persistence");
            now += 1200;
            a.affection = 99;
            Expect(a.BondRemaining(ZooBondAction.Snack, now) == 600 &&
                store.BondWith(a, ZooBondAction.Ball) && a.affection == 100, "ball unlock");
            now += 600;
            Expect(store.BondWith(a, ZooBondAction.Snack) && a.affection == 100, "snack unlock and bond cap");
        }
    }
}
