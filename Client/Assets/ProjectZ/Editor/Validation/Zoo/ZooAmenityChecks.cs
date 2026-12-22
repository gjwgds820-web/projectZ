using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooAmenityChecks
    {
        static readonly string[] Garden =
        {
            "PlazaFountain", "CranePair", "TrailMap", "Gazebo", "RoseArch", "PicnicTable", "FlowerCart",
            "Pennants", "LilyPond", "PawHedge", "BambooGrove", "BirchGrove", "IslandPalms", "CherryTree", "Cascade"
        };

        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Park services: " + detail);
        }

        public static void Run(Func<ZooMap> freshMap, ZooSpecies species, string path)
        {
            const long unit = 36000;
            var map = freshMap();
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            store.Data.customPark = false;
            store.Data.animals.Add(species.Starter());
            store.Data.goldUnits = 5000 * unit + 99;
            var layout = new ZooPlacement(map);
            layout.Restore(store);
            long expected = store.Data.goldUnits;
            var kinds = new[] { ZooKioskKind.Gift, ZooKioskKind.Rest, ZooKioskKind.Juice, ZooKioskKind.Snack };
            foreach (var kind in kinds)
            {
                expected -= ZooKiosk.Cost(kind) * unit;
                Check(store.PurchaseKiosk(kind) && !store.PurchaseKiosk(kind) && store.Data.goldUnits == expected,
                    "one receipt per service type " + kind);
            }
            Check(!store.PurchaseKiosk((ZooKioskKind)123), "invalid service type");
            store.Load();
            Check(!store.Recovered && store.Data.KioskStock == 4 && store.Data.visits.kiosks.Count == 0 &&
                store.Data.visits.ShopRevenue == 0, "stock is inert");
            var paths = new ZooWalkways(map, layout);
            long shopTotal = 0;
            foreach (var kind in kinds)
            {
                store.Data.pendingKioskKind = kind;
                var cell = paths.Sites.First(c => layout.CanHostKiosk(c, paths));
                Check(store.InstallKiosk(layout, paths, cell) && !store.Data.HasKioskOrder(kind) &&
                    !store.InstallKiosk(layout, paths, cell), "place once " + kind);
                var service = store.Data.visits.kiosks.Last();
                Check(service.kind == kind, "correct service");
                for(int level = 1; level <= 3; level++)
                {
                    int chance = ZooKiosk.Rate(kind, level);
                    Check(service.level == level && service.WillBuy(chance-1) && !service.WillBuy(chance) &&
                        (service.UnitPrice == 0) == (kind == ZooKioskKind.Rest), "chance and price " + kind);
                    if (level == 1)
                        using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                            Check(!store.Sell(service) && service.orders == 0 && store.Data.goldUnits == expected,
                                "rollback " + kind);
                    int income = 2 * service.UnitPrice;
                    expected += income * unit;
                    shopTotal += income;
                    Check(store.Sell(service,2) && store.Data.goldUnits == expected &&
                        service.orders == 2*level && store.Data.visits.ShopRevenue == shopTotal, "service income " + kind);
                    int upgrade = ZooKiosk.UpgradeCost(level);
                    expected -= upgrade * unit;
                    Check(store.UpgradeKiosk(service) == (upgrade > 0) && store.Data.goldUnits == expected,
                        "upgrade cap " + kind);
                }
            }

            foreach (var sku in Garden)
            {
                expected -= ZooStore.DecorationPrice(sku) * unit;
                Check(store.PurchaseDecoration(sku) && store.Data.goldUnits == expected, "buy " + sku);
            }
            store.Load();
            Check(!store.Recovered && store.Data.visits.kiosks.All(s => s.level == 3 && s.orders == 6) &&
                store.Data.visits.ShopRevenue == shopTotal && store.Data.KioskStock == 0 &&
                store.Data.decorations.All(d => !d.installed), "services and stock persist");
            var cells = map.GetSurfaceTiles().Where(t => t.level == 0 && t.kind == MapTileKind.Decoration)
                .OrderBy(t => t.transform.position.sqrMagnitude).Select(t => t.coordinate).ToArray();
            int turns = 0;
            foreach (var order in store.Data.decorations)
            {
                var item = layout.Decoration(order.id);
                Check(item != null && !item.Installed, "inactive model " + order.sku);
                var cell = cells.First(c => layout.Preview(item,c,turns).valid);
                Check(layout.Install(item,cell,turns) == Problem.None && item.Installed, "install " + order.sku);
                var model = item.root.GetComponentInChildren<MeshFilter>();
                Check(model && model.sharedMesh && model.sharedMesh.vertexCount > 50 &&
                    model.sharedMesh.bounds.size.y > .2f, "renderable " + order.sku);
                turns = (turns + 1) % 6;
            }
            store.Load();
            var replayMap = freshMap();
            var replay = new ZooPlacement(replayMap);
            replay.Restore(store);
            Check(!store.Recovered && store.Data.goldUnits == expected &&
                replay.Items.Count(i => i.Installed && i.IsDecoration) == Garden.Length &&
                store.Data.visits.kiosks.Count == 4, "restore services and decor");
            CheckRelocation(store, replayMap, replay, path, shopTotal);
            CheckHuntSettlement(replayMap, species, path);
            Debug.Log("ZL_AMENITIES PASS | 15 garden models, 4 services, free visits, upgrades, sales, moves, storage, rollback and reload");
        }

        static void CheckHuntSettlement(ZooMap map, ZooSpecies species, string source)
        {
            string path = source + ".settlement";
            File.Copy(source, path);
            try
            {
                var store = new ZooStore(path, species, map.GetHabitats());
                store.Load();
                // Withhold 5 G of the recorded kiosk sales until the player returns.
                long settled = store.Data.goldUnits, sales = store.Data.visits.ShopRevenue;
                long before = settled - 5 * 36000L;
                var due = new ZooHuntProceeds { Shops = 5 };
                store.Data.goldUnits = before;
                store.Data.pendingHunt = due;
                Check(sales >= 5 && before % 36000 == 99 && store.Save(), "save outstanding hunt proceeds");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.SettleHunt(out var failed) && failed.Equals(default(ZooHuntProceeds)) &&
                        store.Data.goldUnits == before && store.Data.pendingHunt.Equals(due), "settlement rollback");
                store.Load();
                Check(!store.Recovered && store.Data.goldUnits == before && store.Data.pendingHunt.Equals(due) &&
                    store.SettleHunt(out var paid) && paid.Equals(due) && paid.Total == 5 &&
                    store.Data.goldUnits == settled && store.Data.pendingHunt.Total == 0, "retry after reload keeps fractions");
                store.Load();
                Check(!store.Recovered && store.SettleHunt(out var duplicate) && duplicate.Equals(default(ZooHuntProceeds)) &&
                    store.Data.goldUnits == settled && store.Data.visits.ShopRevenue == sales, "no duplicate settlement or sales");
                store.Data.goldUnits = before;
                store.Data.pendingHunt = due;
                store.Data.shelterDebt = 10;
                Check(store.Save(), "save revenue with unpaid fees");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.SettleHunt(out _) && store.Data.goldUnits == before && store.Data.shelterDebt == 10 &&
                        !store.Data.shelterHalfGold && store.Data.pendingHunt.Equals(due), "withholding rollback");
                Check(store.SettleHunt(out var net) && net.ShelterPayment == 2 && store.Data.shelterDebt == 8 &&
                    store.Data.shelterHalfGold && store.Data.goldUnits == before + 3 * 36000L, "split the deferred sale once");
                store.Load();
                Check(store.SettleHunt(out net) && net.Total == 0 && net.ShelterPayment == 0 &&
                    store.Data.shelterDebt == 8 && store.Data.shelterHalfGold, "no repeated deduction on reload");
                store.Data.shelterDebt = 1;
                store.Data.pendingHunt = due;
                store.Data.goldUnits = before;
                Check(store.SettleHunt(out net) && net.ShelterPayment == 1 && store.Data.shelterDebt == 0 &&
                    !store.Data.shelterHalfGold && store.Data.goldUnits == before + 4 * 36000L, "cap at actual outstanding fees");
                Debug.Log("ZL_HUNT_SETTLEMENT PASS | write failure, reload, retry, fractional balance and single payout");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }

        static void CheckRelocation(ZooStore store, ZooMap map, ZooPlacement layout, string path, long total)
        {
            const ZooKioskKind kind = ZooKioskKind.Gift;
            var gift = store.Data.visits.kiosks.Single(k => k.kind == kind);
            var origin = gift.cell;
            var occupied = store.Data.visits.kiosks.First(k => k != gift).cell;
            var counter = gift.counterOffset;
            var stop = gift.stopOffset;
            long balance = store.Data.goldUnits, earned = gift.revenue;

            // Use player paving so both road deletion and undo can be tested.
            (Vector2Int cell, ZooWalkways paths) Extend()
            {
                foreach (var tile in map.GetSurfaceTiles().Where(t => t.kind == MapTileKind.Decoration))
                {
                    var cell = tile.coordinate;
                    if (layout.CheckRoad(cell, false) != Problem.None) continue;
                    Check(layout.Road(cell, false) == Problem.None, "extend road for a service");
                    var paths = new ZooWalkways(map, layout);
                    if (layout.CanHostKiosk(cell, paths) && layout.CheckRoad(cell, true) == Problem.None)
                        return (cell, paths);
                    Check(layout.Undo(), "discard unsuitable extension");
                }
                throw new InvalidOperationException("No free roadside extension for kiosk movement");
            }

            var (target, roads) = Extend();
            Check(!store.MoveKiosk(layout, roads, gift, origin) && !store.MoveKiosk(layout, roads, gift, occupied),
                "reject unchanged and occupied sites");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.MoveKiosk(layout, roads, gift, target) && !store.StoreKiosk(gift) &&
                    gift.cell == origin && gift.counterOffset == counter && gift.stopOffset == stop &&
                    store.Data.visits.kiosks.First() == gift && store.Data.KioskStock == 0, "move and storage rollback");
            Check(store.MoveKiosk(layout, roads, gift, target) && layout.CanHostKiosk(origin, roads) &&
                layout.CheckRoad(target, true) == Problem.Fixed && !layout.CanUndo, "move transfers road protection");
            store.Load();
            gift = store.Data.visits.kiosks.Single(k => k.kind == kind);
            Check(!store.Recovered && gift.cell == target && store.Data.goldUnits == balance &&
                store.MoveKiosk(layout, roads, gift, origin) && layout.CanUndo &&
                layout.CheckRoad(target, true) == Problem.None, "free move persists and releases the road");

            Check(store.PurchaseKiosk(kind) && store.InstallKiosk(layout, roads, target) &&
                store.PurchaseKiosk(kind), "two counters plus an unplaced purchase of the same kind");
            balance -= 2L * ZooKiosk.Cost(kind) * 36000;
            var other = store.Data.visits.kiosks.Single(k => k.cell == target);
            Check(store.StoreKiosk(gift) && store.StoreKiosk(other) && !store.StoreKiosk(gift) &&
                !store.Sell(gift) && !store.UpgradeKiosk(other) && layout.Undo() && !layout.IsRoad(target),
                "stored counters are inactive and release paving");
            store.Load();
            roads = new ZooWalkways(map, layout);
            gift = store.Data.storedKiosks.Single(k => k.level == 3);
            Check(!store.Recovered && store.Data.KioskStock == 3 && store.Data.HasKioskOrder(kind) &&
                store.Data.storedKiosks.Count == 2 && gift.orders == 6 && gift.revenue == earned &&
                store.Data.visits.ShopRevenue == total && store.Data.goldUnits == balance, "stored copies keep receipts and sales");
            Check(!store.RestoreKiosk(layout, roads, gift, occupied), "reject occupied restore");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.RestoreKiosk(layout, roads, gift, origin) && store.Data.storedKiosks.First() == gift &&
                    store.Data.KioskStock == 3 && layout.CanHostKiosk(origin, roads), "restore rollback");
            Check(store.RestoreKiosk(layout, roads, gift, origin) && !store.RestoreKiosk(layout, roads, gift, origin),
                "restore exactly once");
            store.Load();
            gift = store.Data.visits.kiosks.Single(k => k.kind == kind);
            Check(!store.Recovered && gift.cell == origin && gift.level == 3 && gift.orders == 6 && gift.revenue == earned &&
                store.Data.visits.ShopRevenue == total && store.Data.goldUnits == balance && store.Data.KioskStock == 2 &&
                store.Data.storedKiosks.Single().level == 1 && store.Data.HasKioskOrder(kind),
                "free restore preserves level, lifetime sales, second copy and unplaced order");
        }
    }
}
