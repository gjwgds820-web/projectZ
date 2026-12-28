using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooOpeningChecks
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Zoo opening: " + message);
        }

        public static void Run(Func<ZooMap> newMap, ZooSpecies catalog, string path)
        {
            var map = newMap();
            ZooPlacement.PrepareLand(map);
            ZooPlacement.PrepareLand(map);
            var caught = new ZooStore(path + ".catch", catalog, map.GetHabitats());
            caught.Load();
            var firstHerd = new ZooHerd(caught,catalog,map);
            var firstPen = firstHerd.Pens.Single(p => p.Region.initiallyUnlocked);
            var firstLayout = new ZooPlacement(map);
            firstLayout.Restore(caught);
            Require(firstHerd.PurchaseLand(firstPen), "first plot before a successful hunt");
            var firstItem = firstLayout.Items.Single(i => i.habitat == firstPen.Region);
            var origin = Vector2Int.zero;
            Require(firstLayout.Preview(firstItem,origin,0).valid, "first plot preview");
            using (File.Open(path + ".catch.tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                Require(firstLayout.Install(firstItem,origin,0) == Problem.Storage && !caught.Data.meadowOpen &&
                    caught.Data.landOrders.Count == 1 && caught.Data.FirstHunt, "failed first installation");
            Require(firstLayout.InstallFinished(caught, firstItem, origin, 0) == Problem.None && firstLayout.Roads.Count > 0,
                "meadow and road before hunt");
            caught.Load();
            Require(!caught.Recovered && caught.Data.meadowOpen && caught.Data.FirstHunt &&
                !caught.Data.NeedsFirstPurchase && caught.Data.Gold == 0 && !firstHerd.PurchaseLand(firstPen),
                "restart between meadow placement and first departure");
            AssertOpeningTransfer(map, catalog, path + ".catch");
            AssertFirstPair(map, catalog, path + ".catch");
            var trips = new HuntingCaptureArchive.Document { version = 1, hunts = new()
            {
                new HuntingCaptureArchive.Hunt { id = "caught", animals = new()
                    { new HuntingCaptureArchive.Animal { animalId = "nds_013", capacityCost = 1 } } }
            }};
            Require(caught.Import(trips, out int unknown) && unknown == 0 && caught.Data.animals.Count == 1 &&
                caught.Data.animals[0].huntId == "caught" && caught.Data.Gold == 0 && !caught.Data.FirstHunt,
                "first catch without a gift or gold");
            trips.hunts.Add(new HuntingCaptureArchive.Hunt { id = "later", animals = new() });
            caught.Load();
            Require(caught.Import(trips, out _) && caught.Data.animals.Count == 1 && caught.Data.Gold == 0,
                "returning empty later grants no extra animals or gold");
            AssertRetiredTransport(newMap, catalog, path + ".catch", caught, firstLayout, map);

            map = newMap();
            ZooPlacement.PrepareLand(map);

            long clock = ZooState.Now;
            var store = new ZooStore(path, catalog, map.GetHabitats(), () => clock);
            store.Load();
            store.Load();
            var state = store.Data;
            var herd = new ZooHerd(store, catalog, map);
            var plan = new ZooPlacement(map);
            plan.Restore(store);
            Require(!store.Recovered && state.FirstHunt && !herd.Pens.Any(herd.IsOpen) && state.animals.Count == 0 &&
                state.Gold == ZooState.StartingGold && state.NeedsFirstPurchase && state.diamonds == 0 && state.CaptureLimit == 2, "reset");
            Require(!plan.HasAuthoredRoads && plan.Roads.Count == 0 && !new ZooWalkways(map,plan).HasEntrance &&
                plan.Road(plan.EntryCell,false) == Problem.Locked && !map.GetSurfaceTiles().Any(t=>plan.IsRoad(t.coordinate)), "no default paths");
            Require(herd.Pens.Select(p => p.Region.habitatId).Distinct().Count() == herd.Pens.Count &&
                !map.GetSurfaceTiles().Any(t => t.habitat) &&
                plan.Items.Where(i => i.habitat).All(i => !i.Installed && !i.root.gameObject.activeSelf),
                "no duplicate slots or reserved habitat footprints");
            var doc = new HuntingCaptureArchive.Document { version = 1, hunts = new() };
            Require(store.Import(doc,out _) && state.FirstHunt, "no reward before departure");
            var starter = herd.Pens.Single(p=>p.Region.initiallyUnlocked);
            var starterItem = plan.Items.Single(i=>i.habitat==starter.Region);
            using (File.Open(path + ".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                Require(!herd.PurchaseLand(starter) && state.NeedsFirstPurchase && state.Gold==ZooState.StartingGold,"initial payment rollback");
            Require(herd.PurchaseLand(starter) && !herd.PurchaseLand(starter) && state.Gold==0 &&
                !state.NeedsFirstPurchase && state.FirstHunt && plan.SuggestLand(starterItem,Vector3.zero,out _),"buy and preview before hunt");
            store.Load();
            state=store.Data;
            Require(!store.Recovered && state.FirstHunt && state.Gold==0 && state.landOrders.Count==1,"no repeat startup cash");
            doc.hunts.Add(new HuntingCaptureArchive.Hunt { id = "first", animals = new() });
            using (File.Open(path + ".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                Require(!store.Import(doc,out _) && state.FirstHunt && state.Gold == 0 && state.animals.Count == 0, "failed return");
            Require(store.Import(doc,out _) && state.NeedsLand && !state.FirstHunt &&
                store.Import(doc,out _) && state.Gold == 0 &&
                state.animals.Count == 1 && state.animals[0].prefabKey == "Rabbit", "one starter rabbit without gold");
            Require(!store.CanBuyLand(HabitatEnvironment.Forest) && !store.CanBuyLand(HabitatEnvironment.Waterside),"later grounds locked");
            var grass = herd.Pens.Where(p => p.Region.environment == HabitatEnvironment.Grassland)
                .OrderBy(p => ZooStore.LandNumber(p.Region.habitatId)).ToList();
            int limit = ZooStore.LandLimit(HabitatEnvironment.Grassland);
            Require(grass.Count == limit && limit >= 2 && grass.Select(p => p.Gate).Distinct().Count() == grass.Count,
                "independent grassland gates");
            var orders = grass.Take(3).Concat(herd.Pens.Where(p => p.Region.environment != HabitatEnvironment.Grassland &&
                ZooStore.LandNumber(p.Region.habitatId) == 1)).ToArray();
            var gates = new Dictionary<string, Vector2Int>();
            var occupied = new HashSet<Vector2Int>();
            foreach (var pen in orders)
            {
                string id = pen.Region.habitatId;
                var item = plan.Items.Single(i => i.habitat == pen.Region);
                if (pen.Region.environment != HabitatEnvironment.Grassland && !state.hunting.HasHabitat(pen.Region.environment))
                {
                    state.zooLevel=3;
                    Require(!herd.PurchaseLand(pen),"locked before corresponding hunt");
                    while(!state.hunting.HasHabitat(pen.Region.environment))
                        Require(store.PurchaseHunting(HuntingShop.Ground(state.hunting.LatestGround+2).Key),"unlock corresponding ground");
                }
                if(pen!=starter)
                {
                    const long testBudget = 10000;
                    state.goldUnits = testBudget * 36000L;
                    Require(plan.Install(item, Vector2Int.zero, 0) == Problem.Locked, "require purchase " + id);
                    long previousTime = state.settledAt;
                    clock += 10;
                    using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                        Require(!herd.PurchaseLand(pen) && state.Gold == testBudget &&
                            state.settledAt == previousTime && !state.landOrders.Contains(id), "failed purchase rolls back " + id);
                    Require(herd.PurchaseLand(pen) && !herd.PurchaseLand(pen) &&
                        state.Gold == testBudget-herd.Cost(pen) && !herd.IsOpen(pen) &&
                        !item.Installed && !item.root.gameObject.activeSelf, "store without activating " + id);
                }
                if (pen.Region.environment == HabitatEnvironment.Grassland)
                {
                    int owned = grass.IndexOf(pen) + 1;
                    Require(store.LandOwned(HabitatEnvironment.Grassland) == owned &&
                        store.CanBuyLand(HabitatEnvironment.Grassland) == (owned < store.LandAvailable(HabitatEnvironment.Grassland)),
                        "current land limit includes stored copies");
                }
                if (pen == grass[1])
                {
                    store.Load();
                    state = store.Data;
                    Require(!store.Recovered && state.IsLandPurchased(pen.Region) && !herd.IsOpen(pen),
                        "stored duplicate survives reload");
                }
                int orientation = pen == grass[1] ? 1 : 0;
                if (gates.Count == 4)
                    Require(!store.HabitatRoom && plan.UnlockArea(0) && store.HabitatRoom,
                        "one expansion unlocks the fifth habitat");
                Require(plan.SuggestLand(item, Vector3.zero, out var target, orientation), "suggest " + id);
                var preview = plan.Preview(item, target, orientation);
                Require(preview.valid && preview.cells.Count == pen.Cells.Count && !occupied.Overlaps(preview.cells) &&
                    !preview.connection.Any(preview.cells.Contains), "free footprint with external access " + id);
                if (pen == grass[0])
                {
                    Require(preview.connection.Count > 1 && preview.connection[0] == plan.EntryCell, "route from entry");
                    using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                        Require(plan.Install(item, target, 0) == Problem.Storage && state.IsLandPurchased(pen.Region) &&
                            !herd.IsOpen(pen) && !item.Installed && plan.Roads.Count == 0 && state.edits.Count == 0,
                            "failed installation preserves purchase");
                }
                long paid = state.Gold;
                Require(plan.InstallFinished(store, item, target, orientation) == Problem.None && item.Turns == orientation && state.Gold == paid && herd.IsOpen(pen) &&
                    item.Installed && !plan.CanUndo && !plan.Undo(), "paid placement is a permanent undo boundary " + id);
                plan.SetExhibits(herd);
                occupied.UnionWith(preview.cells);
                gates.Add(id, preview.access);
                Require(plan.PenAccess(pen) == preview.access && preview.connection.All(plan.IsRoad) &&
                    preview.cells.All(c => plan.ItemAt(c) == item) &&
                    preview.cells.SetEquals(pen.Region.GetTiles().Select(t => t.coordinate)), "preview matches placement " + id);
                var walk = new ZooWalkways(map,plan);
                Require(walk.HasEntrance && walk.CanVisit(pen) && walk.Route(walk.Gate,plan.Centre(preview.access)).Count >= 2 &&
                    plan.CheckRoad(plan.EntryCell,true) == Problem.Disconnected, "connected " + id);
            }
            var permanent = plan.Roads.ToHashSet();
            var batch = new List<Vector2Int>();
            var branch = map.GetSurfaceTiles().Select(t => t.coordinate)
                .First(c => plan.PlanRoad(c, batch) == Problem.None && batch.Count > 1);
            Require(plan.LayRoute(branch) == Problem.None && plan.CanUndo, "additional road outside the paid footprint");
            var cells = plan.Roads.ToHashSet();
            int lastBatch = state.edits.FindLastIndex(e=>e.roadCount > 0);
            Require(plan.PaintPath(new[] { plan.EntryCell }, ZooPathStyle.Staff) == Problem.Restricted &&
                gates.Values.All(c => plan.PaintPath(new[] { c }, ZooPathStyle.Staff) == Problem.Restricted),
                "entry and every habitat door retain public access");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(plan.PaintPath(batch, ZooPathStyle.Staff) == Problem.Storage &&
                    batch.All(plan.IsPublicPath) && state.edits.Count == lastBatch + batch.Count,
                    "failed paving write preserves the entire public batch");
            Require(plan.PaintPath(batch, ZooPathStyle.Staff) == Problem.None &&
                batch.All(plan.IsStaffPath), "reserve a whole branch for staff");
            var restricted = new ZooWalkways(map, plan);
            Require(restricted.Route(restricted.Gate, plan.Centre(branch)).Count == 0 &&
                restricted.Staff.Route(restricted.Gate, plan.Centre(branch)).Count > 0 &&
                gates.All(g => restricted.CanVisit(herd.Pen(g.Key))), "staff branch preserves every exhibit route");
            Require(plan.PaintPath(batch, ZooPathStyle.Terracotta) == Problem.None, "paint public brick branch");
            long gold = state.Gold;
            Require(ZooStore.TestTopUps && !store.TestDiamonds(1) && store.TestDiamonds(30) && store.TestDiamonds(100) &&
                store.TestDiamonds(300) && state.Gold == gold && state.diamonds == 430,"development diamond wallet");
            using (File.Open(path + ".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                Require(!store.TestDiamonds(300) && state.diamonds == 430, "top-up rollback");
            store.Load();
            Require(!store.Recovered && store.Import(doc,out _) && store.Data.Gold == gold && store.Data.diamonds == 430,"balances on reload");
            string rotatedId = grass[1].Region.habitatId;
            map = newMap();
            ZooPlacement.PrepareLand(map);
            store = new ZooStore(path, catalog, map.GetHabitats());
            store.Load();
            herd = new ZooHerd(store,catalog,map);
            var copy = new ZooPlacement(map);
            copy.Restore(store);
            copy.SetExhibits(herd);
            var routes = new ZooWalkways(map,copy);
            Require(copy.Items.Single(i => i.habitat && i.habitat.habitatId == rotatedId).Turns == 1,
                "rotated second habitat restored");
            Require(!store.Recovered && cells.SetEquals(copy.Roads) && herd.Pens.Count(herd.IsOpen) == gates.Count &&
                gates.All(g => copy.PenAccess(herd.Pen(g.Key)) == g.Value && routes.CanVisit(herd.Pen(g.Key))) &&
                occupied.SetEquals(map.GetSurfaceTiles().Where(t => t.habitat).Select(t => t.coordinate)),
                "restore independent footprints and routes");
            Require(batch.All(c => copy.Surface(c) == ZooPathStyle.Terracotta) &&
                routes.Route(routes.Gate, copy.Centre(branch)).Count > 0, "replay alternate surface and public access");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!copy.Undo() && store.Data.edits.Last().pathStyle == ZooPathStyle.Terracotta &&
                    batch.All(c => copy.Surface(c) == ZooPathStyle.Terracotta), "rollback failed multi-cell undo");
            Require(copy.Undo() && batch.All(copy.IsStaffPath) && copy.Undo() &&
                batch.All(c => copy.Surface(c) == ZooPathStyle.Sandstone), "each stroke undoes as a unit");
            Require(lastBatch >= 0 && copy.Undo() && store.Data.edits.Count == lastBatch &&
                permanent.SetEquals(copy.Roads) && !copy.CanUndo, "preserve paid roads across undo and reload");
            AssertKiosk(store, copy, map);
            AssertKioskUndo(newMap(), catalog, path + ".catch");
            AssertLegacyRoads(newMap, catalog, path + ".legacy");
            Debug.Log("ZL_OPEN PASS | empty park, first rabbit, duplicate plots, automatic paths, rollback, undo and reload");
        }

        static void AssertOpeningTransfer(ZooMap map, ZooSpecies catalog, string meadowSave)
        {
            string path = meadowSave + ".transfer";
            File.Copy(meadowSave, path);
            try
            {
                var store = new ZooStore(path, catalog, map.GetHabitats());
                store.Load();
                var herd = new ZooHerd(store, catalog, map);
                var meadow = herd.Pens.Single(herd.IsOpen);
                // Reverse the runtime order to catch any reliance on slot number.
                var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new()
                {
                    new HuntingCaptureArchive.Hunt { id = "practice", animals = new()
                    {
                        new HuntingCaptureArchive.Animal { animalId = "nds_013", capacityCost = 1, rarity = ZooRarity.Common },
                        new HuntingCaptureArchive.Animal { animalId = "nds_008", capacityCost = 1, rarity = ZooRarity.Common }
                    }}
                }};
                Require(store.Import(archive, out int skipped) && skipped == 0, "import the mixed first hunt");
                var zebra = store.Data.animals[0];
                var rabbit = store.Data.animals[1];
                Require(store.Data.firstCareId == rabbit.id && herd.Check(zebra, meadow, meadow.Centre) == ZooHerd.Reject.Locked &&
                    herd.Place(rabbit, meadow, herd.Suggest(rabbit, meadow)) == ZooHerd.Reject.None &&
                    !store.Tend(rabbit, true), "only the rabbit can move in, care waits for the transfer");
                var quote = store.Offer(zebra);
                Require(store.Adopt(store.Offer(rabbit), true) == ZooAdoptionResult.Locked, "cannot transfer the resident");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(store.Adopt(quote, true) == ZooAdoptionResult.SaveFailed && store.Data.Gold == 0 &&
                        store.Data.animals[0] == zebra && zebra.pending && store.Data.departures.Count == 0, "failed transfer rollback");
                Require(store.Adopt(quote, true) == ZooAdoptionResult.Completed, "retry transfer");
                store.Load();
                Require(!store.Recovered && store.Import(archive, out _) && store.Data.animals.Single().id == rabbit.id &&
                    store.Data.departures.Single().animalId == zebra.id && store.Data.Gold == quote.Rule.Gold,
                    "restore one rabbit and one paid transfer");
                Debug.Log("ZL_OPENING_TRANSFER PASS | reversed capture order, roles, adoption rollback, retry and archive replay");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }

        static void AssertFirstPair(ZooMap map, ZooSpecies catalog, string meadowSave)
        {
            // Use an independent copy of the installed meadow so the single-catch
            // and legacy transport tests still start from their original snapshot.
            string path = meadowSave + ".pair";
            File.Copy(meadowSave, path);
            try
            {
                var store = new ZooStore(path, catalog, map.GetHabitats());
                store.Load();
                var herd = new ZooHerd(store, catalog, map);
                var meadow = herd.Pens.Single(herd.IsOpen);
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var choose = (Func<ZooAnimal, bool>)typeof(ZooStore).GetMethod("ChooseFirstAnimal", flags)
                    .CreateDelegate(typeof(Func<ZooAnimal, bool>), store);
                var name = (Func<ZooAnimal, string, bool>)typeof(ZooStore).GetMethod("NameFirstArrival", flags)
                    .CreateDelegate(typeof(Func<ZooAnimal, string, bool>), store);
                FileStream BlockSave() => File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
                HuntingCaptureArchive.Animal Catch() => new() { animalId = "nds_013", capacityCost = 1, rarity = ZooRarity.Common };
                var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new()
                {
                    new HuntingCaptureArchive.Hunt { id = "tutorial", animals = new() { Catch(), Catch() } }
                }};
                using (BlockSave())
                    Require(!store.Import(archive, out _) && store.Data.FirstHunt && store.Data.animals.Count == 0 &&
                        string.IsNullOrEmpty(store.Data.firstPairHuntId), "failed pair import restores the first hunt");
                Require(store.Import(archive, out _) && store.Data.Gold == 0 && !store.Data.FirstHunt &&
                    store.Data.firstPairHuntId == "tutorial" && store.Data.animals.Count == 2, "pair without hunt gold");
                ZooAnimal Kept() => store.Data.animals.Single(a => a.huntId == "tutorial" && a.captureIndex == 1);
                ZooAnimal Other() => store.Data.animals.Single(a => a.huntId == "tutorial" && a.captureIndex == 0);
                string id = Kept().id;
                using (BlockSave())
                    Require(!choose(Kept()) && string.IsNullOrEmpty(store.Data.firstCareId), "choice rollback");
                Require(!name(Other(), "두리") && choose(Kept()) && !choose(Other()), "second animal selected exactly once");
                store.Load();
                Require(!store.Recovered && store.Data.firstCareId == id && !name(Other(), "두리") &&
                    !name(Kept(), "  ") && !name(Kept(), "<b>보리</b>"), "resume choice and reject invalid names or order");
                string before = Kept().name;
                using (BlockSave())
                    Require(!name(Kept(), "보리") && Kept().name == before && !Kept().namedByPlayer &&
                        Kept().affection == 0 && store.Data.diamonds == 0, "free name rollback");
                Require(name(Kept(), " 보리 ") && Kept().name == "보리" && Kept().affection == 5 &&
                    !name(Kept(), "나비") && !store.RenameAnimal(Kept(), "나비") && store.Save(), "first free name exactly once");
                File.WriteAllText(path, "{}");
                store.Load();
                Require(store.Recovered && store.Data.firstCareId == id && Kept().name == "보리" && Kept().affection == 5 &&
                    !name(Kept(), "나비") && name(Other(), "두리") && Other().affection == 5 && store.Data.diamonds == 0,
                    "restore the named companion from backup and finish the second free name");
                store.Load();
                Require(!store.Recovered && Other().name == "두리" && !name(Other(), "누리") &&
                    herd.Place(Kept(), meadow, herd.Suggest(Kept(), meadow)) == ZooHerd.Reject.None, "place selected animal");
                store.Load();
                Require(Kept().Exhibited && Other().pending && store.Data.firstCareId == id &&
                    !store.Tend(Kept(), true), "resume before second placement, both must be placed before care");
                // An older tutorial could already have transferred the other animal.
                // Keep that paid transfer intact and finish the surviving animal's care.
                string pendingSecond = File.ReadAllText(path);
                var offer = store.Offer(Other());
                using (BlockSave())
                    Require(store.Adopt(offer, true) == ZooAdoptionResult.SaveFailed && Other().pending &&
                        store.Data.departures.Count == 0 && store.Data.Gold == 0, "adoption rollback");
                Require(store.Adopt(offer, true) == ZooAdoptionResult.Completed &&
                    store.Adopt(offer, true) == ZooAdoptionResult.NotOwned, "adopt first catch once");
                store.Load();
                Require(store.Import(archive, out _) && store.Data.animals.Single().id == id &&
                    store.Data.departures.Single().name == "두리" && store.Data.Gold == offer.Rule.Gold &&
                    store.Tend(Kept(), false), "adoption payout is the only gold and archive replay is idempotent");
                using (BlockSave())
                    Require(!store.Tend(Kept(), true) && Kept().petted && Kept().affection == 5 &&
                        store.Data.firstCareId == id && store.Data.firstPairHuntId == "tutorial", "feeding rollback restores both guide IDs");
                Require(store.Tend(Kept(), true) && Kept().affection == 6 &&
                    string.IsNullOrEmpty(store.Data.firstCareId), "complete care in a legacy one-resident save");
                File.WriteAllText(path, pendingSecond);
                store.Load();
                string otherId = Other().id;
                using (BlockSave())
                    Require(herd.Place(Other(), meadow, herd.Suggest(Other(), meadow)) == ZooHerd.Reject.Save &&
                        Other().pending && Kept().Exhibited, "second placement rollback");
                Require(herd.Place(Other(), meadow, herd.Suggest(Other(), meadow)) == ZooHerd.Reject.None &&
                    !store.Tend(Other(), true) && store.Tend(Kept(), true), "both in meadow, first animal fed");
                store.Load();
                Require(!store.Recovered && Kept().fed && !Kept().petted && Kept().Offset != Other().Offset &&
                    Kept().habitatId == Other().habitatId && Other().Exhibited, "restore both placements and first meal");
                using (BlockSave())
                    Require(!store.Tend(Kept(), false) && Kept().fed && Kept().affection == 5 &&
                        store.Data.firstCareId == id && store.Data.firstPairHuntId == "tutorial", "next care target rollback");
                Require(store.Tend(Kept(), false) && Kept().affection == 6 && !store.Tend(Kept(), false),
                    "award bond to first animal once");
                store.Load();
                Require(!store.Recovered && store.Data.firstCareId == otherId && store.Tend(Other(), true),
                    "resume with second animal");
                using (BlockSave())
                    Require(!store.Tend(Other(), false) && Other().fed && store.Data.firstCareId == otherId &&
                        Other().affection == 5, "preserve last care step on save failure");
                Require(store.Tend(Other(), false) && Other().affection == 6, "second animal cared for");
                store.Load();
                Require(!store.Recovered && store.Import(archive, out _) && store.Data.animals.Count == 2 &&
                    store.Data.animals.All(a => a.Exhibited && a.affection == 6) && store.Data.Gold == 0 &&
                    store.Data.departures.Count == 0, "two residents, no adoption, no duplicate on import");
                store.Load();
                archive.hunts.Add(new HuntingCaptureArchive.Hunt { id = "regular", animals = new() { Catch() } });
                Require(string.IsNullOrEmpty(store.Data.firstPairHuntId) && string.IsNullOrEmpty(store.Data.firstCareId) &&
                    store.Import(archive, out _), "subsequent hunt does not reopen the tutorial");
                var regular = store.Data.animals.Single(a => a.pending);
                store.Data.diamonds = 2 * ZooStore.RenameGems;
                Require(!choose(regular) && !name(regular, "달이") && store.RenameAnimal(Kept(), "나비") &&
                    Kept().affection == 6 && store.Data.diamonds == ZooStore.RenameGems &&
                    store.RenameAnimal(regular, "달이") && regular.affection == 5 && store.Data.diamonds == 0,
                    "later renames cost gems and only the first name grants bond");
                Debug.Log("ZL_FIRST_PAIR PASS | free names, two placements, both fed and petted, resume, rollback, legacy transfer and paid renames");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }

        static void AssertKioskUndo(ZooMap map, ZooSpecies catalog, string path)
        {
            var store = new ZooStore(path, catalog, map.GetHabitats());
            store.Load();
            var herd = new ZooHerd(store, catalog, map);
            var plan = new ZooPlacement(map);
            plan.Restore(store);
            var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var item = plan.Items.Single(i => i.habitat == pen.Region);
            var counter = new Vector2Int(0, -1);
            var moved = new Vector2Int(-5, 3);
            Require(store.Data.IsLandPurchased(pen.Region) && item.Installed && plan.ItemAt(Vector2Int.zero) == item &&
                plan.Road(counter, false) == Problem.None && plan.Move(item, moved, 0) == Problem.None &&
                plan.CanUndo, "move away from a road beside the old circuit");
            var roads = new ZooWalkways(map, plan);
            store.Data.goldUnits = plan.SitePrice(counter, ZooKioskKind.Snack) * 36000L;
            Require(store.PurchaseKiosk() && store.InstallKioskFinished(plan, roads, counter), "build on the former viewing loop");
            int count = store.Data.edits.Count;
            Require(!plan.CanUndo && !plan.Undo() && store.Data.edits.Count == count &&
                plan.ItemAt(moved) == item && roads.CanVisit(pen), "undo cannot move a loop across a paid counter");
        }

        static void AssertRetiredTransport(Func<ZooMap> newMap, ZooSpecies catalog, string path,
            ZooStore store, ZooPlacement original, ZooMap map)
        {
            const MapFacilityKind kind = MapFacilityKind.Transport;
            var template = map.GetComponentsInChildren<MapFacility>(true).Single(f => f.kind == kind);
            var home = original.CellAt(template.transform.position);
            var door = original.CellAt(template.accessPoint.position);
            var before = original.Roads.ToHashSet();
            long gold = store.Data.goldUnits;
            Require(!template.gameObject.activeSelf && !map.GetFacilities().Contains(template) &&
                !original.IsRoad(door) && !store.PurchaseBuilding(kind), "transport hidden in a new park");

            store.Data.orders.Add(kind);
            Require(store.Save(), "write a legacy transport receipt");
            store.Load();
            Require(!store.Recovered && !store.Data.IsPurchased(kind) && store.Data.goldUnits == gold &&
                store.Data.retiredTransportBoundary == 0, "remove old unplaced transport without charges");

            // Old installs saved just the position. Losing that edit would remove the entire spur.
            store.Data.installed.Add(kind);
            store.Data.edits.Add(new ZooEdit { objectId = template.facilityId, q = home.x, r = home.y, install = true });
            Require(store.Save(), "write old transport installation");
            int boundary = store.Data.edits.Count + 1;
            ZooPlacement Reopen()
            {
                var fresh = newMap();
                ZooPlacement.PrepareLand(fresh);
                store = new ZooStore(path, catalog, fresh.GetHabitats());
                store.Load();
                var layout = new ZooPlacement(fresh);
                layout.Restore(store);
                Require(!store.Recovered && !store.Data.IsPurchased(kind) && store.Data.goldUnits == gold &&
                    store.Data.retiredTransportBoundary == boundary &&
                    !layout.Items.Any(i => i.facility && i.facility.kind == kind) &&
                    !fresh.GetComponentsInChildren<MapFacility>().Any(f => f.kind == kind),
                    "retired transport cannot be bought, selected or seen");
                return layout;
            }
            var plan = Reopen();
            var connected = plan.Roads.ToHashSet();
            Require(before.IsProperSubsetOf(connected) && plan.IsRoad(door) && HexGrid.IsConnected(connected) &&
                !plan.CanUndo && plan.ItemAt(home) == null && plan.LayRoute(home) == Problem.None,
                "old transport road preserved and footprint released");
            plan = Reopen();
            Require(plan.IsRoad(home) && plan.Undo() && !plan.CanUndo && connected.SetEquals(plan.Roads),
                "reuse former transport site and preserve its path on reload and undo");
            Debug.Log("ZL_TRANSPORT PASS | old order, installation, paving, footprint reuse, reload and undo");
        }

        static void AssertLegacyRoads(Func<ZooMap> newMap, ZooSpecies catalog, string path)
        {
            try
            {
                var map = newMap();
                var store = new ZooStore(path, catalog, map.GetHabitats());
                store.Load();
                var data = store.Data;
                data.version = 8;
                data.customPark = false;
                data.animals.Add(catalog.Starter());
                data.installed.Add(MapFacilityKind.StaffOffice);
                // In v8 the two-cell link to (-1,5) ran through (-1,4). The
                // still-locked forest at (-2,5) becomes available only later.
                data.edits.AddRange(new[]
                {
                    new ZooEdit { objectId = "staff_office", q = 0, r = 5, turns = 3, install = true },
                    new ZooEdit { objectId = "staff_office", q = -5, r = -4 },
                    new ZooEdit { q = 0, r = 3 }, new ZooEdit { q = 0, r = 4 },
                    new ZooEdit { q = -1, r = 4, erase = true }
                });
                Require(store.Save(), "save the original v8 layout");
                var original = File.ReadAllText(path);
                store.Load();
                var plan = new ZooPlacement(map);
                plan.Restore(store);
                var old = new Vector2Int(-1, 4);
                var forest = new Vector2Int(-2, 5);
                Require(!store.Recovered && store.Data.legacyLayoutCount == 5 &&
                    File.ReadAllText(path + ".bak") == original && plan.IsAdded(new Vector2Int(-1, 5)) &&
                    !plan.IsAdded(old) && !plan.IsAdded(forest), "replay v8 around locked land and keep its backup");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!plan.Undo() && store.Data.legacyLayoutCount == 5 && !plan.IsRoad(old),
                        "failed undo preserves the v8 boundary");
                Require(plan.Undo() && store.Data.legacyLayoutCount == 4 && plan.IsAdded(old) &&
                    plan.Road(forest, false) == Problem.None, "a new road may use released land after undo");
                map = newMap();
                store = new ZooStore(path, catalog, map.GetHabitats());
                store.Load();
                var copy = new ZooPlacement(map);
                copy.Restore(store);
                Require(!store.Recovered && store.Data.legacyLayoutCount == 4 && plan.Roads.ToHashSet().SetEquals(copy.Roads),
                    "mixed old and current edits survive a second load");
                store.Data.edits.Add(new ZooEdit { q = 800, r = 800, erase = true });
                bool rejected = false;
                try { new ZooPlacement(newMap()).Restore(store); }
                catch (InvalidDataException) { rejected = true; }
                Require(rejected, "migration must still reject a missing path");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }

        static void AssertKiosk(ZooStore store, ZooPlacement plan, ZooMap map)
        {
            var roads = new ZooWalkways(map,plan);
            foreach (var cell in roads.Sites.Where(c => plan.CanHostKiosk(c,roads)))
            {
                Vector3 counter = roads.KioskPosition(cell);
                Vector3 side = (counter - plan.Centre(cell)).normalized;
                foreach (var dir in HexGrid.Directions)
                {
                    var target = cell + dir;
                    if (Vector3.Dot(side, (plan.Centre(target)-plan.Centre(cell)).normalized) < .8f ||
                        plan.CheckRoad(target,false) != Problem.None) continue;
                    store.Data.goldUnits = plan.SitePrice(cell, ZooKioskKind.Snack) * 36000L;
                    Require(store.PurchaseKiosk() && store.InstallKioskFinished(plan,roads,cell),"install on a custom path");
                    Require(!roads.TryBinSpot(counter,-1,out var bin) ||
                        Vector3.ProjectOnPlane(counter-bin,Vector3.up).magnitude >= 2.25f,
                        "placing a bin after a kiosk never overlaps its counter");
                    Require(plan.PaintPath(new[] { cell }, ZooPathStyle.Staff) == Problem.Restricted,
                        "a paid kiosk cannot be isolated on a private tile");
                    Require(plan.CheckRoad(target,false) == Problem.Occupied && plan.LayRoute(target) == Problem.Occupied &&
                        new ZooWalkways(map,plan).KioskPosition(cell) == counter, "protect the kiosk side");
                    return;
                }
            }
            throw new InvalidOperationException("No custom path kiosk test site");
        }
    }
}
