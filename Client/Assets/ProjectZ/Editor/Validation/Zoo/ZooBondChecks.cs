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
                Debug.Log("Zoo bond PASS | 80/10/5/4/1, legacy migration, catch archive, sale, paid naming bonus, snack, toy, cooldowns and rollback");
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
            var prices = actors.Select(store.ShelterFee).ToArray();
            Expect(prices[0] > 0 && prices.Zip(prices.Skip(1), (a,b) => b > a).All(increases => increases),
                "admission fee increases by grade");
            int currentLevel = store.Data.zooLevel;
            int[] payouts = actors.Select(store.AdoptionGold).ToArray();
            store.Data.zooLevel += 10;
            Expect(actors.Select(store.AdoptionGold).SequenceEqual(payouts) &&
                payouts.SequenceEqual(new[] {10, 15, 20, 30, 50}), "same rabbit pays by grade, independent of park level");
            var points = new[] {0, 5, 10, 15, 20};
            var both = new ZooSetEffects(5, 5);
            for (int i = 0; i < grades.Length; i++)
            {
                var grade = grades[i];
                int chance = ZooFeedPass.ChanceFor(grade, default);
                Expect(chance == 40 + points[i] && ZooFeedPass.ChanceFor(grade, both) == chance + 20 &&
                    ZooFeedPass.ChanceFor(grade, both, true) == 100, "per-recipient odds, fixed sets and VIP");
                Expect(!new ZooFeedPass().TryBuy("pen", 1, 0, chance) &&
                    new ZooFeedPass().TryBuy("pen", 2, chance - 1, chance) &&
                    !new ZooFeedPass().TryBuy("pen", 2, chance, chance), "exact purchase threshold and level gate");
                Expect(store.Offer(actors[i]).Rule.Gold == payouts[i] && actors[i].NamingBonus == 5,
                    "preview and first name bonus");
                Expect(Mathf.Approximately(ZooGrades.SizeMultiplier(grade), 1f + i * .03f) &&
                    (i == 0 || ZooGrades.CaptureMultiplier(grade) > ZooGrades.CaptureMultiplier(grades[i-1])),
                    "size and capture difficulty increase");
            }
            var profiles = HuntingSpeciesTable.Load().Profiles;
            foreach (var id in profiles.Keys)
            {
                var rule = species.Rule(id);
                int last = 0;
                foreach (var grade in grades)
                {
                    var quote = rule.ForGrade(grade);
                    Expect(quote.Gold > last && quote.BaseGold == rule.BaseGold &&
                        quote.ForGrade(ZooRarity.Common).Gold == rule.BaseGold &&
                        quote.ForGrade(grade).Gold == quote.Gold, "price multiplier applies once per profile");
                    last = quote.Gold;
                }
            }
            Debug.Log($"ZL_GRADE_ECONOMY PASS | {profiles.Count} profiles, 5 grades, pricing, purchase odds, VIP and sets");
            store.Data.zooLevel = currentLevel;
            long initialFunds = store.Data.goldUnits;
            store.Data.goldUnits = prices[0] * 36000L - 1;
            Expect(!store.Admit(actors[0], 5) && actors[0].pending &&
                store.Data.goldUnits == prices[0] * 36000L - 1, "underfunded admission never changes owner or wallet");
            store.Data.goldUnits = initialFunds;
            var offer = store.Offer(actors[4]);
            Expect(offer.ExtraCheck && store.Adopt(offer) == ZooAdoptionResult.NeedsConfirmation, "legendary extra check");
            Expect(store.Adopt(offer, true) == ZooAdoptionResult.Completed &&
                store.Data.goldUnits == initialFunds + payouts[4] * 36000L &&
                store.Data.departures.Single().gold == payouts[4], "confirmed transfer matches grade and offer");
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.First(p => p.Region.initiallyUnlocked);
            var a = actors[0];
            Expect(!store.BondWith(a, ZooBondAction.Snack), "no bonding in transit");
            Expect(herd.Place(a, pen, herd.Suggest(a, pen)) == ZooHerd.Reject.None, "place animal");
            Expect(store.Tend(a, false) && a.petted, "partial normal care");
            long gold = store.Data.goldUnits;
            string original = a.name;
            store.Data.diamonds = 9;
            Expect(!store.RenameAnimal(a, "보리") && store.Data.diamonds == 9 && a.name == original &&
                !a.namedByPlayer && a.affection == 0, "insufficient gems preserve default name, bond and wallet");
            store.Data.diamonds = 30;
            Expect(!store.RenameAnimal(a, "<b>test</b>") && !store.RenameAnimal(a, "   ") &&
                !store.RenameAnimal(a, "1234567890123") && !store.RenameAnimal(a, original) &&
                !store.RenameAnimal(actors[4], "나비") && store.Data.diamonds == 30 &&
                a.name == original && !a.namedByPlayer && a.affection == 0, "invalid, unchanged and adopted names cost nothing");
            Expect(store.RenameAnimal(a, "  보리  ") && a.name == "보리" && a.namedByPlayer &&
                a.affection == 5 && a.NamingBonus == 0 && store.Data.diamonds == 20 && store.Data.goldUnits == gold,
                "first name grants five bond for exactly ten gems");
            Expect(!store.RenameAnimal(a, " 보리 ") && !store.RenameAnimal(a, "보리".Normalize(System.Text.NormalizationForm.FormD)) &&
                store.Data.diamonds == 20 && a.affection == 5, "equivalent names cannot be charged twice");
            long prevMeal = a.lastMealAt;
            now += 60;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Expect(!store.BondWith(a, ZooBondAction.Snack) && a.affection == 5 && a.lastMealAt == prevMeal &&
                    a.lastSnackAt == 0, "snack rolls back");
                Expect(!store.RenameAnimal(a, "라라") && a.name == "보리" && a.namedByPlayer &&
                    !store.RenameAnimal(actors[1], "나비") && !actors[1].namedByPlayer && actors[1].name == original &&
                    a.affection == 5 && actors[1].affection == 0 && store.Data.diamonds == 20,
                    "rename rolls back the name, ownership flag, bond and payment");
            }
            Expect(store.BondWith(a, ZooBondAction.Snack) && a.Fullness(now) == 100 &&
                   !store.BondWith(a, ZooBondAction.Snack) && store.BondWith(a, ZooBondAction.Ball) &&
                   !store.BondWith(a, ZooBondAction.Ball) && a.affection == 8 && a.petted && !a.fed, "separate cooldowns");
            store.Load();
            Expect(!store.Recovered && !store.BondWith(a, ZooBondAction.Ball) && !store.RenameAnimal(a, "라라") &&
                store.Data.diamonds == 20, "stale animal rejected");
            a = Returns()[0];
            Expect(a.name == "보리" && a.namedByPlayer && a.petted && a.affection == 8 &&
                   Returns()[1].affection == 0 && store.Data.departures.Single().rarity == ZooRarity.Legendary, "individual persistence");
            now += 1200;
            a.affection = 99;
            Expect(a.BondRemaining(ZooBondAction.Snack, now) == 600 &&
                store.BondWith(a, ZooBondAction.Ball) && a.affection == 100, "ball unlock");
            now += 600;
            Expect(store.BondWith(a, ZooBondAction.Snack) && a.affection == 100, "snack unlock and bond cap");
            var second = Returns()[1];
            store.Data.goldUnits += store.ShelterFee(second) * 36000L;
            Expect(store.Admit(second, 1) && store.Data.goldUnits == gold &&
                second.Sheltered && store.RenameAnimal(second, "나비") &&
                second.name == "나비" && second.affection == 5 && a.name == "보리" && store.Data.diamonds == 10,
                "rename one sheltered animal");
            Expect(store.RenameAnimal(a, "라라") && a.affection == 100 && store.Data.diamonds == 0 &&
                !store.RenameAnimal(second, "다래"), "repeat rename charges the exact remaining balance");
            store.Load();
            var saved = Returns();
            Expect(!store.Recovered && saved[0].name == "라라" && saved[1].name == "나비" && saved[1].Sheltered && saved[1].affection == 5 &&
                saved[2].name == original && !saved[2].namedByPlayer && store.Data.diamonds == 0 &&
                store.Data.goldUnits == gold, "individual names and payment survive reloading the same park");
            store.Data.diamonds = 20;
            Expect(store.RenameAnimal(saved[1], "다래") && saved[1].affection == 5 && store.Data.diamonds == 10,
                "a second paid name cannot repeat the bonus after reloading");
            var arrival = saved[2];
            arrival.affection = 98;
            Expect(arrival.pending && arrival.NamingBonus == 2 && store.RenameAnimal(arrival, "별이") &&
                arrival.affection == 100 && store.Data.diamonds == 0, "arrival preview and awarded bond respect the cap");
            store.Load();
            Expect(!store.Recovered && Returns()[2].pending && Returns()[2].name == "별이" && Returns()[2].affection == 100,
                "bond and name survive before placement");
        }
    }
}
