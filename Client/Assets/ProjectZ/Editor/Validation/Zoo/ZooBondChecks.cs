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
                CheckPhotoAlbum(path + ".album");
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

        static void CheckPhotoAlbum(string folder)
        {
            string first = Path.Combine(folder, "1.jpg"), next = Path.Combine(folder, "2.jpg");
            string staging = next + ".tmp";
            var image = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                Expect(!ZooPhotoAlbum.Files(folder).Any(), "animal with no album");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(staging, image.EncodeToJPG(93));
                Expect(!ZooPhotoAlbum.Files(folder).Any(), "unfinished photo is not listed");
                File.Copy(staging, first);
                Expect(Path.GetFileName(ZooPhotoAlbum.Files(folder).Single()) == "1.jpg", "one saved photo");
                File.Move(staging, next);
                Expect(ZooPhotoAlbum.Files(folder).Count() == 2, "new photo visible after publishing");
                File.Delete(first);
                Expect(Path.GetFileName(ZooPhotoAlbum.Files(folder).Single()) == "2.jpg", "removed photo no longer counted");
                Debug.Log("ZL_PLAYER_ALBUM PASS | missing, staged, published and removed player photos");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(image);
                File.Delete(first);
                File.Delete(next);
                File.Delete(staging);
                if (Directory.Exists(folder)) Directory.Delete(folder);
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
            store.Data.version = 13;
            var oldMeter = store.Data.animals.Single();
            oldMeter.needs.fullnessAt = now - 60;
            oldMeter.needs.foodSeconds = 60 * 120;
            Expect(store.Save(), "v13 food meter fixture");
            store.Load();
            var converted = store.Data.animals.Single().needs;
            Expect(!store.Recovered && converted.fullnessAt == now &&
                converted.foodSeconds == 60 * ZooAnimal.SecondsPerPoint - ZooAnimal.SecondsPerPoint / 2,
                "v13 migration preserves both 60% and half an interval to the next drop");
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
            var guide = new ZooFieldGuide(store.Data);
            int rabbit = actors[0].speciesId;
            Expect(guide.SpeciesCount() == 1 && guide.Record(rabbit).Collected == 6 &&
                grades.All(g => guide.SpeciesCount(g) == 1 && guide.Record(rabbit, g).Caught == 1),
                "a gift and five wild grades share one collection entry");
            var rare = guide.Record(rabbit, ZooRarity.Rare);
            var legendary = guide.Record(rabbit, ZooRarity.Legendary);
            Expect(legendary.Adopted == 1 && legendary.Collected == 1 && legendary.Owned == 0 &&
                legendary.Resident == null && rare.Resident == actors[2] && rare.FirstCatch.HasValue,
                "adoption preserves discovery and filtering selects the correct resident and catch date");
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
            const long bondCost = ZooStore.BondCost * 36000L;
            store.Data.goldUnits = bondCost - 1;
            Expect(!store.BondWith(a, ZooBondAction.Ball) && a.affection == 5 && a.lastPlayAt == 0 &&
                store.Data.goldUnits == bondCost - 1, "no debt or cooldown with insufficient funds");
            store.Data.goldUnits = gold + 3 * bondCost;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Expect(!store.BondWith(a, ZooBondAction.Snack) && a.affection == 5 && a.lastMealAt == prevMeal &&
                    a.lastSnackAt == 0 && store.Data.goldUnits == gold + 3 * bondCost, "snack and payment roll back");
                Expect(!store.RenameAnimal(a, "라라") && a.name == "보리" && a.namedByPlayer &&
                    !store.RenameAnimal(actors[1], "나비") && !actors[1].namedByPlayer && actors[1].name == original &&
                    a.affection == 5 && actors[1].affection == 0 && store.Data.diamonds == 20,
                    "rename rolls back the name, ownership flag, bond and payment");
            }
            Expect(store.BondWith(a, ZooBondAction.Snack) && a.Fullness(now) == 100 &&
                   !store.BondWith(a, ZooBondAction.Snack) && !store.BondWith(a, ZooBondAction.Ball) &&
                   store.Data.goldUnits == gold + 2 * bondCost && a.affection == 7 && a.petted && !a.fed, "shared cooldown");
            store.Load();
            Expect(!store.Recovered && !store.BondWith(a, ZooBondAction.Ball) && !store.RenameAnimal(a, "라라") &&
                store.Data.diamonds == 20, "stale animal rejected");
            a = Returns()[0];
            Expect(a.name == "보리" && a.namedByPlayer && a.petted && a.affection == 7 &&
                   Returns()[1].affection == 0 && store.Data.departures.Single().rarity == ZooRarity.Legendary, "individual persistence");
            now += 20 * ZooVisits.SecondsPerMinute;
            a.affection = 99;
            Expect(a.BondRemaining(ZooBondAction.Snack, now) == 10 * ZooVisits.SecondsPerMinute && !store.BondWith(a, ZooBondAction.Ball),
                "snack locks both activities for thirty minutes");
            now += 10 * ZooVisits.SecondsPerMinute;
            Expect(store.BondWith(a, ZooBondAction.Ball) && a.affection == 100 && store.Data.goldUnits == gold + bondCost &&
                a.BondRemaining(ZooBondAction.Snack, now) == 20 * ZooVisits.SecondsPerMinute, "ball locks both for twenty minutes");
            now += 20 * ZooVisits.SecondsPerMinute;
            Expect(store.BondWith(a, ZooBondAction.Snack) && a.affection == 100 && store.Data.goldUnits == gold,
                "snack unlock and bond cap");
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
            CheckNeeds(store, Returns()[0], path, ref now);
        }

        static void CheckNeeds(ZooStore store, ZooAnimal resident, string path, ref long now)
        {
            const int hour = ZooVisits.SecondsPerHour;
            var park = store.Data;
            park.parkOpened = true;
            park.goldUnits = 100 * 36000L;
            var forest = ZooKeeperFeed.For(HabitatEnvironment.Forest, 1);
            var grass = ZooKeeperFeed.For(HabitatEnvironment.Grassland, 1);
            var fine = ZooKeeperFeed.For(HabitatEnvironment.Grassland, 2);
            var prime = ZooKeeperFeed.For(HabitatEnvironment.Grassland, 3);
            Expect(ZooKeeperFeed.All.Select(f => f.Sku).Distinct().Count() == 9 &&
                ZooKeeperFeed.All.All(f => ZooKeeperFeed.For(f.Environment, f.Grade) == f) &&
                new[] {grass, fine, prime}.Select(f => f.Price).SequenceEqual(new[]{10,15,20}) &&
                new[] {grass, fine, prime}.Select(f => f.FullnessGain).SequenceEqual(new[]{5,10,20}), "regional feed catalogue");
            Expect(park.keeperFeed == 0 && !store.BuyKeeperFeed(forest, 11) && !store.BuyKeeperFeed(forest, 0) &&
                !store.BuyKeeperFeed(null) && !store.BuyKeeperFeed(prime, int.MaxValue), "keeper feed requires a purchase");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Expect(!store.BuyKeeperFeed(forest, 10) && park.goldUnits == 100 * 36000L && park.FeedCount(forest) == 0 &&
                    park.feedAvailableAt.All(t => t == 0), "feed stock and wallet roll back together");
            Expect(store.BuyKeeperFeed(forest, 10) && park.Gold == 0 && park.FeedCount(forest) == 10 &&
                park.CompatibleFeed(HabitatEnvironment.Grassland) == 0, "ten forest portions do not feed a grassland resident");
            park.visits.playSeconds = 0;
            Expect(!park.AnimalsAsleep, "awake in the morning");
            park.visits.playSeconds = 11 * 60 * ZooVisits.SecondsPerMinute;
            Expect(park.AnimalsAsleep, "sleep at closing");
            park.goldUnits = 2 * ZooStore.BondCost * 36000L;
            string beforeSleep = JsonUtility.ToJson(park);
            Expect(!store.BondWith(resident,ZooBondAction.Ball) && !store.BondWith(resident,ZooBondAction.Snack) &&
                !store.Tend(resident,false) && beforeSleep == JsonUtility.ToJson(park),
                "no fees, bond or cooldowns when asleep");
            park.goldUnits = 0;
            park.visits.playSeconds = (23 * 60 - 1) * ZooVisits.SecondsPerMinute;
            Expect(park.AnimalsAsleep, "still asleep at 07:59");
            park.visits.playSeconds += ZooVisits.SecondsPerMinute;
            Expect(!park.AnimalsAsleep && !park.visits.OpenNow, "wake at 08:00 before the gates open");
            resident.needs.foodSeconds = 36 * ZooAnimal.SecondsPerPoint;
            resident.needs.fullnessAt = now;
            now += ZooVisits.SecondsPerDay;
            park.visits.playSeconds = ZooVisits.SecondsPerDay;
            store.AdvanceAnimalNeeds(0, park.visits.playSeconds, now);
            Expect(!park.AnimalsAsleep && resident.Fullness(now) == 12 && resident.HasDung && resident.Sick(park.visits.playSeconds) &&
                park.DungCount == 1 && park.AnimalCondition(now) < 100 && store.Save(), "a day without food");
            store.Load();
            park = store.Data;
            var residentId = resident.id;
            resident = park.animals.Single(a => a.id == residentId);
            Expect(!store.Recovered && park.FeedCount(forest) == 10 && resident.HasDung &&
                resident.needs.x == resident.x && resident.needs.z == resident.z, "pile position, illness and feed survive reload");
            var originalX = resident.x;
            resident.x += .2f;
            var seconds = park.visits.playSeconds;
            now += ZooVisits.SecondsPerDay;
            park.visits.playSeconds += ZooVisits.SecondsPerDay;
            store.AdvanceAnimalNeeds(seconds, park.visits.playSeconds, now);
            Expect(resident.needs.x == originalX && resident.needs.x != resident.x, "a pile stays where it was dropped");
            resident.x = originalX;
            Expect(!store.Tend(resident, true) && resident.Fullness(now) == 0 && park.FeedCount(forest) == 10,
                "personal feeding requires a compatible portion");
            park.goldUnits = 10 * 36000L;
            Expect(store.BuyKeeperFeed(grass), "buy one portion for direct feeding");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Expect(!store.Tend(resident, true) && resident.Fullness(now) == 0 && park.FeedCount(grass) == 1,
                    "restore the direct portion and fullness together on failure");
            Expect(store.Tend(resident, true) && resident.Sick(park.visits.playSeconds) && park.FeedCount(forest) == 10 &&
                park.FeedCount(grass) == 0 && resident.Fullness(now) == 5 && resident.Fullness(now + hour - 1) == 5 &&
                resident.Fullness(now + hour) == 4, "direct feeding gives five points without clearing a dirty habitat");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Expect(!store.CleanDung(resident) && resident.HasDung && park.Gold == 0, "cleanup rolls back");
            Expect(store.CleanDung(resident) && !store.CleanDung(resident) && park.Gold == ZooStore.DungReward &&
                !resident.Sick(park.visits.playSeconds), "one cleanup reward and recovery");
            // This fixture migrated from v5, which already granted the original staff office.
            Expect(park.installed.Count(kind => kind == MapFacilityKind.StaffOffice) == 1,
                "the migrated park already owns one staff office");
            Expect(store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)) && store.OpenRecruitment(resident.habitatId, 0),
                "prepare a keeper");
            var keeper = park.applicants[0];
            keeper.grade = 1;
            keeper.specialty = HabitatEnvironment.Forest;
            park.goldUnits += keeper.DailyWage * 36000L;
            Expect(store.HireCandidate(keeper), "assign a keeper");
            long lastMeal = resident.lastMealAt;
            seconds = park.visits.playSeconds;
            now += 6 * hour;
            park.visits.playSeconds += 6 * hour;
            store.AdvanceAnimalNeeds(seconds, park.visits.playSeconds, now);
            Expect(!resident.HasDung && park.Gold == ZooStore.DungReward && store.AutoCare(out int skipped) &&
                skipped == 0 && resident.lastMealAt == lastMeal, "keepers clean without a bonus and cannot feed without stock");
            Expect(park.FeedCount(forest) == 10 && store.BuyKeeperFeed(grass), "buy one matching meal");
            now += 10 * ZooVisits.SecondsPerMinute;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Expect(!store.AutoCare(out _) && park.FeedCount(grass) == 1 && resident.lastMealAt == lastMeal,
                    "failed automatic feeding restores the portion");
            Expect(store.AutoCare(out int served) && served == 1 && park.FeedCount(grass) == 0 && resident.lastMealAt > lastMeal &&
                store.AutoCare(out int repeated) && repeated == 0, "one purchased portion feeds exactly once");
            park.goldUnits = 35 * 36000L;
            park.keeperFeed = 1; // Remaining universal ration from an earlier save.
            Expect(store.BuyKeeperFeed(fine) && store.BuyKeeperFeed(prime) && park.Gold == 0, "buy both grades");
            now += 30 * ZooVisits.SecondsPerMinute;
            Expect(store.AutoCare(out _) && park.FeedCount(prime) == 0 && park.FeedCount(fine) == 0 &&
                park.keeperFeed == 0 && resident.Fullness(now) == 40, "one visit uses all three compatible portions when hungry");
            store.Load();
            park = store.Data;
            resident = park.animals.Single(a => a.id == residentId);
            Expect(!store.Recovered && resident.Fullness(now) == 40 && resident.Fullness(now + hour / 2) == 39 &&
                park.CompatibleFeed(HabitatEnvironment.Waterside) == 0, "full meal and consumed legacy stock survive reloading");
            now += 6 * hour;
            Expect(store.AutoCare(out int empty) && empty == 0 && park.FeedCount(fine) == 0 && resident.Fullness(now) == 34,
                "no phantom refill after all compatible portions were used");
            now += 6 * hour;
            Expect(store.AutoCare(out _) && park.keeperFeed == 0 && resident.Fullness(now) == 28 &&
                park.FeedCount(forest) == 10, "legacy feed cannot be reused and regional stocks remain isolated");
            // Move to the next morning for the manual top-ups.
            park.visits.playSeconds = 3 * ZooVisits.SecondsPerDay;
            // No round was due after the last load, so advance the fixture's snapshot
            // explicitly before writing the legacy meal timestamp.
            park.Settle(now);
            // A pre-meter save only knew the last meal and its original duration.
            resident.lastMealAt = resident.needs.keeperMeal = now - 2700;
            resident.needs.feedGrade = 3;
            resident.needs.fullnessAt = resident.needs.foodSeconds = 0;
            park.goldUnits = 110 * 36000L;
            Expect(store.Save(), "legacy fullness fixture");
            store.Load();
            park = store.Data;
            resident = park.animals.Single(a => a.id == residentId);
            Expect(!store.Recovered && resident.Fullness(now) == 50 && resident.Fullness(now + hour) == 49,
                "retain old 90-minute half-full meal and decay at the new rate");
            now += hour / 2;
            Expect(store.BuyKeeperFeed(grass, 11) && store.Tend(resident, true) && resident.Fullness(now) == 55 &&
                resident.Fullness(now + hour / 2) == 54, "a partial interval survives another meal");
            for (int i = 0; i < 9; i++) Expect(store.Tend(resident, true), "manual top up");
            Expect(resident.Fullness(now) == 100 && !store.Tend(resident, true) && park.FeedCount(grass) == 1,
                "a full animal cannot waste another ration");
            store.Load();
            resident = store.Data.animals.Single(a => a.id == residentId);
            Expect(!store.Recovered && resident.Fullness(now + hour / 2) == 99 && store.Data.FeedCount(grass) == 1,
                "partial decay and remaining stock survive a reload");
            Debug.Log("ZL_ANIMAL_NEEDS PASS | feed costs, automatic care, shared bond cost, sleep, illness, saved piles, cleanup and rollback");
        }
    }
}
