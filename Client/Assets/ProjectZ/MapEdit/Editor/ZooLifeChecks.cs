using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reject = ProjectZ.MapEdit.ZooHerd.Reject;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooLifeChecks
    {
        static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Zoo life: " + detail);
        }

        [MenuItem("Tools/Project Z/Map/Validate Zoo Life")]
        public static void Run()
        {
            ZooMainChecks.Run();
            ZooPlacementChecks.Run();
            var scene = SceneManager.GetSceneByPath(ZooMainChecks.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ZooMainChecks.ScenePath, OpenSceneMode.Additive);
            var sandbox = EditorSceneManager.NewPreviewScene();
            string path = Path.Combine(Application.temporaryCachePath, "ZooLifeChecks-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var camera = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ZooMapView>()).Single();
                var fields = new SerializedObject(camera);
                T Get<T>(string field) where T : UnityEngine.Object
                {
                    var value = fields.FindProperty(field).objectReferenceValue as T;
                    Require(value, field);
                    return value;
                }
                var species = new ZooSpecies(Get<WildlifeCatalog>("zooCatalog"), Get<TextAsset>("zooTable"));
                Require(Get<AnimationClip>("rabbitEat").length > 0 && Get<AnimationClip>("rabbitGreet").length > 0, "rabbit actions");
                Require(Get<Texture2D>("rabbitPicture").width >= 256, "portrait");
                Require(species.SpeciesCount == 142 && species.ModelCount == 15, "species and models");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectZ/MapEdit/Maps/ZooMap_Main.prefab");
                var map = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, sandbox)).GetComponent<ZooMap>();
                ZooWalkwayChecks.Run(map);
                TestTickets(map, species, path + ".tickets");
                TestPark(map, species, path);
                TestClock(species);
                TestShelter(map, species, path + ".shelter");
                TestReturns(map, species, path + ".returns");
                Require(Resources.Load<Texture2D>("ZooPortraits"), "animal portraits");
                Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == "Assets/ProjectZ/MapEdit/Scene/HuntingGround.unity"), "hunting scene");
                Debug.Log("Zoo life PASS | 142 species, 15 models, starter, placement, obstacles, save recovery, edits, income, shifts & hunt transfer");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(sandbox);
                if (opened) EditorSceneManager.CloseScene(scene, true);
                foreach (var suffix in new[] { "", ".bak", ".damaged", ".tmp" })
                {
                    File.Delete(path + suffix);
                    File.Delete(path + ".returns" + suffix);
                    File.Delete(path + ".shelter" + suffix);
                    File.Delete(path + ".tickets" + suffix);
                }
            }
        }

        static void TestPark(ZooMap map, ZooSpecies species, string path)
        {
            ZooStore Read()
            {
                var result = new ZooStore(path, species, map.GetHabitats());
                result.Load();
                return result;
            }
            var store = Read();
            var data = store.Data;
            var first = data.animals.Single();
            Require(data.Gold == 0 && data.starterGranted && first.prefabKey == "Rabbit" && !first.Exhibited, "starter");
            Require(Read().Data.animals.Single().id == first.id, "duplicate starter");
            var model = new ZooPlacement(map);
            model.Restore(store);
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var locked = herd.Pens.First(p => !p.Region.initiallyUnlocked);
            var spot = herd.Suggest(first, grass);
            var other = species.Create(first.speciesId, "보리", HabitatEnvironment.Forest);
            Require(other.id != first.id && other.name != first.name, "individual identity");
            Require(herd.Check(other, locked, spot) == Reject.Ownership, "ownership");
            Require(herd.Check(first, locked, spot) == Reject.Locked, "locked");
            data.animals.Add(other);
            Require(herd.Check(other, grass, spot) == Reject.Environment, "environment");
            other.allowed = first.allowed.ToArray();
            Require(herd.Check(first, grass, spot + Vector3.right * 45) == Reject.Space, "outside fence");
            Require(!grass.Fits(spot, 100), "body radius");
            Require(herd.Place(first, grass, spot) == Reject.None, "place");
            int cap = grass.Region.capacity;
            grass.Region.capacity = 1;
            Require(herd.Check(other, grass, spot) == Reject.Capacity, "capacity before collision");
            Require(herd.Check(first, grass, spot) == Reject.None, "own space");
            grass.Region.capacity = cap;
            Require(herd.Check(other, grass, spot) == Reject.Space, "body collision");
            data.animals.Remove(other);
            Require(store.Save(), "write");
            var tile = map.GetSurfaceTiles().First(t => t.level == 0 && t.kind == MapTileKind.Decoration &&
                model.CheckRoad(t.coordinate, false) == Problem.None);
            Require(model.Road(tile.coordinate, false) == Problem.None && Read().Data.edits.Single().Cell == tile.coordinate, "save path");
            Require(model.Undo() && Read().Data.edits.Count == 0, "save undo");
            // A simulated write error must leave the world and its history untouched.
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Require(model.Road(tile.coordinate, false) == Problem.Storage && !model.CanUndo &&
                    !model.IsRoad(tile.coordinate) && data.edits.Count == 0, "failed layout save");
                Require(herd.Place(other, grass, spot) == Reject.Ownership, "invalid animal");
                var newSpot = grass.Cells.First(c => (c-spot).magnitude > .4f && herd.Free(first, grass, c));
                Require(herd.Place(first, grass, newSpot) == Reject.Save && first.Offset == spot, "failed animal save");
            }
            Require(store.Save(), "restore writes");
            File.WriteAllText(path, "{broken");
            var recovered = Read();
            var animal = recovered.Data.animals.Single();
            Require(recovered.Recovered && animal.id == first.id && animal.Offset == spot && animal.Exhibited, "corrupt snapshot recovery");
            Require(recovered.Save() && Read().Data.animals.Single().id == first.id, "republish backup");
            File.WriteAllText(path, "{}");
            File.WriteAllText(path + ".bak", "{}");
            bool failed = false;
            try { Read(); }
            catch (InvalidDataException) { failed = true; }
            Require(failed && File.ReadAllText(path) == "{}", "unreadable state preserved");
        }

        static void TestReturns(ZooMap map, ZooSpecies species, string path)
        {
            ZooStore Read()
            {
                var s = new ZooStore(path, species, map.GetHabitats());
                s.Load();
                return s;
            }
            var doc = new HuntingCaptureArchive.Document { version = 1, hunts = new() };
            var hunt = new HuntingCaptureArchive.Hunt { id = "first", animals = new() };
            doc.hunts.Add(hunt);
            foreach (var id in new[] { "nds_013", "nds_013", "nds_009", "nds_020", "animal_rabbit", "unknown" })
                hunt.animals.Add(new HuntingCaptureArchive.Animal { animalId = id, capacityCost = 8 });
            var store = Read();
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.Import(doc, out _) && store.Data.animals.Count == 1, "rollback failed import");
            Require(store.Import(doc, out int skipped) && skipped == 1, "read current and earlier animal IDs");
            store = Read();
            var list = store.Data.animals;
            Require(list.Count == 6 && list.Count(a => a.pending) == 5, "restore arrivals");
            Require(list[1].id != list[2].id && list[1].speciesId == list[2].speciesId &&
                list[1].captureIndex == 0 && list[2].captureIndex == 1, "duplicate species in one hunt");
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var forest = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Forest);
            var shore = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Waterside);
            Require(!herd.Open(forest) && !herd.IsOpen(forest), "no auto purchase");
            Require(herd.Place(list[1], grass, grass.Centre + Vector3.right * 100) == Reject.Space && list[1].pending, "retain rejected catch");
            Require(herd.Place(list[1], grass, herd.Suggest(list[1], grass)) == Reject.None && !list[1].pending, "place directly");
            Require(store.Admit(list[2], 1) && !store.Admit(list[3], 1) && list[3].pending, "shelter capacity");
            store.Data.goldUnits = 300 * 36000L;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Require(!herd.Open(shore) && !herd.IsOpen(shore) && store.Data.Gold == 300, "failed expansion");
                Require(!store.Admit(list[3], 5) && list[3].pending, "failed admission");
                Require(herd.Place(list[5], grass, herd.Suggest(list[5], grass)) == Reject.Save && list[5].pending, "failed arrival placement");
            }
            Require(herd.Open(forest) && !herd.Open(forest) && herd.Open(shore) && store.Data.Gold == 0, "pay once for each habitat");
            Require(herd.Place(list[3], forest, herd.Suggest(list[3], forest)) == Reject.None, "place in forest");
            Require(herd.Place(list[4], shore, herd.Suggest(list[4], shore)) == Reject.None, "place on shore");
            store = Read();
            Require(store.Import(doc, out _) && store.Data.animals.Count == 6 && store.Data.animals.Count(a => a.pending) == 1 &&
                store.Data.animals[2].Sheltered && store.Data.animals[1].id == list[1].id, "idempotent import after placement and shelter");
            doc.hunts.Add(new HuntingCaptureArchive.Hunt { id = "second", animals = new() { hunt.animals[0] } });
            Require(store.Import(doc, out _) && Read().Data.animals.Count == 7, "same index on another hunt");
        }

        static void TestShelter(ZooMap map, ZooSpecies species, string path)
        {
            int checks = 0;
            void Check(bool ok, string msg) { Require(ok, msg); checks++; }
            long clock = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => clock);
            store.Load();
            var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new() };
            var hunt = new HuntingCaptureArchive.Hunt { id = "shelter", endedUtc = "2026-12-12T00:00:00Z", animals = new() };
            foreach (int id in new[] { 8, 8, 8, 8, 8, 8, 8 })
                hunt.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{id:D3}" });
            archive.hunts.Add(hunt);
            Check(store.Import(archive, out _), "import");
            ZooAnimal Catch(int index) => store.Data.animals.Single(a => a.huntId == hunt.id && a.captureIndex == index);
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.First(p => p.Region.initiallyUnlocked);
            Check(Catch(0).firstCatch && !Catch(1).firstCatch, "first catch excludes starter");
            // Simulate the previous format, which had no admission dates.
            store.Data.version = 1;
            Catch(0).pending = false;
            Check(store.Save(), "save legacy fixture");
            clock += 86400;
            store.Load();
            Check(store.Data.version == 3 && Catch(0).Sheltered && Catch(0).Remaining(clock) == 43200, "legacy grace period");
            Check(Catch(1).pending && Catch(1).Remaining(clock) == 43200, "pending is untimed");
            clock += 3600;
            var first = Catch(0);
            var point = herd.Suggest(first, pen);
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(herd.Place(first, pen, point) == Reject.Save && first.Sheltered && first.Remaining(clock) == 39600, "rollback paused timer");
            Check(herd.Place(first, pen, point) == Reject.None && !first.Sheltered && first.shelterUsed == 3600, "pause on exhibit");
            clock += 86400;
            store.Load();
            Check(Catch(0).Remaining(clock) == 39600, "exhibition freezes remaining time");
            Check(store.Admit(Catch(1), 5) && store.Admit(Catch(0), 5) && !store.Admit(Catch(0), 5), "readmission");
            Check(store.Data.ShelterQueue.First() == Catch(0), "shortest remaining first");
            Check(store.Data.Gold == 0 && store.Data.Ticket == 0, "no passive revenue");
            Check(!store.Data.Tend(pen.Region.habitatId, true, clock) && Catch(0).affection == 0, "shelter has no care or income");
            foreach (int i in new[] { 2, 3, 4 }) Check(store.Admit(Catch(i), 5), "shelter slot");
            Check(!store.Admit(Catch(5), 5) && Catch(5).pending, "full shelter preserves catch");
            long balance = store.Data.goldUnits;
            clock += 39599;
            var lateOffer = store.Offer(Catch(0));
            Check(lateOffer != null && Catch(0).Remaining(clock) == 1 && store.Expire(out var none) && none.Length == 0, "last second");
            clock++;
            Check(herd.Place(Catch(0), pen, point) == Reject.Expired && store.Adopt(lateOffer, true) == ZooAdoptionResult.Expired, "expiry wins ties");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Expire(out _) && store.Data.departures.Count == 0 && Catch(0).Sheltered, "rollback failed expiry");
            Check(store.Expire(out var expired) && expired.Length == 1 && expired[0].firstCatch, "one exit");
            Check(store.Expire(out none) && none.Length == 0 && store.Data.goldUnits == balance, "no duplicate and no payout");
            Catch(1).locked = true;
            Check(store.Save(), "store lock");
            clock += 3600;
            store.Load();
            Check(store.ExpiredOnLoad.Length == 4 && store.Data.departures.Count == 5, "offline expiry including locked");
            store.Load();
            Check(store.ExpiredOnLoad.Length == 0 && store.Data.goldUnits == balance, "offline expiry only once");
            Check(store.Import(archive, out _) && store.Data.animals.Count == 3, "escaped animals stay gone");
            var record = store.Data.RecordFor(8);
            Check(record.firstDate == hunt.endedUtc && record.caught == 7 && record.escaped == 5 && record.owned == 3, "history after expiry");
            var a = Catch(5);
            var offer = store.Offer(a);
            a.locked = true;
            Check(store.Offer(a) == null && store.Adopt(offer) == ZooAdoptionResult.Locked, "lock even after opening offer");
            a.locked = false;
            Check(store.Admit(a, 5) && store.Adopt(offer) == ZooAdoptionResult.NotOwned, "stale offer after transfer");
            offer = store.Offer(a);
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(store.Adopt(offer) == ZooAdoptionResult.SaveFailed && a.Sheltered && store.Data.animals.Contains(a) &&
                    store.Data.goldUnits == balance && store.Data.departures.Count == 5, "rollback adoption");
            Check(store.Adopt(offer) == ZooAdoptionResult.Completed && store.Adopt(offer) == ZooAdoptionResult.NotOwned, "double confirm");
            Check(store.Data.goldUnits == balance + offer.Rule.Gold * 36000L, "one payment");
            Check(store.Adopt(store.Offer(Catch(6))) == ZooAdoptionResult.Completed, "adopt directly from pending");
            var starter = store.Data.animals.Single();
            var starterOffer = store.Offer(starter);
            Check(store.Adopt(starterOffer) == ZooAdoptionResult.NeedsConfirmation &&
                store.Adopt(starterOffer, true) == ZooAdoptionResult.Completed, "explicit consent for starter");
            store.Load();
            Check(store.Import(archive, out _) && store.Data.animals.Count == 0 && store.Data.starterGranted, "empty zoo is a valid save");
            Check(store.Data.RecordFor(8).caught == 7 && store.Data.RecordFor(8).owned == 0, "empty zoo history");
            var again = new HuntingCaptureArchive.Hunt { id = "next", endedUtc = "2026-12-14T00:00:00Z", animals = new() };
            var available = HuntingSpeciesTable.Load().Profiles.Keys.ToList();
            var rare = available.First(i => species.Rule(i).Rarity == ZooRarity.Rare);
            var epic = available.First(i => species.Rule(i).Rarity == ZooRarity.Epic);
            foreach (int id in new[] { 8, 13, rare, epic, epic })
                again.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{id:D3}" });
            archive.hunts.Add(again);
            Check(store.Import(archive, out _) && !store.Data.animals[0].firstCatch, "later hunt preserves first catch");
            var zebra = store.Data.animals[1];
            Check(herd.Place(zebra, pen, herd.Suggest(zebra, pen)) == Reject.None, "place returned resident");
            long previous = store.Data.Gold;
            clock += 3600;
            var quote = store.Offer(zebra);
            Check(store.Adopt(quote) == ZooAdoptionResult.NeedsConfirmation && store.Adopt(quote, true) == ZooAdoptionResult.Completed, "first catch extra confirmation");
            Check(store.Data.Gold == previous + quote.Rule.Gold && store.Data.Ticket == 0, "ticket bonus stops at handoff");
            var special = store.Offer(store.Data.animals.Last());
            Check(!special.Animal.firstCatch && store.Adopt(special) == ZooAdoptionResult.NeedsConfirmation &&
                store.Adopt(special, true) == ZooAdoptionResult.Completed, "epic confirmation for repeat catch");
            store.Load();
            Check(store.Import(archive, out _) && store.Data.RecordFor(13).firstDate == again.endedUtc &&
                store.Data.RecordFor(13).adopted == 1 && store.Data.RecordFor(13).owned == 0, "adoptions stay final");
            Debug.Log("ZL_SHELTER PASS " + checks + " lifecycle checks");
        }

        static void TestTickets(ZooMap map, ZooSpecies species, string path)
        {
            int checks = 0;
            void Check(bool ok, string why) { Require(ok, why); checks++; }
            long now = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            store.Load();
            var s = store.Data;
            var v = s.visits;
            var a = s.animals.Single();
            Check(s.Ticket == 0 && s.Gold == 0, "zero base price");
            v.Arrive(0, 1);
            Check(store.Issue(0, 0, 2, out int free) && free == 0 && v.admissions == 2, "free family");
            string grass = map.GetHabitats().First(h => h.initiallyUnlocked).habitatId;
            a.habitatId = grass;
            Check(s.Ticket == 1 && s.TicketFor(grass) == 1, "first animal");
            var second = species.Starter();
            second.habitatId = grass;
            s.animals.Add(second);
            var keys = HuntingSpeciesTable.Load().Profiles.Keys.ToList();
            Check(keys.Count == 142 && keys.All(i => species.Rule(i).Ticket > 0), "species ticket values");
            var epic = species.Create(keys.First(id => species.Rule(id).Rarity == ZooRarity.Epic), "special");
            s.animals.Add(epic);
            Check(s.Ticket == 2, "duplicates and unplaced");
            epic.habitatId = grass;
            Check(s.Ticket == 2 + species.Rule(epic.speciesId).BaseTicket + 2, "epic additive");
            int fare = s.Ticket;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Issue(0, 2, 1, out _) && v.issued == 2 && s.Gold == 0, "ticket rollback");
            Check(store.Issue(0, 2, 1, out int paid) && paid == fare && s.Gold == fare, "counter payment");
            Check(!store.Issue(0, 2, 1, out _) && !store.Issue(0, 3, 2, out _), "double and overbook");
            Check(store.Admit(epic,5) && s.Ticket == 2, "no shelter contribution");
            Check(store.Adopt(store.Offer(second), true) == ZooAdoptionResult.Completed && s.Ticket == 1, "adoption");
            long cash = s.Gold;
            now += 86400;
            s.Settle(now);
            Check(s.Gold == cash && s.Ticket == 1, "no idle income");
            store.Load();
            s = store.Data; v = s.visits;
            Check(s.Gold == cash && v.issued == 3 && v.ticketRevenue == fare && !store.Issue(0,2,1,out _), "reload idempotency");
            Check(!store.UpgradePort(), "insufficient balance");
            s.goldUnits = 500L * 36000;
            Check(store.UpgradePort() && v.port == 2 && v.ship == 1 && s.Gold == 460, "port next voyage");
            v.Arrive(1, 2);
            Check(!store.Issue(0,3,1,out _) && store.Issue(1,0,8,out _) && s.Gold == 468, "second ship");
            Check(store.UpgradePort() && !store.UpgradePort() && v.port == 3 && s.Gold == 308, "maximum port");
            var paths = new ZooWalkways(map, new ZooPlacement(map));
            var cell = paths.Sites.First();
            Check(!store.BuildKiosk(paths, new Vector2Int(800,800)), "off road kiosk");
            Check(store.BuildKiosk(paths, cell) && !store.BuildKiosk(paths, cell) && s.Gold == 296, "one shop per cell");
            var k = v.kiosks.Single();
            Check(k.WillBuy(24) && !k.WillBuy(25) && store.Sell(k) && k.revenue == 1, "level 1");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.UpgradeKiosk(k) && !store.Sell(k) && k.revenue == 1 && s.Gold == 297 && k.level == 1, "retail rollback");
            Check(store.UpgradeKiosk(k) && k.WillBuy(44) && !k.WillBuy(45) && store.Sell(k,2) && s.Gold == 266, "level 2");
            Check(store.UpgradeKiosk(k) && !store.UpgradeKiosk(k) && k.WillBuy(64) && !k.WillBuy(65) && store.Sell(k), "level 3");
            store.Load();
            Check(store.Data.Gold == 179 && store.Data.visits.port == 3 && store.Data.visits.ShopRevenue == 8 &&
                store.Data.visits.kiosks.Single().cell == cell && store.Data.visits.kiosks.Single().orders == 4, "shop persistence");
            store.Data.version = 2;
            Check(store.Save(), "v2 fixture");
            now += 86400;
            store.Load();
            Check(store.Data.version == 3 && store.Data.Gold == 179 && store.Data.Ticket == 1 && store.Data.visits.port == 1, "v2 preserves wallet, no passive income");
            Debug.Log("ZL_TICKETS PASS " + checks);
        }

        static void TestClock(ZooSpecies species)
        {
            const long now = 1000000;
            const string id = "grass";
            var s = ZooState.Start(species, now);
            s.animals.Single().habitatId = id;
            Require(s.Ticket == 1 && s.Tend(id, true, now) && !s.Tend(id, true, now), "first care");
            Require(s.Tend(id, false, now) && s.Ticket == 1 && !s.Tend(id, true, now + 599), "full care");
            Require(s.Ticket == 1 && s.animals.Single().affection == 1, "expiry");
            s.Settle(now + 3600);
            Require(s.Gold == 0, "care does not issue tickets");
            s.Settle(now);
            Require(s.Gold == 0 && s.settledAt == now + 3600, "clock regression");
            s.keeperHabitat = id;
            s.shiftOrigin = s.settledAt;
            s.Care(id).until = s.shiftOrigin + 600;
            Require(!s.OnDuty(id, s.shiftOrigin + 43200) && s.OnDuty(id, s.shiftOrigin + 86400), "shift boundaries");
            s.Settle(s.shiftOrigin + 2*86400);
            Require(s.Gold == 0, "no income during offline duty");
        }
    }
}
